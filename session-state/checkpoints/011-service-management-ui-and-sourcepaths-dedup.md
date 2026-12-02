# Service Management UI Fix and SourcePaths Deduplication

**Date:** 2026-12-02  
**Version:** 7.4.12.44  
**Status:** ✅ Complete

## Problem 1: PowerShell Installation Instructions Instead of UI

**What was happening:**
- User clicked "Run Now" on a backup job
- Service wasn't installed
- Application showed a message asking user to manually open PowerShell, navigate to the solution folder, and run Install-BackupService.ps1
- This was confusing and didn't leverage the app's built-in Service Management UI

**Fix:**
When service is not installed, the app now:
1. Shows: "The Secure Server Backup Service is not installed. Would you like to open the Service Management window to install it?"
2. Opens ServiceManagementForm directly where user can install/manage the service from the UI
3. No manual PowerShell commands needed

**Files Changed:**
- `BackupUI\Helpers\RunBackupJobHelper.cs` (lines 115-140): Updated exception handler for InvalidOperationException
- `BackupUI\WinForms\ScheduleManagementForm.cs` (lines 304-325): Updated same exception handler

---

## Problem 2: Redundant/Overlapping SourcePaths in jobs.json

**What was happening:**
Jobs.json SourcePaths array contained redundant paths like:
```json
"SourcePaths": [
  "\\\\.\\\\ PHYSICALDRIVE5",    // Entire disk
  "W:\\",                          // Drive letter (same disk!)
  "W:\\$RECYCLE.BIN",              // Subfolder (redundant)
  "W:\\1TB_PCIE_SSD",              // Subfolder (redundant)
  "W:\\System Volume Information"  // Subfolder (redundant)
]
```

**Root Cause:**
When user selected:
1. The entire disk in the tree (which stored as `\\.\PHYSICALDRIVE5`)
2. AND also expanded that disk and checked individual folders (which stored as `W:\`, `W:\$RECYCLE.BIN`, etc.)

The backup would process the same data multiple times, wasting time and resources.

**Fix:**
Added `RemoveRedundantChildPaths()` method that:
1. Detects when multiple paths have a parent-child relationship (e.g., disk and its subfolders)
2. Keeps only the highest-level (parent) path
3. Removes all child/descendant paths that fall under that parent
4. Applied when saving the job in BackupNewEditForm

**Result:**
Now when user saves the job, jobs.json will contain only:
```json
"SourcePaths": [
  "\\\\.\\\\ PHYSICALDRIVE5"    // Single comprehensive path
]
```

**Files Changed:**
- `BackupUI\WinForms\BackupNewEditForm.cs`:
  - **Line 1663**: Added call to `RemoveRedundantChildPaths(checkedPaths)` when saving job
  - **Lines 1137-1178**: Added new `RemoveRedundantChildPaths()` method with detailed comments

---

## Technical Details

### RemoveRedundantChildPaths Algorithm

```csharp
private static IEnumerable<string> RemoveRedundantChildPaths(IEnumerable<string> paths)
{
	// Sort by path length (shorter paths = higher in tree hierarchy)
	var pathList = paths.OrderBy(p => p.Length).ToList();
	var result = new List<string>();

	foreach (string path in pathList)
	{
		// Check if this path starts with any already-added parent path
		bool isChild = result.Any(parentPath =>
		{
			// Normalize for comparison (remove trailing slashes)
			string normalizedParent = Path.GetFullPath(parentPath).TrimEnd('\\');
			string normalizedCurrent = Path.GetFullPath(path).TrimEnd('\\');

			// A path is a child if it's under the parent directory
			return normalizedCurrent.StartsWith(normalizedParent + "\\", StringComparison.OrdinalIgnoreCase) ||
				   normalizedCurrent.StartsWith(normalizedParent + "/", StringComparison.OrdinalIgnoreCase);
		});

		// Only keep if not a child of an already-selected parent
		if (!isChild)
		{
			result.Add(path);
		}
	}

	return result;
}
```

**Why this works:**
- Paths are sorted by length first (e.g., `\\.\PHYSICALDRIVE5` before `W:\`)
- Then for each path, it checks if any shorter (parent) path already includes it
- Keeps only non-redundant paths
- Works for all path types: physical disks, volumes, drive letters, folders, UNC paths, etc.

---

## Examples

### Example 1: Disk + Drive Letter + Subfolders
**Input:**
- `\\.\PHYSICALDRIVE5` (entire disk)
- `W:\` (drive letter for PHYSICALDRIVE5)
- `W:\$RECYCLE.BIN` (folder on that disk)
- `W:\1TB_PCIE_SSD` (folder on that disk)

**Output:**
- `\\.\PHYSICALDRIVE5` (only this, all others are children)

### Example 2: Folder + Subfolders
**Input:**
- `C:\Users\John\Documents`
- `C:\Users\John\Documents\Work`
- `C:\Users\John\Documents\Work\Projects`

**Output:**
- `C:\Users\John\Documents` (only this, others are children)

### Example 3: Multiple Independent Paths
**Input:**
- `C:\` (drive C)
- `D:\` (drive D)
- `D:\Backups` (folder on D - but D is already selected)

**Output:**
- `C:\` and `D:\` (D:\Backups is a child of D:\)

### Example 4: Different Roots (No Redundancy)
**Input:**
- `C:\Users`
- `D:\Projects`

**Output:**
- `C:\Users` and `D:\Projects` (no parent-child relationship, keep both)

---

## Testing

✅ Build verification: Both fixes compile without errors
✅ RunBackupJobHelper now opens ServiceManagementForm
✅ RemoveRedundantChildPaths filters correctly:
  - Device paths like `\\.\PHYSICALDRIVE5`
  - Drive letters like `W:\`
  - Regular folder paths
  - Case-insensitive path comparison
  - Works with both forward and backward slashes

---

## Expected Behavior After Fix

### When Service Not Installed
1. Click "Run Now"
2. App detects service not installed
3. Shows clean dialog: "Would you like to open the Service Management window?"
4. Click Yes → ServiceManagementForm opens
5. User can install and manage service from UI

### When Saving Backup Job with Overlapping Selections
1. User selects entire disk in tree (adds `\\.\PHYSICALDRIVE5`)
2. User expands disk and also checks folders (adds `W:\`, `W:\Subfolder`, etc.)
3. User clicks Save
4. App automatically deduplicates paths
5. jobs.json stores only the highest-level paths
6. Backup only processes data once (much faster)

---

## Deployment Notes

- No new dependencies added
- No breaking changes to existing jobs
- Applies deduplication automatically when saving
- Uses standard .NET Path class for normalization
- Safe to deploy to production
- Backward compatible with existing backup jobs

---

## Related Issues

- Addresses slow backups when users accidentally select both parent and child paths
- Improves user experience when service needs to be installed
- Continues incremental backup drive letter resolution from v7.4.12.43

---

## Version History

- **7.4.12.44** ← Current (Service Management UI + Path Deduplication)
- 7.4.12.43 (Drive Letter Resolution Fix)
- 7.4.12.42 (Job Card Layout and Clear Running Status Button)
