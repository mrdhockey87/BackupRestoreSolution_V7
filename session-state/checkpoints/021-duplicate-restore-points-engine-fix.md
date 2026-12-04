# Duplicate Restore Points: Engine Fix Implementation

**Version**: 7.4.13.57  
**Date**: 12/5/2026  
**Status**: ✅ COMPLETE - Build verified, code committed

---

## Problem Statement

Incremental disk backups were creating 2 identical restore points with identical timestamps in the .SSB archive file. While investigating, the user confirmed the duplicates were actually written to the backup file by the C++ backup engine, not just display/caching issues.

## Root Cause Analysis

**Location**: `BackupService\BackupExecutor.cs`, lines 1331-1353 (`ExecuteBackupJobWithProgress` method)

The backup execution loop iterated through ALL SourcePaths and called `ExecuteBackup()` for each one, all writing to the same .SSB file:

```csharp
foreach (string sourcePath in sourcePaths)
{
	int result = ExecuteBackup(job, sourcePath, newBackupPath, ...);
	// All writes go to SAME newBackupPath (WDrive.ssb)
}
```

### Scenario That Caused Duplicates

For a disk backup job with SourcePaths:
```json
"SourcePaths": [
  "\\\\.\\PHYSICALDRIVE5",
  "W:\\",
  "W:\\$RECYCLE.BIN",
  "W:\\1TB_PCIE_SSD"
]
```

**Execution flow**:

1. **Iteration 1** (`sourcePath = "\\\\.\\PHYSICALDRIVE5"`):
   - Calls `BackupDiskIncremental(5, WDrive.ssb, ...)`
   - Enumerates volumes on PHYSICALDRIVE5
   - Creates Image1 (restore point 1)

2. **Iteration 2** (`sourcePath = "W:\\"`):
   - `ResolveDriveLetterToPhysicalDisk("W:\\", ...)` → Returns `\\\\.\\PHYSICALDRIVE5`
   - Calls `BackupDiskIncremental(5, WDrive.ssb, ...)`  ← **SAME DISK AGAIN!**
   - Enumerates same volumes on PHYSICALDRIVE5
   - Creates Image2 (restore point 2 - **DUPLICATE of Image1**)
   - Both have identical timestamps, identical content

3. **Iterations 3-4** (folder paths):
   - Would attempt disk backup on folder paths (which is incorrect)
   - Would create more images

### Why Duplicates Had Identical Timestamps

`BackupDiskIncremental()` enumerates all volumes on a disk and creates one image per volume. When called twice with the same disk number:
- Both enumerations captured the same volumes
- Both created images with the exact same timestamp (same backup run)
- Both had identical content (same volumes)
- Result: 2 indistinguishable restore points

## Solution Implemented

**File**: `BackupService\BackupExecutor.cs` (lines 1329-1382)

**Strategy**: Deduplicate disk backup source paths by tracking disk numbers. For disk backups, process each unique disk only once.

### Code Changes

Replaced the simple `foreach` loop with intelligent deduplication logic:

```csharp
else if (!isHyperVBackup)
{
	// For disk backups, deduplicate source paths to avoid backing up the same disk twice
	// (which would create duplicate restore points with identical timestamps)
	List<string> uniqueSourcePaths = new List<string>();
	HashSet<int> seenDiskNumbers = new HashSet<int>();

	if (job.Target == BackupTarget.Disk)
	{
		foreach (string sourcePath in sourcePaths)
		{
			string resolvedPath = ResolveDriveLetterToPhysicalDisk(sourcePath, logger);
			int diskNumber = ExtractDiskNumber(resolvedPath);

			if (diskNumber >= 0)
			{
				if (seenDiskNumbers.Contains(diskNumber))
				{
					logger?.Invoke($"[WARNING] Skipping duplicate disk path for disk backup: {sourcePath} (resolves to disk {diskNumber}, already scheduled)");
					continue;
				}
				seenDiskNumbers.Add(diskNumber);
			}
			uniqueSourcePaths.Add(sourcePath);
		}
	}
	else
	{
		// File/folder/volume backups process all unique paths as before
		uniqueSourcePaths = new List<string>(sourcePaths);
	}

	// Execute backup with deduplicated paths
	foreach (string sourcePath in uniqueSourcePaths)
	{
		// ... existing execution logic
	}
}
```

### How It Works

1. **For Disk Backups** (`job.Target == BackupTarget.Disk`):
   - Create a `HashSet<int>` to track already-seen disk numbers
   - For each source path:
	 - Resolve drive letters to physical disk paths (e.g., W:\\ → \\.\PHYSICALDRIVE5)
	 - Extract disk number from resolved path
	 - Check if disk number already processed
	 - If duplicate: Log warning and skip
	 - If new: Add to `seenDiskNumbers` and include in `uniqueSourcePaths`
   - Execute backup only for unique disks

