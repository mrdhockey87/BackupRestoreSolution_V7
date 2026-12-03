# TempCleaner.cpp Design & Integration with TempDirectoryTracker

**Date:** December 3, 2026
**Status:** ✅ DOCUMENTED

## Architecture Overview

The temp cleanup system uses a **two-tier approach**:

### Tier 1: Conservative C++ Engine (TempCleaner.cpp)
- **Role**: Safe, production cleanup
- **Approach**: Hardcoded list of known directories
- **Safety**: Only touches directories it explicitly knows about
- **Execution**: Runs in separate helper process via RunDLL32
- **Timing**: Periodic cleanup via LaunchHelper()

### Tier 2: Intelligent C# Tracking (TempDirectoryTracker.cs)
- **Role**: Discovery and reporting
- **Approach**: Scans filesystem for all app-related directories
- **Capability**: Can identify unknown orphaned directories
- **Execution**: On-demand scanning from main application
- **Coordination**: Protects active directories via registry

## Why This Design?

### Safety First Philosophy
TempCleaner.cpp is intentionally **conservative and limited**:
- Only cleans 4 known directory patterns
- Cannot be "tricked" into cleaning system files
- Requires explicit knowledge of what to delete
- Runs in isolated helper process (defense in depth)

```cpp
// Known directories - completely hardcoded for safety
constexpr const wchar_t* kKnownDirs[] = {
	L"SecureServerBackupService",
	L"SecureServerBackup",
	L"BackupRestoreApp",
	L"BackupMounts",
};
```

### Why Not Dynamic Discovery in C++?
Dynamic directory discovery in C++ could be dangerous:
- Could accidentally delete unrelated directories
- Harder to audit and verify safety
- Risk of regex/pattern matching bugs
- Difficult to coordinate with active operations

### Why Use C# for Discovery?
C# TempDirectoryTracker advantages:
- Easier to maintain and audit
- Full access to .NET framework features
- Can coordinate with BackupProgressTracker
- Runs in managed process with memory protection
- Results can be logged and validated

## Current Implementation

### C++ TempCleaner.cpp - Known Directories Only

```cpp
// CollectKnownDirs: Looks for EXACT names only
void CollectKnownDirs(const fs::path& root, std::vector<fs::path>& out, const fs::file_time_type& cutoff)
{
	for (const wchar_t* name : kKnownDirs) {        // Iterate hardcoded list
		fs::path target = root / name;

		// ... existence checks ...

		if (t > cutoff)                             // Skip if too recent (< 10 min old)
			continue;

		out.push_back(target);                      // Only add if meets all criteria
	}
}

// RunCleanup: Uses multi-threaded parallel deletion
void RunCleanup()
{
	auto cutoff = fs::file_time_type::clock::now() - kMinAge;
	std::vector<fs::path> items;

	for (const auto& root : TempRoots())            // Both Windows\Temp and AppData\Local\Temp
		CollectKnownDirs(root, items, cutoff);     // Only known dirs

	// Multi-threaded deletion (I/O-bound)
	// ...
}
```

### C# TempDirectoryTracker.cs - Full Discovery

```csharp
public static IReadOnlyList<CleanupCandidate> ScanForCleanupCandidates()
{
	var candidates = new List<CleanupCandidate>();

	// Scan both temp locations
	foreach (var tempRoot in [%WINDIR%\Temp, %LOCALAPPDATA%\Temp])
	{
		// For each known pattern
		foreach (var knownDir in KnownTempDirNames)  // Same 4 names
		{
			var targetPath = Path.Combine(tempRoot, knownDir);

			if (!Directory.Exists(targetPath))
				continue;

			if (IsActivelyInUse(targetPath))         // Skip active directories
				continue;

			// Gather detailed information
			var candidate = new CleanupCandidate
			{
				FullPath = targetPath,
				LastModified = dirInfo.LastWriteTimeUtc,
				SizeBytes = GetDirectorySize(targetPath, ...),
				FileCount = fileCount,
				DirectoryCount = dirCount,
				Age = DateTime.UtcNow - LastModified
			};

			candidates.Add(candidate);
		}
	}

	return candidates;
}
```

## Could TempCleaner.cpp Support Unknown Directories?

**Short Answer**: Yes, but it shouldn't.

### Technical Possibility
```cpp
// Hypothetical: Enumerate ALL directories under temp root
std::vector<fs::path> CollectAllDirs(const fs::path& root)
{
	std::vector<fs::path> allDirs;
	for (const auto& entry : fs::directory_iterator(root)) {
		if (fs::is_directory(entry) && !IsReparsePoint(entry.path())) {
			// Could add ALL directories
			allDirs.push_back(entry.path());
		}
	}
	return allDirs;
}
```

### Why This Would Be Bad

1. **Safety Risk**
   - Could delete legitimate application temp directories
   - Could delete temp files from other backup applications
   - Could interfere with Windows system operations

2. **Coordination Problem**
   - Hard to coordinate with running operations
   - Would need more complex exclusion logic
   - Increased risk of race conditions

3. **Maintenance Burden**
   - Harder to audit: "What WILL this delete?"
   - Harder to test: Combinatorial explosion of cases
   - Harder to document: "It deletes directories that match..."

4. **Performance Impact**
   - Enumeration is slower than hardcoded lookups
   - More filesystem access
   - Would need more complex filtering logic

## Recommended Approach: Layered Responsibility

