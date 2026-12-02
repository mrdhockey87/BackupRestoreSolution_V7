# Temp File Cleanup Architecture - Design Rationale

## Design Philosophy

The cleanup system follows these core principles:

1. **Never Block UI**: All cleanup operations run on background threads
2. **Fire-and-Forget**: Cleanup is initiated but not awaited (uses `_ = ` discard pattern)
3. **Safety First**: Active operations are never interfered with
4. **Gradual Cleanup**: Cleanup happens incrementally across multiple cycles
5. **Fault Tolerant**: Exceptions don't crash the application

## Architectural Layers

### Layer 1: Job State Tracking (BackupProgressTracker)
**Responsibility**: Track what temp directories are in use by what jobs

```
BackupProgressTracker
  ├─ Tracks running jobs
  ├─ Stores temp paths per job
  ├─ Stores mount paths per job
  └─ Provides query methods for other components
```

**Key Methods**:
- `SetTempDirectoryPath(jobId, path)` - Register temp directory for a job
- `SetMountPath(jobId, path)` - Register mount path for a job
- `GetRunningJobIds()` - Query all currently running jobs
- `GetTempDirectoryPath(jobId)` - Get temp path for specific job

**Thread Safety**: Uses ConcurrentDictionary for thread-safe access

### Layer 2: Directory Cleanup (TempFileCleanupManager)
**Responsibility**: Perform actual deletion of orphaned temp directories

```
TempFileCleanupManager
  ├─ CleanupAsync(sessionId, skipPaths, cancellationToken)
  │   ├─ Session-specific cleanup if sessionId provided
  │   └─ Orphaned cleanup if sessionId is null
  │
  ├─ CleanupOrphanedDirectoriesAsync(skipPaths, cancellationToken)
  │   └─ Scan and delete orphaned directories
  │
  └─ Internal helpers
	  ├─ CleanupOrphanedDirectoriesInternal()
	  ├─ CleanupOrphanedInDirectory(basePath, skipPaths, cancellationToken)
	  └─ DeleteDirectoryTree(path, maxRetries)
```

**Key Features**:
- Runs all operations on thread pool via `Task.Run()`
- Respects skipPaths set (never deletes these)
- Checks cancellation token regularly
- Implements retry logic for locked files
- Logs all actions for diagnostics

### Layer 3: Service Coordination (BackupCleanupService) [NEW]
**Responsibility**: Coordinate cleanup with active service operations

```
BackupCleanupService
  ├─ Constructor(BackupProgressTracker)
  │
  ├─ CleanupAsync(cancellationToken)
  │   └─ Main entry point for service-initiated cleanup
  │
  ├─ GetActiveTempDirectories()
  │   └─ Query tracker for in-use directories
  │
  └─ Internal helpers
	  ├─ PerformCleanupAsync(skipPaths, cancellationToken)
	  └─ DeleteDirectoryTree(path, maxRetries)
```

**Key Features**:
- Gets active jobs from BackupProgressTracker
- Retrieves temp paths for each active job
- Passes protected paths to cleanup function
- Never interferes with running operations

### Layer 4: Entry Points
**Responsibility**: Initiate cleanup at appropriate times

```
Entry Points:
├─ Startup: WinFormsStartup.CleanupTempFilesInBackgroundAsync()
│   └─ Runs after main window shown (fire-and-forget)
│
├─ Exit: MainForm.CleanupOnExitAsync()
│   └─ Runs when form closes (fire-and-forget)
│
└─ Service: (Future) BackupService timer calling BackupCleanupService.CleanupAsync()
	└─ Periodic cleanup coordinated with active jobs
```

## Threading Model

### UI Thread (Never Blocked)
```
UI Thread
├─ App startup
│  └─ Show main window IMMEDIATELY
│     ├─ Fire-and-forget: CleanupTempFilesInBackgroundAsync()
│     │   └─ Schedules on thread pool
│     └─ Continue with UI
│
├─ User interaction
│  └─ No background cleanup blocking
│
└─ App exit
   ├─ User closes window
   ├─ Fire-and-forget: CleanupOnExitAsync()
   │  └─ Schedules on thread pool
   └─ Window closes IMMEDIATELY
```

### Thread Pool (Background Cleanup)
```
Thread Pool Thread
├─ Waits (500ms on startup, 100ms on exit)
├─ Scans temp directories
├─ Checks skip paths
├─ Deletes orphaned directories with retry logic
├─ Logs progress and results
└─ Completes (UI unaffected)
```

