using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

using SecureServerBackupCommon;

namespace SecureServerBackupService
{
	/// <summary>
	/// Service for coordinating cleanup of temporary backup/restore files.
	/// Tracks active temp directories via TempDirectoryTracker (source of truth).
	/// Scans filesystem for orphaned directories and coordinates with TempCleaner.cpp.
	/// </summary>
	public class BackupCleanupService
	{
		private readonly BackupProgressTracker _progressTracker;

		// P/Invoke to call TempCleaner.cpp API for cleanup
		[DllImport("BackupEngine.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
		private static extern void TC_CleanupDirectoriesList(
			[In] string[] paths,
			UIntPtr pathCount,
			int minAgeMinutes);

		public BackupCleanupService(BackupProgressTracker progressTracker)
		{
			_progressTracker = progressTracker ?? throw new ArgumentNullException(nameof(progressTracker));
		}

		/// <summary>
		/// Perform cleanup of temporary directories while respecting active restore operations.
		/// Scans for orphaned directories and calls TempCleaner.cpp to clean them.
		/// </summary>
		/// <param name="cancellationToken">Cancellation token for the operation.</param>
		public async Task CleanupAsync(CancellationToken cancellationToken = default)
		{
			try
			{
				// Step 1: Identify all active temp directories from running jobs
				var activeTempDirs = GetActiveTempDirectoriesFromProgressTracker();

				// Register them with TempDirectoryTracker (service-side tracking)
				foreach (var dir in activeTempDirs)
				{
					TempDirectoryTracker.RegisterDirectory(dir, "service-active-job", "Active backup/restore operation");
				}

				BackupLogger.LogInfo("[BackupCleanupService]", "Cleanup starting", $"Tracking {activeTempDirs.Count} active directories");

				// Step 2: Scan for orphaned directories (not in active registry)
				var orphanedCandidates = TempDirectoryTracker.ScanForCleanupCandidates();

				// Step 3: Filter to only directories old enough (10+ minutes)
				var minAge = TimeSpan.FromMinutes(10);
				var readyForCleanup = TempDirectoryTracker.GetCleanupCandidatesOlderThan(minAge).ToList();

				BackupLogger.LogInfo("[BackupCleanupService]", "Cleanup scan complete",
					$"Found {orphanedCandidates.Count} orphaned, {readyForCleanup.Count} ready for cleanup");

				// Step 4: If we have candidates, call TempCleaner.cpp to clean them
				if (readyForCleanup.Count > 0)
				{
					await PerformCleanupViaEngineCppAsync(readyForCleanup, cancellationToken);
				}

				// Step 5: Unregister active directories now that we're done
				foreach (var dir in activeTempDirs)
				{
					TempDirectoryTracker.UnregisterDirectory(dir);
				}
			}
			catch (Exception ex)
			{
				BackupLogger.LogWarning("[BackupCleanupService]", "Cleanup failed", ex.Message);
			}
		}

		/// <summary>
		/// Get all temporary directories currently in active use by running jobs.
		/// These are marked as Active in TempDirectoryTracker (not Orphaned).
		/// </summary>
		private IReadOnlySet<string> GetActiveTempDirectoriesFromProgressTracker()
		{
			var tempDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			// Get list of running jobs
			var runningJobIds = _progressTracker.GetRunningJobIds();

			foreach (var jobId in runningJobIds)
			{
				// Get temp path for this job
				var tempPath = _progressTracker.GetTempDirectoryPath(jobId);
				if (!string.IsNullOrEmpty(tempPath) && Directory.Exists(tempPath))
				{
					tempDirs.Add(tempPath);
					BackupLogger.LogInfo("[BackupCleanupService]", "Found active temp directory", $"Job {jobId}: {tempPath}");
				}

				// Also get progress info to check for mount paths (restore operations)
				var progress = _progressTracker.GetProgress(jobId);
				if (progress?.MountPath != null && Directory.Exists(progress.MountPath))
				{
					tempDirs.Add(progress.MountPath);
					BackupLogger.LogInfo("[BackupCleanupService]", "Found active mount directory", $"Job {jobId}: {progress.MountPath}");
				}
			}

			return tempDirs;
		}

		/// <summary>
		/// Call TempCleaner.cpp to perform cleanup via native code.
		/// This handles subdirectory cleanup better and runs in isolation.
		/// </summary>
		private async Task PerformCleanupViaEngineCppAsync(
			IReadOnlyList<TempDirectoryTracker.CleanupCandidate> candidates,
			CancellationToken cancellationToken)
		{
			await Task.Run(async () =>
			{
				try
				{
					if (candidates.Count == 0)
						return;

					// Convert candidates to paths array
					var paths = candidates.Select(c => c.FullPath).ToArray();
					const int minAgeMinutes = 10;

					BackupLogger.LogInfo("[BackupCleanupService]", "Invoking TempCleaner.cpp",
						$"Cleaning {paths.Length} orphaned directories");

					// Call native cleanup function
					TC_CleanupDirectoriesList(paths, (UIntPtr)paths.Length, minAgeMinutes);

					// Mark candidates as cleaned in tracker
					foreach (var candidate in candidates)
					{
						TempDirectoryTracker.MarkAsOrphaned(candidate.FullPath);
						BackupLogger.LogSuccess("[BackupCleanupService]", "Marked for cleanup", candidate.FullPath);
					}
				}
				catch (DllNotFoundException ex)
				{
					BackupLogger.LogWarning("[BackupCleanupService]", "TempCleaner.cpp not found", ex.Message);
					// Fall back to managed cleanup if native engine unavailable
					await PerformManagedCleanupAsync(candidates, cancellationToken);
				}
				catch (EntryPointNotFoundException ex)
				{
					BackupLogger.LogWarning("[BackupCleanupService]", "TC_CleanupDirectoriesList not found", ex.Message);
					// Fall back to managed cleanup if native API unavailable
					PerformManagedCleanup(candidates);
				}
				catch (Exception ex)
				{
					BackupLogger.LogWarning("[BackupCleanupService]", "Native cleanup failed", $"{ex.GetType().Name}: {ex.Message}");
					// Fall back to managed cleanup
					PerformManagedCleanup(candidates);
				}
			}, cancellationToken);
		}

		/// <summary>
		/// Fallback: Perform cleanup using managed C# code if native engine unavailable.
		/// </summary>
		private async Task PerformManagedCleanupAsync(
			IReadOnlyList<TempDirectoryTracker.CleanupCandidate> candidates,
			CancellationToken cancellationToken)
		{
			await Task.Run(() => PerformManagedCleanup(candidates), cancellationToken);
		}

		private void PerformManagedCleanup(IReadOnlyList<TempDirectoryTracker.CleanupCandidate> candidates)
		{
			foreach (var candidate in candidates)
			{
				try
				{
					DeleteDirectoryTree(candidate.FullPath);
					BackupLogger.LogSuccess("[BackupCleanupService]", "Deleted orphaned directory", candidate.FullPath);
				}
				catch (Exception ex)
				{
					BackupLogger.LogWarning("[BackupCleanupService]", "Failed to delete directory",
						$"{candidate.FullPath}: {ex.Message}");
				}
			}
		}

		/// <summary>
		/// Delete a directory and all its contents, with retry logic for file locks.
		/// </summary>
		private static void DeleteDirectoryTree(string path, int maxRetries = 3)
		{
			if (!Directory.Exists(path))
				return;

			const int retryDelayMs = 500;

			for (int attempt = 0; attempt < maxRetries; attempt++)
			{
				try
				{
					var dirInfo = new DirectoryInfo(path);

					// Delete all files first
					foreach (var file in dirInfo.EnumerateFiles("*", SearchOption.AllDirectories))
					{
						try
						{
							file.Delete();
						}
						catch (Exception ex) when (!(ex is OutOfMemoryException))
						{
							// Log but continue
						}
					}

					// Delete directories bottom-up
					foreach (var dir in dirInfo.EnumerateDirectories("*", SearchOption.AllDirectories).Reverse())
					{
						try
						{
							dir.Delete(false);
						}
						catch (Exception ex) when (!(ex is OutOfMemoryException))
						{
							// Log but continue
						}
					}

					// Delete the root directory
					dirInfo.Delete(false);
					return;
				}
				catch (UnauthorizedAccessException) when (attempt < maxRetries - 1)
				{
					Thread.Sleep(retryDelayMs);
				}
				catch (Exception ex) when (!(ex is OutOfMemoryException))
				{
					if (attempt == maxRetries - 1)
						throw;
					Thread.Sleep(retryDelayMs);
				}
			}
		}
	}
}