### Layer 1: TempDirectoryTracker.cs (C#) - Discovery & Reporting
```
✓ Scan for all app-related directories (even unknown ones)
✓ Report statistics (count, size, age)
✓ Identify cleanup candidates
✓ Coordinate with BackupProgressTracker
✓ Provide information to UI for user review
```

### Layer 2: BackupCleanupService.cs (C#, Service-side) - Coordination
```
✓ Query TempDirectoryTracker for candidates
✓ Check BackupProgressTracker for active operations
✓ Build exclusion list (skip active directories)
✓ Coordinate cleanup timing
✓ Report results to logging system
```

### Layer 3: TempCleaner.cpp (C++) - Actual Cleanup
```
✓ Delete only known, safe directories
✓ Respect minimum age threshold (10 minutes)
✓ Protect active directories from deletion
✓ Run in isolation (helper process)
✓ Output debug information
```

## Data Flow: Unknown Directory Handling

```
Scenario: App creates directory not in kKnownDirs

1. BACKUP CREATES TEMP DIR
   ├─ Application creates: C:\temp\SecureServerBackup\Job_XYZ
   │  (Matches known pattern)
   │
   ├─ Application creates: C:\temp\BackupMounts_v2
   │  (Does NOT match any known pattern)
   │
   └─ Both registered in TempDirectoryTracker
	  Status: Active

2. BACKUP COMPLETES
   ├─ Dir1 (SecureServerBackup\Job_XYZ) marked Orphaned
   │  - TempCleaner.cpp will find this ✓
   │
   └─ Dir2 (BackupMounts_v2) marked Orphaned
	  - TempCleaner.cpp will NOT find this ✗

3. DISCOVERY & REPORTING
   ├─ TempDirectoryTracker.ScanForCleanupCandidates() finds both
   │  Returns:
   │  • SecureServerBackup\Job_XYZ (will be cleaned by TempCleaner.cpp)
   │  • BackupMounts_v2 (will NOT be cleaned, needs attention)
   │
   └─ Reports statistics to UI:
	  "2 orphaned dirs, 500MB total"
	  "1 matches known patterns (auto-cleanup)"
	  "1 unknown (may require manual cleanup)"

4. UI/LOGGING CAN REPORT
   ├─ To user: "Unknown temp directory found, please investigate"
   ├─ To administrators: Monitor for orphaned unknown patterns
   └─ To developers: "Consider adding to kKnownDirs if safe"

5. FUTURE ENHANCEMENT
   ├─ Pattern could be added to kKnownDirs if validated safe
   ├─ Next run of TempCleaner.cpp will delete it
   └─ Cycle continues
```

## Coordination Pattern: What Gets Protected?

```csharp
// BackupProgressTracker tracks running jobs
var activeJobs = progressTracker.GetRunningJobIds();

foreach (var jobId in activeJobs)
{
	// Get temp directory for this job
	var tempPath = progressTracker.GetTempDirectoryPath(jobId);

	// For restore operations, also get mount path
	var mountPath = progressTracker.GetMountPath(jobId);

	// Both are added to skip list
	skipPaths.Add(tempPath);
	skipPaths.Add(mountPath);
}

// TempFileCleanupManager respects skip list
await TempFileCleanupManager.CleanupAsync(skipPaths: skipPaths);
```

## Migration Path: Extending kKnownDirs

If you need to add new directory patterns:

**Step 1: Add to C++ (TempCleaner.cpp)**
```cpp
constexpr const wchar_t* kKnownDirs[] = {
	L"SecureServerBackupService",
	L"SecureServerBackup",
	L"BackupRestoreApp",
	L"BackupMounts",
	L"MyNewTempPattern",          // Add here
};
```

**Step 2: Add to C# (TempDirectoryTracker.cs)**
```csharp
private static readonly string[] KnownTempDirNames = new[]
{
	"SecureServerBackupService",
	"SecureServerBackup",
	"BackupRestoreApp",
	"BackupMounts",
	"MyNewTempPattern",           // Keep in sync
};
```

**Step 3: Register directories in app**
```csharp
// When creating temp directory
var tempDir = Path.Combine(tempRoot, "MyNewTempPattern", jobId);
Directory.CreateDirectory(tempDir);
TempDirectoryTracker.RegisterDirectory(tempDir, sessionId, $"New pattern job {jobId}");
```

**Step 4: Monitor**
- TempDirectoryTracker will scan for it
- TempCleaner.cpp will clean it on next run
- Both components stay in sync

## Summary

| Aspect | TempCleaner.cpp | TempDirectoryTracker.cs |
|--------|-----------------|------------------------|
| **Role** | Actual cleanup | Discovery & coordination |
| **Scope** | Known dirs only | All app-related dirs |
| **Unknown Dirs** | Ignored | Identified & reported |
| **Safety** | Conservative | Smart filtering |
| **Execution** | C++ (isolated) | C# (managed) |
| **Timing** | Periodic | On-demand |
| **Active Protection** | Via minimum age | Via registry |
| **Extensibility** | Manual list update | Automatic scanning |

The design keeps the C++ engine **focused and safe** while delegating discovery to the more flexible C# layer. This achieves:
- ✅ **Maximum Safety**: C++ only touches what it knows
- ✅ **Full Visibility**: C# can find unknown directories
- ✅ **Easy Coordination**: Both layers aware of active operations
- ✅ **Future-Proof**: Easy to extend without safety risk

---

**Key Takeaway**: The separation of concerns is intentional and beneficial. TempCleaner.cpp is a conservative, auditable cleanup engine. TempDirectoryTracker.cs is an intelligent discovery and coordination layer. Together, they provide robust temp file management with safety as the top priority.