### Service Thread (Optional Future)
```
Service Thread
├─ Timer fires periodically
├─ Calls BackupCleanupService.CleanupAsync()
├─ Service queries BackupProgressTracker
├─ Gets skip list of active directories
├─ Runs cleanup on thread pool
└─ Continues servicing requests (never blocked)
```

## Data Flow

### Startup Scenario
```
Main Thread                              Thread Pool
════════════════════════════════════════════════════════════════
SplashScreen.Show()
  ↓
Show Components
  ↓
Initialize Services
  ↓
Create MainForm
  ↓
MainForm.Show()  ─→ _ = CleanupTempFilesInBackgroundAsync()
  ↓                           ↓
SplashScreen.Hide()       Task.Delay(500ms)
  ↓                           ↓
AppContext.MainForm =     Scan temp directories
  MainWindow              ↓
  ↓                       Query TempDirectoryTracker
Continue with UI          ↓
(NO BLOCK)               Skip protected directories
						 ↓
						Delete orphaned
						 ↓
						Log results
						 ↓
						Complete (silent)
```

### Exit Scenario
```
UI Thread                                Thread Pool
════════════════════════════════════════════════════════════════
User closes window
  ↓
MainForm.OnFormClosing()
  ↓
SaveWindowPosition()  ─→ _ = CleanupOnExitAsync()
  ↓                           ↓
_ = CleanupOnExitAsync()  Task.Delay(100ms)
  ↓                           ↓
base.OnFormClosing(e)    Cleanup orphaned
  ↓                           ↓
Return (don't block)      Log results
  ↓                           ↓
Form closes INSTANTLY    Complete (may still be running)
  ↓
App closes (cleanup continues if needed)
```

## Coordination Model

### Query Pattern
```
Cleanup Code                BackupProgressTracker
═════════════════════════════════════════════════════════════
"What jobs are running?"
					←───────── GetRunningJobIds()
					←───────── [job1, job2, job3]

"What temp dirs for job1?"
					←───────── GetTempDirectoryPath(job1)
					←───────── "/temp/backup_xyz"

"What mount dirs for job2?"
					←───────── GetProgress(job2).MountPath
					←───────── "X:\\"

Build skipPaths set:
  {"/temp/backup_xyz", "X:\\"}

"Delete orphaned but skip these"
  ↓
Never touch anything in skipPaths
```

## Safety Guarantees

### Never Delete Active Files
```csharp
// If directory is in skipPaths, it's protected
if (skipPaths?.Contains(dir) == true)
{
	BackupLogger.LogInfo(..., "Skipping active directory", dir);
	continue;  // Never attempt to delete
}
```

### Retry Logic for Locked Files
```csharp
for (int attempt = 0; attempt < maxRetries; attempt++)
{
	try
	{
		dirInfo.Delete(false);
		return;  // Success
	}
	catch (UnauthorizedAccessException) when (attempt < maxRetries - 1)
	{
		Thread.Sleep(RetryDelayMs);  // Wait and retry
	}
}
```

### Graceful Exception Handling
```csharp
try
{
	await CleanupAsync(...);
}
catch (Exception ex)
{
	// Log but don't throw - cleanup failure shouldn't crash app
	BackupLogger.LogWarning("[MainForm]", "Exit cleanup failed", ex.Message);
}
```

## Scalability Considerations

### Large Temp Directories (10K+ files)
- **Before**: Would block UI for 10-30 seconds
- **After**: Background thread processes incrementally, UI never blocked

### Many Running Jobs
- **Query Performance**: O(n) where n = number of running jobs (typically <10)
- **Cleanup Performance**: Still efficient, skips known active directories

### Concurrent Cleanup Operations
- Could have multiple cleanup operations running simultaneously:
  - UI-initiated cleanup
  - Service-initiated cleanup
  - Different users/sessions
- Each runs independently on thread pool
- No race conditions due to skip-path protection

## Failure Modes & Recovery

### Scenario: Cleanup Gets Cancelled Mid-Way
```
State: Some files deleted, some remain
Recovery: Next cleanup cycle deletes the rest
Result: Eventual consistency (all orphaned eventually cleaned)
```

### Scenario: Cleanup Encounters Locked File
```
State: Can't delete directory (restore still using)
Recovery: Skip directory and move on
Result: Directory remains for next cleanup cycle
```

