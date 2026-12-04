# Duplicate Restore Points in Backup Files - Investigation

## Issue
The user confirmed that **2 actual restore points/images are being written to the .SSB backup file** during incremental backup operations, with identical timestamps. This is NOT a caching/display issue - the duplicates are real, physical images in the archive.

## Hypothesis 1: Volume Enumeration Duplicates
**Location**: BackupEngine\BackupManager_Advanced.cpp, BackupDiskIncremental (lines 2038-2116)

**Code Pattern**:
```cpp
do {
	// Open volume
	for (DWORD i = 0; i < pExtents->NumberOfDiskExtents; i++) {
		if (pExtents->Extents[i].DiskNumber == targetDisk) {
			volumes.push_back(volPath);
			break;  // Break after first extent match
		}
	}
} while (FindNextVolumeW(...));
```

**Issue?**: The `break` statement should prevent adding same volume twice. But what if:
- Volume has 2 extents on same disk
- Inner loop adds volume after first extent
- Inner loop continues (but it's after break) - NO, break exits the for loop

**Conclusion**: Volume enumeration logic looks correct - `break` prevents duplicate adds.

## Hypothesis 2: Image Capture Called Twice
**Could BackupDiskIncremental be calling CaptureToWimImage() twice per volume?**

Looking at lines 2174-2326:
- One for loop over volumes
- One call to CaptureToWimImage() per volume
- No duplicate calls per volume visible

**However**: Check if volume enumeration is finding duplicate volumes:
- If `FindFirstVolumeW`/`FindNextVolumeW` returns same volume twice
- Or if `GetVolumePathNamesForVolumeNameW` returns multiple paths for same volume
- Both paths get added to vector as "different" volumes

## Hypothesis 3: Multiple Drive Letters Issue
**Location**: Lines 2098-2105

```cpp
BOOL success = GetVolumePathNamesForVolumeNameW(
	volumeWithSlash.c_str(),
	driveLetters,
	ARRAYSIZE(driveLetters),
	&driveLetterLen
);

if (success && driveLetterLen > 1 && driveLetters[0] != L'\0') {
	volPath = driveLetters;  // Use first drive letter
} else {
	volPath = volumeWithSlash;  // Fall back to GUID
}
```

**Issue**: The buffer `driveLetters` can contain multiple null-terminated strings (multiple drive letters for same volume). The code uses only the first one (correct).

BUT - What if the volume enumeration itself is broken and finding the same volume twice?

## Hypothesis 4: FindFirstVolume/FindNextVolume Bug
The Windows API `FindFirstVolumeW`/`FindNextVolumeW` could potentially:
- Return same volume twice if system has race conditions
- Return volumes that don't belong to target disk (but code filters by diskNumber)

## Hypothesis 5: Backup Job Configuration Issue
Could the `SourcePaths` in jobs.json contain duplicate paths?
- User mentioned: `"SourcePaths": [ "\\\\.\\PHYSICALDRIVE5", "W:\\", "W:\\$RECYCLE.BIN", ... ]`
- If W:\\ appears twice in some way, two backups might occur

## Key Investigation Questions
1. **User's Disk Setup**: Does W:\\ have multiple drive letters or mount points?
2. **Backup Logs**: What does the log say about volumes found?
   - "Found N volume(s) for incremental backup" - is N correct?
3. **Archive Content**: Are the duplicate images truly identical or slightly different?
4. **Timestamps**: Are timestamps exactly the same or just very close?

## Next Steps
1. Add debug logging to volume enumeration
   - Log each volume found
   - Log each volume added to vector
   - Log count before/after enumeration

2. Check if images in backup file are truly identical
   - Same timestamps
   - Same content
   - Same metadata

3. Check user's disk configuration
   - Does W:\\ have multiple mount points?
   - Is W:\\ a mount point for a volume that also has another drive letter?

## Potential Causes
- Windows bug in FindFirstVolumeW (unlikely but possible)
- Volume has multiple drive letters and both are enumerated (needs break in outer loop?)
- Backup job SourcePaths contain duplicate entries
- System race condition during enumeration
- Previous backup left partial data causing duplicate image creation
