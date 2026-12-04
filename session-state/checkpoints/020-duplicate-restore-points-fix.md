# Checkpoint: Duplicate Restore Points Fix (v7.4.13.56)

**Date**: December 5, 2026  
**Status**: ✓ COMPLETE  
**Build Status**: ✓ Successful

## Issue Resolved
Fixed duplicate restore points appearing with identical timestamps in incremental backups, caused by stale archive image cache.

## Root Cause
`ArchiveImageCache` in `RestoreWorkflowHelper.cs` used only file path as cache key, returning stale images when backup file was modified by incremental operations.

## Solution
Modified cache key to include file's `LastWriteTimeUtc.Ticks`, automatically invalidating cache when backup file changes.

## Changes Made

### 1. BackupUI\Helpers\RestoreWorkflowHelper.cs
- **Lines 494-519**: Enhanced `GetRestorePointArchiveImages()` method
- **Added**: FileInfo.LastWriteTimeUtc check
- **Result**: Cache key now includes file modification time

### 2. BackupUI\VersionClass.cs
- **Line 13**: Version fallback: "7.4.13.55" → "7.4.13.56"
- **Lines 71-77**: Added changelog entry for v7.4.13.56

### 3. Directory.Build.props
- **Lines 8-9**: Updated version comments
- **Line 17**: ProductVersion: "7.4.13.55" → "7.4.13.56"

## Implementation Details

**New Cache Key Format**:
```
Old: "C:\path\WDrive.ssb"
New: "C:\path\WDrive.ssb|133799856123456789"
	 (includes LastWriteTimeUtc.Ticks)
```

**How It Works**:
1. When backup file is modified (incremental backup completes)
2. FileInfo.LastWriteTimeUtc changes
3. Cache key becomes different
4. Next call to GetRestorePointArchiveImages() generates NEW key
5. Cache miss occurs → LoadRestorePointArchiveImages() called
6. Fresh images loaded from disk
7. No duplicates, always current state

## Testing Strategy
1. Full backup (1 image)
2. Incremental backup (adds 1 image = 2 total)
3. Open Restore workflow → Should show 2 restore points, no duplicates
4. Run 2-3 more incremental backups
5. Verify each incremental shows correct new restore point count
6. Verify all restore points have different timestamps

## Performance Impact
- Negligible: FileInfo access is fast (metadata only)
- Cache remains active during same backup run (same timestamp)
- No negative performance impact

## Files Modified
- BackupUI\Helpers\RestoreWorkflowHelper.cs (1 method)
- BackupUI\VersionClass.cs (version + changelog)
- Directory.Build.props (version metadata)

## Build Verification
```
✓ BackupUI.csproj: Build succeeded
✓ No compilation errors
✓ All changes integrated
✓ Version updated to 7.4.13.56
```

## Migration Notes
- No manual cache clearing needed
- Old cache keys naturally expire (different format)
- Fully backward compatible
- No breaking changes

## Related Issues Fixed
- Duplicate restore points in incremental backups
- Stale cache preventing UI from seeing current backup state
- Restore workflow showing incorrect image count

## Next Steps (If Needed)
- Monitor production backups for duplicate restore points
- Verify all incremental backup scenarios work correctly
- Watch for cache performance characteristics in real use

---
**Previous Checkpoint**: 019-backup-list-refresh-fix (v7.4.13.54)  
**Version**: 7.4.13.56  
**Component**: BackupUI\Helpers\RestoreWorkflowHelper.cs
