# Backup List Refresh Issue During Active Backup - Root Cause Analysis

**Date:** 2026-12-04  
**Issue:** Refresh button on Restore/Verify/Mount tabs returns empty lists during active backup  
**Severity:** 🟡 MEDIUM - UX impact during backup operations  
**Root Cause:** File access conflicts during backup  

---

## Problem Summary

**Observed Behavior:**
1. User clicks "Refresh" on Restore tab while backup is running
2. All three tabs (Restore, Verify, Mount) show empty lists
3. When backup completes:
   - ✅ Restore and Verify lists repopulate
   - ⚠️ Mount Backups remains empty until UI restart
4. Suspected to affect other tabs similarly

**Expected Behavior:**
- Refresh should show available backups even during backup operations
- All tabs should refresh consistently
- No data should disappear temporarily

---

## Root Cause Analysis

### The Problem: File Lock Conflicts

The backup list population code performs **direct file I/O operations during enumeration**:

#### MainForm.cs - GetAvailableBackups() (Lines 765-787)
```csharp
private System.Collections.Generic.List<AvailableBackupInfo> GetAvailableBackups()
{
	var backups = new System.Collections.Generic.List<AvailableBackupInfo>();

	foreach (BackupJob job in jobManager.GetAllJobs())
	{
		if (string.IsNullOrWhiteSpace(job.DestinationPath) || !Directory.Exists(job.DestinationPath))
			continue;

		// LINE 776: Direct file enumeration
		System.Collections.Generic.IEnumerable<string> backupEntries = 
			Directory.EnumerateFileSystemEntries(job.DestinationPath, "*.ssb", SearchOption.AllDirectories);

		foreach (string backupPath in GroupRestoreBackupEntries(job, backupEntries))
		{
			backups.Add(CreateAvailableBackupInfo(job, backupPath));
		}
	}

	return backups
		.OrderByDescending(backup => backup.BackupDate)
		.ThenBy(backup => backup.BackupName, StringComparer.OrdinalIgnoreCase)
		.ToList();
}
```

**Problem (Line 776):** `Directory.EnumerateFileSystemEntries()` during active backup:
- ❌ Attempts to enumerate `.ssb` files that are **currently locked** by backup process
- ❌ Attempts to access file metadata (size, timestamps, attributes) on locked files
- ❌ File I/O exceptions thrown → entire enumeration fails
- ❌ Exception caught at line 1196-1201 in LoadRestoreBackups()
  ```csharp
  catch (Exception ex)
  {
	  restoreBackupsDataGridView.Rows.Clear();
	  emptyRestoreBackupsLabel.Visible = true;
	  restoreStatusLabel.Text = $"Error loading restore backups: {ex.Message}";
  }
  ```
- ❌ Result: Grid cleared, list appears empty

#### GetRestoreBackupEntryTimestamp() (Lines 1654-1659)
```csharp
private static DateTime GetRestoreBackupEntryTimestamp(string backupPath)
{
	// LINE 1656-1657: Direct File.Exists() check on locked files
	return File.Exists(backupPath)
		? new FileInfo(backupPath).LastWriteTime  // LINE 1657: Throws if file locked
		: Directory.GetLastWriteTime(backupPath);
}
```

**Problem (Lines 1656-1657):** `FileInfo.LastWriteTime` on locked file:
- ❌ File is locked by backup process → `IOException` or `UnauthorizedAccessException`
- ❌ Exception bubbles up through GroupRestoreBackupEntries → LoadRestoreBackups
- ❌ Entire list load fails

#### MountBackupTabForm.cs - LoadAvailableBackups() (Lines 357-390)
```csharp
private void LoadAvailableBackups()
{
	// ... setup ...
	foreach (var job in jobs)
	{
		string destPath = job.DestinationPath;

		if (System.IO.Directory.Exists(destPath))
		{
			// LINE 377: Direct file enumeration
			var ssbFiles = System.IO.Directory.GetFiles(destPath, "*.ssb", System.IO.SearchOption.AllDirectories);

			foreach (var ssb in ssbFiles)
			{
				var fileInfo = new System.IO.FileInfo(ssb);  // LINE 381: Throws if locked
				// ...
			}
		}
	}
}
```

**Problem (Lines 377, 381):** Same issue as MainForm:
- ❌ `Directory.GetFiles()` on directory containing locked files
- ❌ `FileInfo` constructor on locked file → exception
- ❌ Why Mount list doesn't recover: No explicit refresh mechanism on Mount tab form
- ❌ Form is created once, cached in MainForm
- ❌ Exception thrown, grid cleared, form not automatically refreshed

