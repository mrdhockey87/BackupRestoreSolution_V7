# Duplicate Restore Points in Incremental Backup - Root Cause Analysis

## Problem Statement
When running incremental backups, the restore workflow creates duplicate restore points with identical timestamps that appear to point to the same restore point in the backup file. 

Example from logs:
- Incremental backup creates 2 images in the same .SSB file
- Restore point dialog shows 2 entries with identical timestamps
- Both entries appear to reference the same image in the archive

## Root Cause Identified

**ArchiveImageCache Invalidation Issue** in `BackupUI\Helpers\RestoreWorkflowHelper.cs`

### The Problem

1. **Cache Key**: `ArchiveImageCache` uses only the backup file path as the cache key:
   ```csharp
   private static readonly ConcurrentDictionary<string, IReadOnlyList<RestorePointArchiveImage>> ArchiveImageCache =
	   new(StringComparer.OrdinalIgnoreCase);
   ```

2. **Cache Usage** (line 501):
   ```csharp
   return ArchiveImageCache.GetOrAdd(backupPath, _ => LoadRestorePointArchiveImages(backupPath));
   ```

3. **What Happens During Incremental Backup**:
   - User clicks "Run Now" to create incremental backup
   - Backup engine appends new images to the same .SSB file
   - Restore workflow is loaded BEFORE the backup completes, caching the OLD image list (fewer images)
   - Backup completes, adding new images to the file
   - User opens Restore workflow AGAIN - cache returns the STALE image list
   - If restore workflow is loaded while backup is running, it may also cache incomplete state

4. **Result**: 
   - Duplicate restore points (images listed multiple times)
   - Incorrect image indices
   - Cache prevents seeing the actual current state of the backup file

### Why This Causes Duplicates

Scenario A: Cache loaded during/after incremental backup completes
- Initial state: Backup file has 1 image
- User requests restore workflow while incremental is running
- Cache loads current state: 1 image
- Incremental completes: Backup file now has 2 images  
- Cache still returns 1 image entry
- Next call to get restore points hits cache: 1 image returned
- CreateRestorePointsForBackupFile creates 1 restore point
- Next refresh loads from file: 2 images
- System shows both old and new restore points

Scenario B: Multiple incremental runs
- Backup 1: 1 image, cached
- Incremental 2: file modified, adds 1 image (total 2), but cache still returns 1 image if accessed during backup
- Incremental 3: file modified, adds 1 image (total 3), cache stale again
- Result: Mismatch between cached count and actual count

## Solution Options

### Option 1: Include File Modification Time in Cache Key (Recommended)
- Cache key: `"{backupPath}|{lastWriteTime.Ticks}"`
- Detects when backup file has been modified
- Cache remains valid during the backup run
- Simple and efficient

### Option 2: Invalidate Cache After Backup Completion
- Add mechanism to clear cache when backup finishes
- Challenge: UI needs to know when backup completed
- Less reliable if multiple backup jobs run

### Option 3: Include File Size in Cache Key
- Cache key: `"{backupPath}|{fileSize}"`
- Detects when backup file grows (images added)
- Similar efficiency to Option 1

### Option 4: Never Cache / Always Reload
- Remove caching entirely
- Performance impact on large archives with many images
- Most reliable but slowest

## Implementation Plan

**Use Option 1: Include file modification time in cache key**

Changes needed:
1. Modify `GetRestorePointArchiveImages()` to include file last-write-time in cache key
2. Use new cache key format: `$"{backupPath}|{new FileInfo(backupPath).LastWriteTimeUtc.Ticks}"`
3. Ensure FileInfo call doesn't throw on file not found
4. Test with incremental backup workflow

Advantages:
- Automatic cache invalidation when file is modified
- No manual cache clearing needed
- Works with concurrent incremental backups
- Minimal performance impact

## Testing Strategy

1. Create full backup of disk/files
2. Create incremental backup (image count should increase by 1 per volume/set)
3. Open Restore workflow - should show correct number of restore points
4. Create another incremental backup
5. Open Restore workflow - should show updated number of restore points
6. Verify no duplicate restore points appear
7. Verify restore points have different timestamps (incrementally)
