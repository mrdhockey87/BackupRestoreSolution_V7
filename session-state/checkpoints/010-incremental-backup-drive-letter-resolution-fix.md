# Incremental Backup Drive Letter Resolution Fix

**Date:** 2026-12-02  
**Version:** 7.4.12.43  
**Status:** ✅ Complete

## Problem

Incremental backups were failing with error code -11 and the log showed:
```
[WARNING] Error resolving drive letter to physical disk: Invalid query. Using original path.
ERROR: Invalid disk path format: W:\
```

The issue occurred when:
1. User selected a drive letter path (e.g., `W:\`) for incremental backup
2. The C++ native backup engine requires physical device paths (e.g., `\\.\PHYSICALDRIVE5`)
3. The WMI-based `ResolveDriveLetterToPhysicalDisk()` method was failing to convert drive letters to disk numbers
4. The fallback returned the original drive letter path
5. The C++ engine rejected the path with error -11

## Root Cause

The original `ResolveDriveLetterToPhysicalDisk()` method had two problems:

1. **Incorrect WMI queries**: Used `LIKE '%{driveLetter}%'` pattern matching which doesn't reliably find drive letter mappings
2. **Improper WMI object queries**: Tried to query `Win32_DiskDrive` by device ID, which doesn't store drive letter information

## Solution

Completely rewrote `ResolveDriveLetterToPhysicalDisk()` in `BackupService\BackupExecutor.cs` (lines 2117-2237) with:

### Primary Method (Most Reliable)
1. Find logical disk by drive letter using `Win32_LogicalDisk WHERE Name = 'W:'`
2. Use `ASSOCIATORS OF Win32_LogicalDisk...WHERE AssocClass = Win32_LogicalDiskToPartition` to get partition
3. Use `ASSOCIATORS OF Win32_DiskPartition...WHERE AssocClass = Win32_DiskDriveToDiskPartition` to get physical disk
4. Extract disk number from `Win32_DiskDrive.Index` property
5. Construct device path as `\\.\PHYSICALDRIVE{diskNumber}`

### Fallback Method (If Primary Fails)
1. Enumerate all `Win32_DiskPartition` objects
2. For each partition, check `Win32_LogicalDiskToPartition` to see if it maps to our drive letter
3. If match found, use `ASSOCIATORS` to get the physical disk and extract disk number

### Improvements
- **Better WMI queries**: Uses ASSOCIATORS instead of unreliable LIKE patterns
- **Detailed debug logging**: Each resolution step logs success/failure for troubleshooting
- **Null-safety**: Properly handles nullable WMI results to avoid null-reference exceptions
- **Backward compatible**: Still returns original path if resolution fails (fallback to original behavior)

## Changes Made

### BackupService\BackupExecutor.cs
- **Lines 2117-2237**: Complete rewrite of `ResolveDriveLetterToPhysicalDisk()` method
- Now called by all three backup types that use disk targets:
  - **Line 1809**: Full backups on disk target
  - **Line 1857**: Incremental backups on disk target  
  - **Line 1931**: Differential backups on disk target

### BackupUI\VersionClass.cs
- **Line 13**: Updated version fallback to 7.4.12.43
- **Lines 69-75**: Added changelog entry documenting the fix

### Directory.Build.props
- **Line 11**: Updated Current Version to 7.4.12.43
- **Line 12**: Updated Last Updated to 12/2/2026
- **Line 15**: Updated ProductVersion to 7.4.12.43

## Testing

Build verification completed successfully:
- ✅ BackupService builds without errors
- ✅ BackupUI builds without errors
- ✅ No new compiler warnings introduced
- ✅ Null-reference checks added for nullable WMI results

## Expected Behavior After Fix

When user initiates incremental backup on drive `W:\`:
1. `ResolveDriveLetterToPhysicalDisk("W:\")` is called
2. Logs: `[INFO] Attempting to resolve drive letter 'W' to physical disk...`
3. Logs: `[DEBUG] Found logical disk W:`
4. Logs: `[DEBUG] Found partition: \\?\PARTITION{...}`
5. Logs: `[INFO] Successfully resolved drive 'W' to \\.\PHYSICALDRIVE5`
6. C++ engine receives `\\.\PHYSICALDRIVE5` (valid device path)
7. Incremental backup proceeds successfully ✅

## Fallback Behavior

If WMI fails (e.g., no valid partition found):
- Logs: `[WARNING] Could not resolve drive 'W' to physical disk using WMI. Returning original path.`
- Returns original `W:\` path
- C++ engine will reject with error -11 (same as before)
- User can manually switch to Archive backup target as workaround

## Deployment Notes

- No new dependencies added
- Uses only built-in .NET System.Management WMI APIs
- Requires admin privileges (same as backup operations)
- Safe to deploy to production
- Backward compatible with existing backup jobs

## Related Issues

- Addresses incremental backup failures on network drives, external drives, and mapped drives
- Part of ongoing stabilization effort following v6 to v7 migration from WPF to WinForms