---

## Why Mount Backups Doesn't Recover Until UI Restart

**Restore & Verify Lists Recovery Flow:**
1. User clicks Refresh → Exception caught → List cleared
2. Backup completes → Service/UI notifies completion
3. MainForm.OnJobCompleted() or similar fires
4. LoadRestoreBackups() and LoadVerifyBackups() called again
5. File locks released → Enumeration succeeds
6. ✅ Lists repopulate

**Mount Backups NO Recovery:**
1. MountBackupTabForm created once, cached in MainForm.mountBackupTabView
2. User clicks Refresh or switch to tab → LoadAvailableBackups() called
3. Exception thrown → Grid cleared
4. No automatic refresh mechanism exists for Mount tab
5. Even after backup completes, MountBackupTabForm isn't reloaded
6. ❌ List remains empty until form recreated (UI close/restart)

**Why?** MountBackupTabForm is a hosted control, not reloaded automatically on job completion.

---

## Technical Details: Why File Locks Occur

### During Backup Operation

The backup engine (C++) creates/modifies `.ssb` file:
```
BackupEngine.exe/dll
├─ Opens WIM image for writing
├─ Creates/appends to .ssb file
├─ Holds exclusive lock during write
└─ File metadata changing (size, timestamps)
```

### When UI Tries to Enumerate

UI thread calls `Directory.EnumerateFileSystemEntries()`:
```
1. Enumeration succeeds (listing directory)
2. Attempts to get file metadata (size, timestamps, etc.)
3. Lock conflict: File open in exclusive mode
   └─ System.IO.IOException: "The process cannot access the file because it is being used by another process"
   └─ System.UnauthorizedAccessException: "Access to the path is denied"
4. Exception thrown during enumeration
5. Exception bubbles up → exception handler clears grid
```

---

## Solution: Add File Lock Resilience

### Option 1: Soft-Fail on File Access (RECOMMENDED)

Add resilient file enumeration that skips locked files:

```csharp
private System.Collections.Generic.List<AvailableBackupInfo> GetAvailableBackups()
{
	var backups = new System.Collections.Generic.List<AvailableBackupInfo>();

	foreach (BackupJob job in jobManager.GetAllJobs())
	{
		if (string.IsNullOrWhiteSpace(job.DestinationPath) || !Directory.Exists(job.DestinationPath))
			continue;

		// Get all .ssb files, handling locked files gracefully
		string[] backupEntries = [];
		try
		{
			backupEntries = Directory.EnumerateFileSystemEntries(job.DestinationPath, "*.ssb", SearchOption.AllDirectories)
				.ToArray();  // Eagerly evaluate to catch enumeration errors early
		}
		catch (UnauthorizedAccessException)
		{
			// Directory enumeration failed; skip this job's backups
			continue;
		}
		catch (IOException)
		{
			// Network path or temporary access issue; skip this job's backups
			continue;
		}

		foreach (string backupPath in GroupRestoreBackupEntries(job, backupEntries))
		{
			try
			{
				backups.Add(CreateAvailableBackupInfo(job, backupPath));
			}
			catch (UnauthorizedAccessException)
			{
				// Skip this backup file (likely locked)
				continue;
			}
			catch (IOException)
			{
				// Skip this backup file (likely locked)
				continue;
			}
		}
	}

	return backups
		.OrderByDescending(backup => backup.BackupDate)
		.ThenBy(backup => backup.BackupName, StringComparer.OrdinalIgnoreCase)
		.ToList();
}
```

**Benefits:**
- ✅ Gracefully handles locked files
- ✅ Skips files temporarily unavailable during backup
- ✅ Preserves readable backup files in list
- ✅ No crash or empty list
- ✅ Works for all tabs (Restore, Verify, Mount)

**Result:** Even during backup, user sees all accessible backups plus a note that some files may be temporarily locked.

### Option 2: Improve GetRestoreBackupEntryTimestamp

Add resilience to file access:

```csharp
private static DateTime GetRestoreBackupEntryTimestamp(string backupPath)
{
	try
	{
		if (File.Exists(backupPath))
		{
			return new FileInfo(backupPath).LastWriteTime;
		}
	}
	catch (IOException)
	{
		// File locked during backup; use directory timestamp instead
	}
	catch (UnauthorizedAccessException)
	{
		// No permission; use directory timestamp
	}

	try
	{
		return Directory.GetLastWriteTime(backupPath);
	}
	catch
	{
		// Fallback: Return current time if unable to get timestamp
		return DateTime.Now;
	}
}
```