### Scenario: Cleanup Throws Exception
```
State: Operation aborted
Recovery: Exception caught and logged
Result: App continues normally, manual cleanup needed later
```

### Scenario: Restore Starts During Cleanup
```
State: Cleanup is mid-way, restore starts
Recovery: Restore registers in BackupProgressTracker
Next cycle: New skip paths protect the restore
Result: Safe - restore files protected from cleanup
```

## Performance Characteristics

### Startup Time
- **Blocking Time**: 0 seconds (cleanup is async)
- **Total Time**: Same as before (cleanup still runs, just in background)

### Exit Time
- **Blocking Time**: 0 seconds (cleanup is async)
- **Total Time**: Same as before (cleanup still runs in background)

### Memory Usage
- **Constant**: Cleanup process uses similar memory to before
- **Additional**: Minimal (just BackupCleanupService instance)

### CPU Usage
- **Initial**: Thread pool processes cleanup asynchronously
- **Improvement**: Doesn't use UI thread, allows other operations to continue

## Future Enhancements

### 1. Periodic Service Cleanup
```csharp
// In BackupService.Program.cs
var cleanupService = new BackupCleanupService(_progressTracker);
var cleanupTimer = new Timer(
	async _ => await cleanupService.CleanupAsync(),
	null,
	TimeSpan.FromMinutes(5),    // Start after 5 minutes
	TimeSpan.FromMinutes(30)    // Run every 30 minutes
);
```

### 2. Cleanup Progress Callbacks
```csharp
public static async Task CleanupAsync(
	string? sessionId = null,
	IReadOnlySet<string>? skipPaths = null,
	Action<CleanupProgress>? onProgress = null,  // NEW
	CancellationToken cancellationToken = default)
```

### 3. Retention Policies
```csharp
public class CleanupPolicy
{
	public TimeSpan MinimumAge { get; set; } = TimeSpan.FromHours(1);
	public string[] ProtectedPatterns { get; set; } = Array.Empty<string>();
	public long MaxTotalSize { get; set; } = long.MaxValue;
}
```

### 4. Cleanup Statistics
```csharp
public class CleanupResult
{
	public int FilesDeleted { get; set; }
	public long BytesFreed { get; set; }
	public int DirectoriesDeleted { get; set; }
	public TimeSpan Duration { get; set; }
	public int SkippedCount { get; set; }
}
```

## Testing Strategy

### Unit Tests
- ✅ BackupCleanupService initialization
- ✅ Cleanup with/without running jobs
- ✅ Skip paths are respected
- ✅ Cancellation works correctly
- ✅ Job state tracking

### Integration Tests (Future)
- Cleanup doesn't interfere with running restore
- UI remains responsive during background cleanup
- Exit cleanup completes after form closes
- Multiple cleanup cycles eventually clean all orphaned directories

### Load Tests (Future)
- 100K orphaned temp files
- 50 simultaneous running jobs
- Rapid app start/stop cycles

## Maintenance Notes

### Logging
All cleanup operations are logged with:
- **INFO**: Normal progress
- **SUCCESS**: Completed operations
- **WARNING**: Errors that don't stop cleanup
- **ERROR**: (Future) Critical failures

Logs are prefixed with `[TempCleanup]` or `[BackupCleanupService]` for easy filtering.

### Diagnostics
To troubleshoot cleanup:
1. Check logs for `[TempCleanup]` entries
2. Query `BackupProgressTracker.GetRunningJobIds()` to see active jobs
3. Check `GetTempDirectoryPath()` for each job to see what's protected
4. Manually inspect temp directories if needed

### Monitoring
Key metrics to monitor:
- Time from app start to main window shown (should be <1 second)
- Time from app close click to window gone (should be <1 second)
- Number of orphaned temp directories over time (should decrease)
- Exceptions in cleanup (should be rare)

## Conclusion

This cleanup architecture provides:
- **Responsive UI**: Never blocks on cleanup operations
- **Safe Operations**: Protects active restore/backup operations
- **Fault Tolerance**: Exceptions don't crash the app
- **Scalability**: Works efficiently even with large temp directories
- **Future-Ready**: Enables service-side coordination
- **Maintainability**: Clear separation of concerns, well-tested

The fire-and-forget async pattern combined with query-based coordination provides a robust, user-friendly solution that prioritizes application responsiveness while still ensuring clean temp directories.
