# Duplicate Restore Points Root Cause - SOLVED

## Problem
Incremental backups were creating 2 identical restore points with the same timestamp in the .SSB backup file.

## Root Cause Found
**BackupExecutor.cs line 1331-1339**: The code iterates through ALL SourcePaths and backs up each one to the same .SSB file.

For a disk backup job with SourcePaths like:
```json
"SourcePaths": [
  "\\\\.\\PHYSICALDRIVE5",
  "W:\\",
  "W:\\$RECYCLE.BIN",
  "W:\\1TB_PCIE_SSD"
]
```

The execution loop (line 1331-1339):
```csharp
foreach (string sourcePath in sourcePaths)
{
	int result = ExecuteBackup(job, sourcePath, newBackupPath, ...);
	// All writes go to SAME newBackupPath (WDrive.ssb)
}
```

### What Happens

**Iteration 1**: `sourcePath = "\\\\.\\PHYSICALDRIVE5"`
- Line 1824: `job.Target == BackupTarget.Disk` ✓
- Line 1872: `BackupType.Incremental` ✓
- Line 1891: Calls `BackupDiskIncremental(5, WDrive.ssb, ...)`
- Result: Creates Image1 from volume enumeration on PHYSICALDRIVE5

**Iteration 2**: `sourcePath = "W:\\"`
- Line 1795: `sourcePath.StartsWith(@"\\.\PHYSICALDRIVE", ...)` ✗ (it's "W:\\", not \\.\PHYSICALDRIVE)
- Line 1824: `job.Target == BackupTarget.Disk` ✓
- **Line 1827**: `ResolveDriveLetterToPhysicalDisk("W:\\", logger)` → Returns `\\\\.\\PHYSICALDRIVE5`
- Line 1872: `BackupType.Incremental` ✓
- Line 1891: Calls `BackupDiskIncremental(5, WDrive.ssb, ...)`  ← **SAME DISK AGAIN!**
- Result: Creates Image2 from same volume enumeration on PHYSICALDRIVE5 (DUPLICATE of Image1!)

**Iteration 3**: `sourcePath = "W:\\$RECYCLE.BIN"`
- Line 1824: `job.Target == BackupTarget.Disk` ✓
- **Line 1827**: `ResolveDriveLetterToPhysicalDisk("W:\\$RECYCLE.BIN", logger)` 
- If this resolves to PHYSICALDRIVE5, again creates another image!

### Why This Creates Duplicates

1. `BackupDiskIncremental()` enumerates ALL volumes on a disk
2. It creates one image per volume
3. When called twice with the same disk number, it enumerates the same volumes twice
4. Both enumerations create images with identical timestamps
5. Result: 2 identical restore points in backup file

## The Fix

**Don't back up the same disk twice!**

When `job.Target == BackupTarget.Disk`, we should:
1. Use ONLY the first disk path from SourcePaths
2. Skip any additional SourcePaths that resolve to the same disk
3. OR validate at job creation time that duplicate disk paths don't exist

### Option A: Use Only First Disk Path (Recommended)
For disk backups, extract the disk number from the first source path and use that ONLY.

**Location**: BackupExecutor.cs, ExecuteBackupJobWithProgress method around line 1331

**Before**:
```csharp
else if (!isHyperVBackup)
{
	foreach (string sourcePath in sourcePaths)
	{
		int result = ExecuteBackup(job, sourcePath, newBackupPath, nativeCallback, nativeLogCallback, logger);
		// ... error handling
	}
}
```

**After**:
```csharp
else if (!isHyperVBackup)
{
	// For disk backups, only use the first source path (disk can't be enumerated twice)
	if (job.Target == BackupTarget.Disk && sourcePaths.Count > 1)
	{
		logger?.Invoke($"WARNING: Disk backup job has {sourcePaths.Count} source paths. Using only the first one to avoid duplicate backup.");
		logger?.Invoke($"Using source path: {sourcePaths[0]}");
		for (int i = 1; i < sourcePaths.Count; i++)
		{
			logger?.Invoke($"Skipping duplicate: {sourcePaths[i]}");
		}
	}

	foreach (string sourcePath in sourcePaths)
	{
		// Skip duplicate disk paths in disk backups
		if (job.Target == BackupTarget.Disk && sourcePaths.IndexOf(sourcePath) > 0)
		{
			logger?.Invoke($"Skipping duplicate source path for disk backup: {sourcePath}");
			continue;
		}

		int result = ExecuteBackup(job, sourcePath, newBackupPath, nativeCallback, nativeLogCallback, logger);
		// ... existing error handling
	}
}
```

### Option B: Validate at Job Save Time
In JobManager, when saving a disk backup job, validate that all SourcePaths refer to the same disk and remove duplicates.

## Additional Issue

The user's jobs.json has SourcePaths that include:
- Physical disk: `\\\\.\\PHYSICALDRIVE5`
- Drive letters: `W:\\`
- Folder paths: `W:\\$RECYCLE.BIN`, `W:\\1TB_PCIE_SSD`

For a **disk backup**, the job should ONLY have the physical disk path. The folder paths should not be in a disk backup's SourcePaths - they would cause the job to try to back up those specific folders as part of the disk, which is not what a disk backup does.

The SourcePaths should be EITHER:
- **Disk backup**: Only `[\\\\.\\PHYSICALDRIVE5]`
- **Files backup**: Only `[W:\\$RECYCLE.BIN, W:\\1TB_PCIE_SSD, ...]`
- **Full volume**: Only `[W:\\]`

NOT a mix of disk paths and folder paths.

## Fix Strategy

1. **Immediate**: Skip duplicate disk paths in ExecuteBackupJobWithProgress (Option A)
2. **Medium-term**: Add validation in JobManager to prevent disk backup jobs from having duplicate/conflicting SourcePaths
3. **Long-term**: Fix the jobs.json migration to clean up conflicting SourcePaths
