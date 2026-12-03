# TempDirectoryTracker Architecture - Visual Summary

## Component Interaction Diagram

```
┌─────────────────────────────────────────────────────────────────────┐
│                     Backup/Restore Application                       │
├─────────────────────────────────────────────────────────────────────┤
│                                                                       │
│  ┌──────────────────────┐         ┌──────────────────────┐          │
│  │  BackupProgressTracker                BackupCleanupService       │
│  │  ─────────────────────         ─────────────────────             │
│  │  ✓ Track active jobs           ✓ Query cleanup candidates      │
│  │  ✓ Store temp paths            ✓ Build skip list              │
│  │  ✓ Store mount paths           ✓ Coordinate cleanup           │
│  └──────────────────────┘         └──────────────────────┘          │
│         ▲                                     ▲                       │
│         │ reports temp/mount paths           │ protects active dirs  │
│         │                                    │                       │
│  ┌────────────────────────────────────────────────────────────┐    │
│  │            TempDirectoryTracker (ENHANCED)                │    │
│  ├────────────────────────────────────────────────────────────┤    │
│  │                                                              │    │
│  │  ACTIVE REGISTRY                SCAN & IDENTIFY            │    │
│  │  ───────────────                 ─────────────────         │    │
│  │  ✓ RegisterDirectory()           ✓ ScanForCleanupCandidates()  │
│  │  ✓ UnregisterDirectory()         ✓ GetOrphanedDirectoryCount()│
│  │  ✓ MarkAsOrphaned()              ✓ GetOrphanedDirectoriesTotalSize()│
│  │  ✓ IsDirectoryActive()           ✓ GetCleanupCandidatesOlderThan()  │
│  │  ✓ GetActiveDirectories()        ✓ CleanupCandidate info     │
│  │  ✓ GetAllTrackedDirectories()    ✓ TempDirectoryStatus enum  │
│  │                                                              │
│  └────────────────────────────────────────────────────────────┘    │
│         ▲                                      │                     │
│         │ protected from deletion              │ identifies orphaned │
│         │                                      ▼                     │
│  ┌──────────────────────────────────────────────────────────┐      │
│  │         TempFileCleanupManager (UI-side)                 │      │
│  │         ─────────────────────────────────────            │      │
│  │  • Runs async cleanup on background thread               │      │
│  │  • Fire-and-forget pattern (non-blocking)                │      │
│  │  • Respects skipPaths from BackupCleanupService          │      │
│  │  • Reports progress to logging system                    │      │
│  └──────────────────────────────────────────────────────────┘      │
│         │                                                            │
│         └──────────────────────┬───────────────────────────────────│
└────────────────────────────────│──────────────────────────────────────┘
								 │
								 ▼
		┌────────────────────────────────────────────┐
		│    Windows Temporary Directories           │
		├────────────────────────────────────────────┤
		│  %WINDIR%\Temp                             │
		│  %LOCALAPPDATA%\Temp                       │
		│                                            │
		│  SecureServerBackup/      ← Scan finds    │
		│  SecureServerBackupService/               │
		│  BackupMounts/                            │
		│  BackupRestoreApp/                        │
		│                                            │
		│  [X] Active (protected)    ← No delete    │
		│  [X] Orphaned (can delete) ← Cleanup      │
		└────────────────────────────────────────────┘
								 │
								 ▼
		┌────────────────────────────────────────────┐
		│  C++ TempCleaner.cpp                       │
		├────────────────────────────────────────────┤
		│  ✓ Runs periodically (helper process)      │
		│  ✓ Respects 10-minute minimum age          │
		│  ✓ Deletes safe directories                │
		│  ✓ Outputs debug messages                  │
		└────────────────────────────────────────────┘
```

## Data Flow: Backup Operation

```
1. BACKUP STARTS
   ├─ Create temp directory
   ├─ TempDirectoryTracker.RegisterDirectory()
   │  └─ Status = Active
   └─ Run backup (temp files created)

2. BACKUP COMPLETES
   ├─ Temp files still in place
   ├─ TempDirectoryTracker.MarkAsOrphaned()
   │  └─ Status = Orphaned
   └─ Wait 10+ minutes

3. CLEANUP SCAN
   ├─ TempDirectoryTracker.ScanForCleanupCandidates()
   │  └─ Returns CleanupCandidate with:
   │     • FullPath
   │     • Age (now > 10 minutes)
   │     • SizeBytes
   │     • FileCount
   │     • DirectoryCount
   └─ BackupCleanupService builds skip list

4. CLEANUP EXECUTION
   ├─ TempCleaner.cpp runs
   ├─ Finds orphaned directories
   ├─ Skips any in BackupProgressTracker
   ├─ Deletes old temp directories
   └─ Reports recovery

5. CLEANUP CONFIRMATION
   ├─ Verify directory deleted
   ├─ TempDirectoryTracker.UnregisterDirectory()
   │  └─ Remove from tracking
   └─ Update statistics
```

