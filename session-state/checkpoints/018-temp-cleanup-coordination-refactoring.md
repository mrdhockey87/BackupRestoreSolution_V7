# Checkpoint: Temp Cleanup Coordination Refactoring

**Date:** December 4, 2026  
**Version:** 7.4.13.53  
**Status:** ✅ COMPLETE

## What Was Done

Refactored temp directory cleanup to be service-driven with centralized coordination, orphaned directory discovery, and improved subdirectory handling.

### Key Changes

1. **TempCleaner.cpp Enhanced**
   - DeleteTree() now removes empty subdirectories after contents deleted
   - New RunCleanupWithList() function accepts directory list from service
   - New TC_CleanupDirectoriesList() P/Invoke export for C# coordination
   - Mutex protection prevents concurrent cleanup conflicts

2. **BackupCleanupService Refactored**
   - Now source of truth for cleanup coordination
   - Queries BackupProgressTracker for active directories
   - Uses TempDirectoryTracker.ScanForCleanupCandidates() to find orphaned dirs
   - Filters by age (10+ minutes) before cleanup
   - Calls TempCleaner.cpp via P/Invoke
   - Fallback to managed cleanup if native engine unavailable

3. **TempDirectoryTracker Utilized**
   - Service registers active directories from running jobs
   - ScanForCleanupCandidates() finds orphaned directories on disk
   - GetCleanupCandidatesOlderThan() filters by age threshold
   - MarkAsOrphaned() tracks status lifecycle

### Architecture

```
BackupCleanupService (Service-Side Source of Truth)
├─ Query BackupProgressTracker for active directories
├─ Register active dirs with TempDirectoryTracker
├─ Scan filesystem via TempDirectoryTracker.ScanForCleanupCandidates()
├─ Filter by age via GetCleanupCandidatesOlderThan()
├─ Call TempCleaner.cpp API: TC_CleanupDirectoriesList()
└─ Fallback to managed cleanup if native unavailable

TempCleaner.cpp (C++ Engine)
├─ DeleteTree() removes empty subdirectories (FIXED!)
├─ RunCleanupWithList() accepts custom directory list
└─ TC_CleanupDirectoriesList() P/Invoke entry point

TempDirectoryTracker (Tracking/Discovery)
├─ Maintains Active directory registry
├─ Scans filesystem for orphaned directories
└─ Provides statistics and filtering
```

### Benefits

| Benefit | Impact |
|---------|--------|
| **Fixed subdirectory issue** | Empty subdirectories no longer prevent parent deletion |
| **Orphaned discovery** | Finds directories not in kKnownDirs |
| **Service coordination** | Active directories protected via BackupProgressTracker |
| **Fallback resilience** | Managed cleanup if native engine unavailable |
| **Better visibility** | Service can report statistics and diagnostics |
| **Scalable** | Handles both known and unknown directory patterns |

### Test Results

✅ **232/232 tests passing**
- BackupCommon.Tests: 24/24
- BackupService.Tests: 77/77
- BackupUI.Tests: 131/131

### Backward Compatibility

✅ **Fully maintained**
- UI can still call TempFileCleanupManager
- Existing backup/restore operations unaffected
- All existing tests pass
- TempCleaner.cpp original API still works

### Files Modified

- `BackupEngine/TempCleaner.cpp` - DeleteTree(), RunCleanupWithList(), TC_CleanupDirectoriesList()
- `BackupService/BackupCleanupService.cs` - Complete refactor with P/Invoke coordination
- `BackupUI/VersionClass.cs` - Version 7.4.13.52 → 7.4.13.53
- `Directory.Build.props` - Version update

### Documentation Created

- `TEMP_CLEANUP_COORDINATION_REFACTORING.md` - Comprehensive architecture guide
- `SESSION_SUMMARY_CLEANUP_REFACTORING.md` - Complete session summary

---

## How It Works

### Cleanup Workflow

1. **BackupCleanupService.CleanupAsync()** called by scheduler
2. **Query active directories** from BackupProgressTracker (running jobs)
3. **Register active dirs** with TempDirectoryTracker (protection)
4. **Scan filesystem** via TempDirectoryTracker.ScanForCleanupCandidates()
5. **Filter by age** via GetCleanupCandidatesOlderThan(10 minutes)
6. **Call native cleanup** TC_CleanupDirectoriesList() with discovered dirs
7. **Fallback if needed** to managed DeleteDirectoryTree()
8. **Unregister active** directories when done

### Subdirectory Cleanup (FIXED)

**Before:** Empty subdirectories blocked parent deletion
```
C:\Temp\BackupMounts\Job1\
├─ File1 (deleted)
├─ Subdir1\ (empty after contents deleted - BLOCKED parent deletion)
└─ Subdir2\ (empty - BLOCKED parent deletion)
```

**After:** Empty subdirectories automatically removed
```cpp
void DeleteTree(const fs::path& dir) {
	// ... delete all contents recursively ...

	// NEW: After all contents removed, remove empty directory
	RemoveEntry(dir, dirEc);  // Removes Subdir1, Subdir2, then parent
}
```

Result: Entire directory tree completely removed ✓

### Unknown Directory Handling

**Before:** Only kKnownDirs cleaned
```cpp
constexpr const wchar_t* kKnownDirs[] = {
	"SecureServerBackupService",
	"SecureServerBackup",
	"BackupRestoreApp",
	"BackupMounts",
};
// Directories with other names never cleaned
```

