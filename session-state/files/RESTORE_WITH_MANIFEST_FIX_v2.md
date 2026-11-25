# RestoreWithManifest Fix - Version 7.4.12.22

## Problem
When attempting to restore selected files and folders using `RestoreWithManifest()`, the restore would complete successfully but **no files were actually copied** to the destination directory. The manifest contained the correct file paths like:
```
\\1TB_PCIE_SSD\Signatures
\\1TB_PCIE_SSD\Signatures\254b6eb3-4cdc-4ac1-a750-4edf04dcf553.tiff
```

But nothing was being restored to the destination.

## Root Cause
The original implementation was:
1. ❌ Mounting the entire WIM archive using `TryResolveBackupContentRoot()`
2. ❌ Parsing the manifest to get list of items
3. ❌ Looking for paths in the mounted filesystem
4. ❌ The paths didn't exist in the mounted structure
5. ❌ Silently failing but still returning success (0)

## Solution - Using Windows WIMGAPI
Completely rewrote `RestoreWithManifest()` to use the proper Windows WIM API:

### Implementation Flow
```cpp
1. WIMCreateFile()          // Open backup WIM file
2. WIMSetTemporaryPath()    // Set temp directory for decompression
3. WIMLoadImage(hWim, 1)    // Load image 1 from WIM
4. For each item in manifest:
   - WIMExtractImagePath()  // Extract directly from WIM to destination
5. WIMCloseHandle()         // Clean up handles
```

### Key Code Sections

**1. Opening the WIM File:**
```cpp
HANDLE hWim = WIMCreateFile(
	const_cast<PWSTR>(backupPath),
	WIM_GENERIC_READ,
	WIM_OPEN_EXISTING,
	0,
	0,
	nullptr);
```

**2. Setting Temp Path for Decompression:**
```cpp
wchar_t tempPath[MAX_PATH] = {};
if (GetTempPathW(MAX_PATH, tempPath) > 0) {
	WIMSetTemporaryPath(hWim, tempPath);
}
```

**3. Loading the Image:**
```cpp
HANDLE hImage = WIMLoadImage(hWim, 1);  // 1-based index
```

**4. Extracting Each Item:**
```cpp
// Strip leading backslashes from manifest path
std::wstring wimPath = item;
size_t firstChar = wimPath.find_first_not_of(L"\\/");
if (firstChar != std::wstring::npos) {
	wimPath = wimPath.substr(firstChar);
}

// Build destination: destPath + wimPath
fs::path fullTargetPath = destRootPath / wimPath;

// Create parent directories on destination
fs::create_directories(fullTargetPath.parent_path(), ec);

// Extract from WIM using WIMExtractImagePath
WIMExtractImagePath(
	hImage,
	const_cast<PWSTR>(wimPath.c_str()),
	const_cast<PWSTR>(fullTargetPath.wstring().c_str()),
	0);  // No flags
```

## Example
Given:
- **Backup:** `D:\Backups\MyBackup.ssb` (WIM file)
- **Destination:** `E:\Restored`
- **Manifest:** `\\1TB_PCIE_SSD\Signatures\nfile.tiff`

Flow:
1. `WIMCreateFile("D:\Backups\MyBackup.ssb")` → opens WIM
2. `WIMLoadImage(hWim, 1)` → loads image 1
3. For `\\1TB_PCIE_SSD\Signatures`:
   - Strip leading `\` → `1TB_PCIE_SSD\Signatures`
   - Target: `E:\Restored\1TB_PCIE_SSD\Signatures`
   - `WIMExtractImagePath(hImage, "1TB_PCIE_SSD\Signatures", "E:\Restored\1TB_PCIE_SSD\Signatures", 0)`
4. Same for file: `.tiff`
5. Return success if at least one item extracted

## Advantages
✅ **Direct extraction** - No mounting overhead  
✅ **Efficient** - WIM decompression handled by Windows API  
✅ **No temp mounts** - No mount points cluttering filesystem  
✅ **Proper error codes** - `GetLastError()` for diagnostics  
✅ **Works with files and directories** - WIMExtractImagePath handles both  
✅ **Progress reporting** - Callback reports each item extracted  

## Versioning
- **New Version:** 7.4.12.22
- **Date:** 11/22/2026
- **Files Updated:**
  - `BackupEngine\RestoreEnhanced.cpp` - RestoreWithManifest() implementation
  - `BackupUI\VersionClass.cs` - version_fallback_number and changelog
  - `Directory.Build.props` - ProductVersion

## Windows WIMGAPI Functions
| Function | Purpose |
|----------|---------|
| `WIMCreateFile` | Opens WIM file for reading |
| `WIMSetTemporaryPath` | Sets temp directory for decompression |
| `WIMLoadImage` | Loads specific image from WIM (1-based index) |
| `WIMExtractImagePath` | Extracts path from image to destination |
| `WIMCloseHandle` | Closes image/WIM handles |

## Build Status
✅ **Build Successful** - No compilation errors
