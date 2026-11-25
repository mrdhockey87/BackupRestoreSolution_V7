# Restore Selected Items Issue Analysis

## Problem Description
When attempting to restore only selected files and folders, the restore completes but no files are actually restored to the destination path. The manifest appears to be passed correctly but the restore fails silently.

## File Flow Analysis

### 1. RestoreFileSelectionForm.cs (C# UI Layer)
**Location:** `BackupUI\WinForms\RestoreFileSelectionForm.cs:187-189`

**Current Flow:**
```csharp
if (restoreSelection.ScopeKind == RestoreScopeKind.SelectedItems && restoreSelection.SelectedItems.Count > 0)
{
	string manifest = string.Join(Environment.NewLine, restoreSelection.SelectedItems);
	result = BackupEngineInterop.RestoreWithManifest(
		preparedBackup.WorkingPath,          // Mounted/prepared backup path
		destinationPath,                      // User-selected destination
		manifest,                             // List of selected items (newline-separated)
		overwriteCheckBox.Checked,            // Whether to overwrite existing
		restoreSystemState: false,            // No system state for file restore
		preservePermissions: false,           // No permission preservation
		wrappedCallback);                     // Progress callback
}
```

**What Gets Passed:**
- **manifest**: String containing selected file/folder paths, one per line
  - Example: `"Users\Admin\Documents\nUsers\Admin\Desktop\Report.txt"`
- **preparedBackup.WorkingPath**: Path to mounted/extracted backup archive
- **destinationPath**: User's chosen restore target path

### 2. RestoreEnhanced.cpp (C++ Engine Layer)
**Location:** `BackupEngine\RestoreEnhanced.cpp:263-462` - `RestoreWithManifest()` function

**Current Implementation Issues:**

#### Issue #1: Manifest Parsing (Line 285-291)
```cpp
std::wistringstream manifestStream(manifest);
std::vector<std::wstring> itemsToRestore;
std::wstring line;

while (std::getline(manifestStream, line)) {
	std::wstring normalizedItem = NormalizeManifestItem(line);
	if (!normalizedItem.empty()) {
		itemsToRestore.push_back(normalizedItem);
	}
}
```
✓ **This part works correctly** - reads newline-separated items from manifest string

#### Issue #2: Path Construction (Line 319)
```cpp
std::wstring sourcePath = CombineRestorePath(contentRoot, item);
std::wstring targetPath = restoreToOriginal ? item : (destination + L"\\" + item);
```

**CRITICAL PROBLEM HERE:**
- `sourcePath` is correctly built from `contentRoot` + selected item path from manifest
- `targetPath` construction has issues:
  - If `destination` is empty, falls back to original path (incorrect for user-selected restore)
  - If destination is provided, it concatenates: `destination + "\" + item`
  - **Example issue:**
	- Selected item: `Users\Admin\Documents`
	- User destination: `D:\RestoreHere`
	- Result target: `D:\RestoreHere\Users\Admin\Documents`
	- But the source might not have the correct content

#### Issue #3: Source Existence Check (Line 324)
```cpp
if (fs::exists(sourcePath)) {
	// ... restore logic
}
else {
	// Source doesn't exist
	if (callback) {
		std::wstring msg = L"Warning: Source not found: " + item;
		callback(percentage, msg.c_str());
	}
}
```

**PROBABLE ROOT CAUSE:** 
If source files don't exist in the mounted backup, nothing is restored. This can happen if:
1. The manifest contains incorrect paths relative to the archive structure
2. The archive mount/extraction didn't work correctly
3. The selected items don't match what's actually in the backup

#### Issue #4: Directory vs File Detection (Lines 325-388)
When source exists, function checks:
- If it's a directory → calls `RestoreFiles()` or `RestoreVolume()`
- If it's a file → copies single file with `fs::copy_file()`

**Problem:** If the manifest contains directory paths without recursion, the function may not restore the entire directory tree

## Likely Causes of No Files Restored

### Root Cause #1: Path Mismatch
The selected items from `RestoreItemSelectionForm` are stored as relative paths like:
- `Users\Admin\Documents`
- `Users\Admin\Desktop\Report.txt`

But when mounted/extracted, the archive structure might be:
- `D:\TempMount\Users\Admin\Documents` (if mount point includes extra path)
- Or the structure might be different depending on how the backup was created

### Root Cause #2: Empty Manifest
If `restoreSelection.SelectedItems` is empty or not properly populated from `RestoreItemSelectionForm`, the manifest will be empty and the function will return error -1 (line 300).

### Root Cause #3: Archive Mount Failure
If the archive mount (line 280-282) fails, `contentRoot` will be empty or invalid, causing all source paths to not exist.

## Diagnostic Information Needed

1. **Debug logs from RestoreWithManifest:**
   - What items are in the parsed manifest?
   - What is the contentRoot path?
   - What is the computed sourcePath for each item?
   - Does sourcePath exist?

2. **Verify RestoreItemSelectionForm:**
   - Are SelectedItems properly populated with the user's choices?
   - Are the paths in correct format (backslash-separated, relative)?

3. **Check Archive Structure:**
   - After mounting, what is the actual directory structure?
   - Do the selected paths exist within the mounted archive?

## Recommended Fixes

### Fix #1: Add Debug Logging to RestoreWithManifest
In `RestoreEnhanced.cpp`, add detailed logging before each restore attempt:
```cpp
// Log parsed manifest items
for (const auto& item : itemsToRestore) {
	std::wstring sourcePath = CombineRestorePath(contentRoot, item);
	// LOG: "Attempting to restore: source={sourcePath}, target={targetPath}, exists={fs::exists(sourcePath)}"
}
```

### Fix #2: Verify Selected Items Path Format
Ensure `RestoreItemSelectionForm.SelectedItems` returns paths relative to archive root, matching the structure after mounting.

### Fix #3: Handle Missing Source Files Gracefully
Current code logs warning but continues. Consider:
- Collecting failed items
- Returning partial success status
- Providing user feedback about which items weren't found

### Fix #4: Test with Logging
Add temporary logging output to RestoreWithManifest showing:
1. Each manifest item parsed
2. contentRoot path  
3. Computed sourcePath and targetPath
4. Whether source exists
5. Result of each restore operation

## Summary
The `RestoreWithManifest` function exists and appears structurally sound, but files aren't being restored because:
1. Source paths likely don't exist in the mounted archive (path mismatch)
2. The manifest might be empty or contain incorrect paths
3. Archive mount may be failing silently
4. The function completes "successfully" (returns 0) even though nothing was restored

The issue is likely a **path format/structure mismatch** between what the UI passes and what exists in the mounted archive.