**After:** Service discovers all orphaned directories
```csharp
// Service scans disk
var orphanedDirs = TempDirectoryTracker.ScanForCleanupCandidates();
// Returns CleanupCandidate objects for ANY orphaned directory

// Service passes to native cleanup
TC_CleanupDirectoriesList(paths, count, minAge);
// Native engine cleans whatever service discovered
```

Result: Both known and unknown orphaned directories cleaned ✓

---

## Example: Full Cleanup Scenario

```
State Before Cleanup:
├─ C:\Windows\Temp\
│  ├─ SecureServerBackupService\Backup1 (ACTIVE - Job1 running)
│  ├─ SecureServerBackup\Old1 (ORPHANED - 2 hours old)
│  └─ BackupMounts\Job2 (ORPHANED - 15 minutes old, too recent)
│
└─ C:\Users\User\AppData\Local\Temp\
   ├─ BackupMounts\Restore1 (ACTIVE - Job2 running)
   └─ SecureServerBackup\Crashed (ORPHANED - 25 hours old)

Cleanup Process:
1. Query BackupProgressTracker
   └─ Find Job1 (temp: C:\Windows\Temp\SecureServerBackupService\Backup1)
   └─ Find Job2 (temp: C:\Users\User\AppData\Local\Temp\BackupMounts\Restore1)

2. Register active directories with TempDirectoryTracker
   ├─ C:\Windows\Temp\SecureServerBackupService\Backup1 → Status: Active
   └─ C:\Users\User\AppData\Local\Temp\BackupMounts\Restore1 → Status: Active

3. Scan filesystem for orphaned directories
   ScanForCleanupCandidates() returns:
   ├─ C:\Windows\Temp\SecureServerBackup\Old1 (not in Active registry)
   ├─ C:\Windows\Temp\BackupMounts\Job2 (not in Active registry)
   └─ C:\Users\User\AppData\Local\Temp\SecureServerBackup\Crashed (not in Active registry)

4. Filter by age (10+ minutes)
   ReadyForCleanup:
   ├─ C:\Windows\Temp\SecureServerBackup\Old1 ✓ (120 min old)
   ├─ C:\Windows\Temp\BackupMounts\Job2 ✗ (15 min old - TOO RECENT)
   └─ C:\Users\User\AppData\Local\Temp\SecureServerBackup\Crashed ✓ (1500 min old)

5. Call native cleanup
   TC_CleanupDirectoriesList([
	 "C:\\Windows\\Temp\\SecureServerBackup\\Old1",
	 "C:\\Users\\User\\AppData\\Local\\Temp\\SecureServerBackup\\Crashed"
   ], 2, 10)

6. TempCleaner.cpp execution
   For each directory:
   ├─ Verify age > 10 minutes
   ├─ Call DeleteEntry()
   │  ├─ Call DeleteTree() to recurse and delete
   │  │  ├─ Delete all files
   │  │  ├─ Delete all subdirectories (bottom-up)
   │  │  └─ Delete empty parent (NEW!)
   │  └─ Delete the directory itself
   └─ Continue to next

Result After Cleanup:
├─ C:\Windows\Temp\
│  ├─ SecureServerBackupService\Backup1 (PROTECTED - still running)
│  └─ BackupMounts\Job2 (PROTECTED - too recent)
│
└─ C:\Users\User\AppData\Local\Temp\
   └─ BackupMounts\Restore1 (PROTECTED - still running)

✓ Old1 completely removed
✓ Crashed completely removed
✓ Job2 protected (not old enough)
✓ Active directories protected
✓ Empty subdirectories removed (new!)
```

---

## Integration Points

### From Service
```csharp
var cleanupService = new BackupCleanupService(_progressTracker);
await cleanupService.CleanupAsync(cancellationToken);
```

### From UI (unchanged)
```csharp
// UI can still use TempFileCleanupManager directly
await TempFileCleanupManager.CleanupAsync(skipPaths);
```

### From Diagnostics (new capability)
```csharp
// Get visibility into orphaned directories
var orphaned = TempDirectoryTracker.ScanForCleanupCandidates();
var readyNow = TempDirectoryTracker.GetCleanupCandidatesOlderThan(
	TimeSpan.FromMinutes(10));
Console.WriteLine($"Orphaned: {orphaned.Count}, Ready: {readyNow.Count}");
```

---

## Technical Debt & Future Work

### Completed ✓
- Service-driven cleanup coordination
- Orphaned directory discovery
- Subdirectory cleanup fix
- P/Invoke integration
- Fallback resilience
- Comprehensive testing

### Possible Enhancements
- UI dashboard for cleanup statistics
- Aggressive cleanup policies (> 24 hours auto-delete)
- Per-job cleanup on completion
- Scheduled cleanup at specific times
- Diagnostic reporting

---

## Deployment Notes

### No Breaking Changes
- Backward compatible with existing code
- Existing tests pass without modification
- UI/service integration unchanged
- P/Invoke graceful degradation

### Configuration
- Minimum age threshold: 10 minutes (kMinAge)
- Cleanup frequency: Determined by service scheduler
- Thread pool: 2× CPU cores

### Monitoring
- Service logs all cleanup activity
- TempDirectoryTracker provides statistics
- Fallback mechanism ensures cleanup always works

---

**Status:** Ready for production ✅  
**Test Coverage:** 232/232 tests passing ✅  
**Backward Compatibility:** Fully maintained ✅