## Data Flow: Concurrent Operations

```
Scenario: Multiple restores in progress

Time  Restore A                  Restore B              BackupProgressTracker
─────────────────────────────────────────────────────────────────────────────
0s    RegisterDirectory()         ───                   Active: {Path_A}
	  Status = Active

5s    ───                        RegisterDirectory()    Active: {Path_A, Path_B}
								 Status = Active

10s   Complete                   ───                    Active: {Path_A, Path_B}
	  MarkAsOrphaned()
	  Status = Orphaned          

15s   ───                        Complete               Active: {Path_B}
								 MarkAsOrphaned()       (Path_A orphaned)
								 Status = Orphaned

20s   ScanForCleanupCandidates() scans filesystem
	  ├─ Finds Path_A (orphaned, >10min old)
	  ├─ Finds Path_B (orphaned, <1min old)
	  ├─ BackupProgressTracker shows Path_B active? NO
	  ├─ But Path_B is in Memory as Orphaned
	  └─ Returns [Path_A]

25s   TempCleaner.cpp:
	  ├─ Cleans Path_A (found on disk)
	  └─ Path_B still exists, will clean on next cycle (>10min)

30s   UnregisterDirectory(Path_A)  Active: {Path_B}
	  Path_A removed from tracking
```

## Status Lifecycle

```
					┌──────────────┐
					│   ACTIVE     │
					│  (In Use)    │
					└──────┬───────┘
						   │
					MarkAsOrphaned()
						   │
						   ▼
					┌──────────────┐
					│  ORPHANED    │
					│  (Waiting)   │
					└──────┬───────┘
						   │
			  ScanForCleanupCandidates() identifies
			  TempCleaner.cpp begins deletion
						   │
						   ▼
					┌──────────────┐
					│  CLEANING    │
					│  (Deleting)  │
					└──────┬───────┘
						   │
			  Deletion completes successfully
						   │
						   ▼
					┌──────────────┐
					│  CLEANED     │
					│  (Removed)   │
					└──────┬───────┘
						   │
				 UnregisterDirectory() called
						   │
						   ▼
					┌──────────────┐
					│  NOT TRACKED │
					└──────────────┘
```

## Key Design Principles

### 1. Thread Safety
- All mutable state protected by SyncLock
- Concurrent access from UI thread and service threads
- Atomic status transitions

### 2. Protection of Active Operations
- Active registry prevents deletion during operation
- Status transitions are atomic
- Race conditions handled gracefully

### 3. Graceful Degradation
- Filesystem errors don't throw exceptions
- Inaccessible directories skipped
- Partial results returned on error
- Never blocks other operations

### 4. Performance Optimization
- Directory scanning only periodic (not on every operation)
- Quick lookups on active registry
- Early exits on filesystem errors
- Minimal locking contention

### 5. Coordination Pattern
- Multiple components can query without locks
- BackupProgressTracker is source of truth for running jobs
- TempDirectoryTracker handles orphaned identification
- TempCleaner.cpp does actual deletion

## Future Enhancement Points

```
Enhanced UI Dashboard
├─ Show statistics
├─ Manual cleanup trigger
└─ Orphaned directory explorer

Aggressive Cleanup Policies
├─ Auto-cleanup very old dirs
├─ Size-based thresholds
└─ Scheduled cleanup jobs

Deep Service Integration
├─ Service-side cleanup coordination
├─ Periodic statistics reporting
└─ Cleanup telemetry

Backup Job Tracking
├─ Auto-register on start
├─ Auto-unregister on complete
└─ Shared mount path coordination
```

---

This architecture ensures:
✅ No temp files are deleted during operations
✅ Orphaned files are eventually cleaned
✅ Clear visibility into cleanup opportunities
✅ Thread-safe concurrent access
✅ Graceful error handling
✅ Foundation for future enhancements
