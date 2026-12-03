using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using SecureServerBackupCommon;

namespace SecureServerBackupService
{
	/// <summary>
	/// Service for coordinating cleanup of temporary backup/restore files.
	/// Queries BackupProgressTracker to avoid deleting files in active use by running restores.
	/// </summary>
	public class BackupCleanupService
	{
		private readonly BackupProgressTracker _progressTracker;

		public BackupCleanupService(BackupProgressTracker progressTracker)
		{
			_progressTracker = progressTracker ?? throw new ArgumentNullException(nameof(progressTracker));
		}

		/// <summary>
		/// Perform cleanup of temporary directories while respecting active restore operations.
		/// Gets list of active restore jobs and skips their temp directories.
		/// </summary>
		/// <param name="cancellationToken">Cancellation token for the operation.</param>
		public async Task CleanupAsync(CancellationToken cancellationToken = default)
		{
			try
			{
				// Get list of temp directories in active use by running jobs
				var tempDirsInUse = GetActiveTempDirectories();

				BackupLogger.LogInfo("[BackupCleanupService]", "Starting service cleanup", $"Protecting {tempDirsInUse.Count} active directories");

				// This would ideally use a TempFileCleanupManager from the service
				// For now, we log what would be protected and queue cleanup
				// The actual cleanup would run on the UI side via RPC call

				await PerformCleanupAsync(tempDirsInUse, cancellationToken);
			}
			catch (Exception ex)
			{
				BackupLogger.LogWarning("[BackupCleanupService]", "Cleanup failed", ex.Message);
			}
		}

		/// <summary>
		/// Get all temporary directories currently in active use by running jobs.
		/// </summary>
		private IReadOnlySet<string> GetActiveTempDirectories()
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
					BackupLogger.LogInfo("[BackupCleanupService]", "Protecting temp directory", $"Job {jobId}: {tempPath}");
				}

				// Also get progress info to check for mount paths (restore operations)
				var progress = _progressTracker.GetProgress(jobId);
				if (progress?.MountPath != null && Directory.Exists(progress.MountPath))
				{
					tempDirs.Add(progress.MountPath);
					BackupLogger.LogInfo("[BackupCleanupService]", "Protecting mount directory", $"Job {jobId}: {progress.MountPath}");
				}
			}

			return tempDirs;
		}

		/// <summary>
		/// Internal implementation of cleanup that respects active directories.
		/// </summary>
		private async Task PerformCleanupAsync(
			IReadOnlySet<string> skipPaths,
			CancellationToken cancellationToken)
		{
			await Task.Run(() =>
			{
				try
				{
					var tempPaths = new[]
					{
						Path.GetTempPath(),
						Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp")
					};

					int cleaned = 0;
					int skipped = 0;

					foreach (var tempPath in tempPaths)
					{
						if (cancellationToken.IsCancellationRequested)
							break;

						if (!Directory.Exists(tempPath))
							continue;

						try
						{
							var dirInfo = new DirectoryInfo(tempPath);
							foreach (var subDir in dirInfo.EnumerateDirectories())
							{
								if (cancellationToken.IsCancellationRequested)
									break;

								// Skip protected directories
								if (skipPaths.Contains(subDir.FullName))
								{
									skipped++;
									continue;
								}

								// Check if this matches our patterns
								var knownPatterns = new[] { "SecureServerBackupService", "SecureServerBackup", "BackupRestoreApp", "BackupMounts" };
								bool isOurPattern = knownPatterns.Any(pattern =>
									subDir.Name.Contains(pattern, StringComparison.OrdinalIgnoreCase));

								if (!isOurPattern)
									continue;

								// Check if it's currently active
								if (TempDirectoryTracker.IsDirectoryActive(subDir.FullName))
									continue;

								// Check if it's old enough (>1 hour)
								var age = DateTime.UtcNow - subDir.LastWriteTimeUtc;
								if (age.TotalMinutes < 60)
									continue;

								// Try to delete
								try
								{
									DeleteDirectoryTree(subDir.FullName);
									cleaned++;
									BackupLogger.LogSuccess("[BackupCleanupService]", "Deleted orphaned directory", subDir.FullName);
								}
								catch (Exception ex)
								{
									BackupLogger.LogWarning("[BackupCleanupService]", "Failed to delete directory", $"{subDir.FullName}: {ex.Message}");
								}
							}
						}
						catch (UnauthorizedAccessException)
						{
							// Expected for system temp dirs
						}
					}

					BackupLogger.LogSuccess("[BackupCleanupService]", "Cleanup completed", $"Cleaned: {cleaned}, Skipped: {skipped}");
				}
				catch (Exception ex)
				{
					BackupLogger.LogWarning("[BackupCleanupService]", "Cleanup operation failed", ex.Message);
				}
			}, cancellationToken);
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