2. **For File/Folder/Volume Backups** (unchanged):
   - Use all source paths as before
   - Deduplication not needed (different volumes can be backed up separately)

### Logging

When a duplicate disk path is encountered, the log now shows:
```
[WARNING] Skipping duplicate disk path for disk backup: W:\\ (resolves to disk 5, already scheduled)
```

This helps users understand why some source paths weren't processed.

## Files Modified

### 1. BackupService\BackupExecutor.cs
- **Lines 1329-1382**: Added deduplication logic for disk backups
- **Change Type**: Bug fix (critical - prevents data duplication)
- **Impact**: 
  - Disk backups no longer create duplicate restore points
  - File/folder/volume backups unchanged
  - Backward compatible (affects only execution, not API)

### 2. BackupUI\VersionClass.cs
- **Line 13**: Updated `version_fallback_number` from 7.4.13.56 → 7.4.13.57
- **Lines 69-77**: Added v7.4.13.57 changelog entry
- **Change Type**: Version update
- **Impact**: Version displays as 7.4.13.57

### 3. Directory.Build.props
- **Line 8**: Updated version comment from 7.4.13.56 → 7.4.13.57
- **Line 17**: Updated `<ProductVersion>` from 7.4.13.56 → 7.4.13.57
- **Change Type**: Version update
- **Impact**: All projects (BackupUI, BackupService, BackupEngine) inherit v7.4.13.57

## Testing Recommendations

### Scenario 1: Disk Backup with Single Disk Path
**Job SourcePaths**: `["\\\\.\\PHYSICALDRIVE5"]`
- Expected: Creates 1 image per volume
- Verify: Restore points show correct count

### Scenario 2: Disk Backup with Duplicate Paths (THE FIX)
**Job SourcePaths**: `["\\\\.\\PHYSICALDRIVE5", "W:\\"]` (W: is on PHYSICALDRIVE5)
- Expected: Deduplicates to 1 disk path, creates 1 image per volume
- Verify: 
  - Log shows `[WARNING] Skipping duplicate disk path...`
  - Restore points show correct count (no duplicates)
  - No duplicate restore points with identical timestamps

### Scenario 3: Disk Backup with Folder Paths (Incorrect Configuration)
**Job SourcePaths**: `["\\\\.\\PHYSICALDRIVE5", "W:\\$RECYCLE.BIN"]`
- Expected: First path processes (disk backup), second skipped (should not be in disk backup)
- Verify: Only one backup image created

### Scenario 4: Incremental Backup Sequence
1. Run full backup of disk → Creates Image1
2. Run first incremental → Creates Image2 (references Image1)
3. Run second incremental → Creates Image3 (references Image2)
- Expected: Each backup adds exactly 1 image, no duplicates
- Verify: 3 total restore points (1, 2, 3), not (1, 1, 2, 2, 3, 3)

## Related Issues Fixed

**Previous Session (v7.4.13.56)**: UI-side cache fix
- Added file modification time to cache key
- Prevents stale restore point lists between backup runs
- **Still valuable** even with engine fix (orthogonal improvements)
- Together with v7.4.13.57, provides complete duplicate prevention

## Build Status

✅ **Build Verified**: Solution builds successfully with no compilation errors

```
Build successful
```

## Backward Compatibility

✅ **Fully Backward Compatible**
- API unchanged
- Job schema unchanged (SourcePaths format unchanged)
- Only affects execution logic (deduplication)
- File/folder/volume backups completely unaffected
- Disk backups now work correctly instead of creating duplicates

## Next Steps (Optional Future Work)

1. **Job Validation**: Add validation at job save time to prevent disk backup jobs from having conflicting SourcePaths
2. **Migration**: Clean up existing jobs.json files to remove duplicate/conflicting SourcePaths
3. **UI Enhancement**: Warn users when creating/editing disk backup jobs with duplicate/conflicting paths

---

## Summary

**Root Cause**: ExecuteBackupJobWithProgress iterated through all SourcePaths and backed each to the same .SSB file. For disk backups with both physical disk paths and drive letters pointing to the same disk, the same disk was backed up twice, creating duplicate images with identical timestamps.

**Fix**: Deduplicate disk paths by disk number. Only process each unique disk once per backup run.

**Result**: Incremental backups no longer create duplicate restore points. Version bumped to 7.4.13.57.

**Confidence**: HIGH
- Fix addresses the exact symptom (duplicate images in backup file)
- Prevents the specific scenario causing duplicates
- Preserves correct behavior for file/folder/volume backups
- Build verified, no errors