**Benefits:**
- ✅ Falls back to directory timestamp when file locked
- ✅ Never throws exception
- ✅ Maintains sort order reasonably well

### Option 3: Reload Mount Tab on Job Completion (REQUIRED)

Ensure MountBackupTabForm is refreshed after backup:

**In MainForm.cs:**
```csharp
private void OnJobCompleted(string jobName)
{
	// ... existing code ...

	// NEW: Refresh Mount tab if loaded
	if (mountBackupTabView != null && !mountBackupTabView.IsDisposed)
	{
		// Option A: Call refresh method if it exists
		if (mountBackupTabView.HasRefreshMethod)
			mountBackupTabView.RefreshAvailableBackups();

		// Option B: Recreate the form
		// mountBackupTabView?.Dispose();
		// mountBackupTabView = null;
		// EnsureMountBackupTabLoaded();
	}
}
```

**In MountBackupTabForm.cs:**
```csharp
// Add public refresh method
public void RefreshAvailableBackups()
{
	try
	{
		LoadAvailableBackups();
	}
	catch (Exception ex)
	{
		MessageBox.Show($"Failed to refresh: {ex.Message}", "Refresh Error");
	}
}
```

**Benefits:**
- ✅ Mount tab stays in sync with other tabs
- ✅ Automatic refresh on job completion
- ✅ User doesn't need to close/reopen UI

---

## Implementation Priority

### High Priority (Do First)
1. **Option 1: Add File Lock Resilience** - Prevents empty lists
   - Modify GetAvailableBackups() to skip locked files
   - Modify GetRestoreBackupEntryTimestamp() to have fallback
   - Affects all tabs immediately

### High Priority (Do Next)
2. **Option 3: Auto-Refresh Mount Tab** - Ensures consistency
   - Add RefreshAvailableBackups() method to MountBackupTabForm
   - Hook to job completion event in MainForm
   - Ensures all tabs stay synchronized

### Medium Priority (Enhancement)
3. **Show "Locked Files" Indicator** - User feedback
   - Display message: "Some backups are currently being used and may not appear"
   - Show during active backup operations
   - Clears when backup completes

---

## Code Changes Required

### 1. MainForm.cs - GetAvailableBackups() (Lines 765-787)
**Change:** Add try-catch for file enumeration failures

### 2. MainForm.cs - GetRestoreBackupEntryTimestamp() (Lines 1654-1659)
**Change:** Add fallbacks for locked files

### 3. MountBackupTabForm.cs - LoadAvailableBackups() (Lines 357-390)
**Change:** Add try-catch for file access failures

### 4. MountBackupTabForm.cs - Add Refresh Method
**Change:** Public RefreshAvailableBackups() method

### 5. MainForm.cs - Job Completion Handler
**Change:** Call mountBackupTabView.RefreshAvailableBackups() after backup

---

## Expected Result After Fix

| Scenario | Before | After |
|----------|--------|-------|
| **Refresh during backup** | ❌ Empty list | ✅ Shows accessible backups |
| **Mount tab during backup** | ❌ Empty list | ✅ Shows accessible backups |
| **After backup completes** | ⚠️ Restore OK, Mount broken | ✅ All tabs sync'd |
| **Locked file in backup** | ❌ Crashes list | ✅ Shows other files, skips locked |
| **UI restart required** | ⚠️ Yes (for Mount) | ✅ No |

---

## Testing Checklist

After implementing fix:

- [ ] Start a large backup (takes >30 seconds)
- [ ] While backup running, click "Refresh" on Restore tab → Should show backups
- [ ] While backup running, switch to Verify tab → Should show backups
- [ ] While backup running, switch to Mount tab → Should show backups
- [ ] Check that locked backup file is skipped (not in list)
- [ ] Check that other backups still visible
- [ ] Let backup complete
- [ ] Verify all three tabs show same list of backups
- [ ] Verify no "Access denied" error messages appear
- [ ] Verify timestamp sorting still works correctly

---

## Notes

**Why This Matters:**
- Currently, refreshing during backup gives false impression that no backups exist
- User may think backup failed or got deleted
- Mount tab recovery delay is confusing UX

**Long-Term Consideration:**
- Consider caching backup list (check cache validity on refresh)
- Could reduce filesystem I/O and improve performance
- Would also eliminate lock contention issues

**Files Involved:**
- `BackupUI\WinForms\MainForm.cs` (Restore, Verify tabs)
- `BackupUI\WinForms\MountBackupTabForm.cs` (Mount tab)
- `BackupUI\WinForms\MainForm.cs` (Job completion event)
