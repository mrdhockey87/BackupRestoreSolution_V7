using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using SecureServerBackupCommon;

namespace SecureServerBackup.Services
{
	/// <summary>
	/// Manages cleanup of temporary restore and mount directories created during backup/restore operations.
	/// Handles safe deletion of temp files while protecting in-use directories and providing error recovery.
	/// </summary>
	public static class TempFileCleanupManager
	{
		private const string TempCleanupLogName = "[TempCleanup]";
		private const int MaxRetries = 3;
		private const int RetryDelayMs = 500;

		/// <summary>
		/// Directory patterns we're responsible for cleaning (created by our app).
		/// </summary>
		private static readonly string[] KnownTempPatterns = new[]
		{
			"SecureServerBackupService",
			"SecureServerBackup",
			"BackupRestoreApp",
			"BackupMounts"
		};

		/// <summary>
		/// Cleanup temporary directories for a specific session.
		/// Optionally skips specified paths that are in active use (e.g., by running restores).
		/// Runs asynchronously on a background thread to avoid blocking UI.
		/// </summary>
		/// <param name="sessionId">Session ID to cleanup. If null, cleans all orphaned directories.</param>
		/// <param name="skipPaths">Optional set of directory paths to skip during cleanup.</param>
		/// <param name="cancellationToken">Cancellation token for the operation.</param>
		public static async Task CleanupAsync(
			string? sessionId = null,
			IReadOnlySet<string>? skipPaths = null,
			CancellationToken cancellationToken = default)
		{
			await Task.Run(() =>
			{
				try
				{
					if (!string.IsNullOrWhiteSpace(sessionId))
					{
						// Session-specific cleanup
						var activeDirs = SecureServerBackupCommon.TempDirectoryTracker.GetActiveDirectoriesForSession(sessionId);
						BackupLogger.LogInfo(TempCleanupLogName, "Starting session cleanup", $"Session: {sessionId}, Directories: {activeDirs.Count}");

						foreach (var dir in activeDirs)
						{
							if (cancellationToken.IsCancellationRequested)
								break;

							// Skip directories that are actively in use
							if (skipPaths?.Contains(dir) == true)
							{
								BackupLogger.LogInfo(TempCleanupLogName, "Skipping active directory", dir);
								continue;
							}

							try
							{
								if (Directory.Exists(dir))
								{
									Thread.Sleep(100);
									DeleteDirectoryTree(dir);
									BackupLogger.LogSuccess(TempCleanupLogName, "Deleted temp directory", dir);
								}

								SecureServerBackupCommon.TempDirectoryTracker.UnregisterDirectory(dir);
							}
							catch (Exception ex)
							{
								BackupLogger.LogWarning(TempCleanupLogName, "Failed to delete directory", $"{dir}: {ex.Message}");
							}
						}
					}
					else
					{
						// Cleanup all orphaned directories (skipping specified paths)
						CleanupOrphanedDirectoriesInternal(skipPaths, cancellationToken);
					}
				}
				catch (Exception ex)
				{
					BackupLogger.LogWarning(TempCleanupLogName, "Cleanup failed", ex.Message);
				}
			}, cancellationToken);
		}

		/// <summary>
		/// Cleanup orphaned temporary directories from previous crashed sessions.
		/// Only deletes directories that:
		/// 1. Match our known patterns
		/// 2. Are not currently active (not in TempDirectoryTracker)
		/// 3. Are not in the skipPaths set
		/// 4. Are old enough to be considered orphaned (>1 hour)
		/// </summary>
		public static async Task CleanupOrphanedDirectoriesAsync(
			IReadOnlySet<string>? skipPaths = null,
			CancellationToken cancellationToken = default)
		{
			await Task.Run(() =>
			{
				CleanupOrphanedDirectoriesInternal(skipPaths, cancellationToken);
			}, cancellationToken);
		}

		/// <summary>
		/// Internal implementation of orphaned directory cleanup.
		/// </summary>
		private static void CleanupOrphanedDirectoriesInternal(
			IReadOnlySet<string>? skipPaths,
			CancellationToken cancellationToken)
		{
			try
			{
				BackupLogger.LogInfo(TempCleanupLogName, "Starting orphaned directory cleanup", "Scanning for abandoned temp directories");

				var tempPaths = new[]
				{
					Path.GetTempPath(),
					Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp")
				};

				foreach (var tempPath in tempPaths)
				{
					if (cancellationToken.IsCancellationRequested)
						break;

					if (!Directory.Exists(tempPath))
						continue;

					try
					{
						CleanupOrphanedInDirectory(tempPath, skipPaths, cancellationToken);
					}
					catch (Exception ex)
					{
						BackupLogger.LogWarning(TempCleanupLogName, "Failed to scan directory", $"{tempPath}: {ex.Message}");
					}
				}

				BackupLogger.LogSuccess(TempCleanupLogName, "Orphaned directory cleanup completed", string.Empty);
			}
			catch (Exception ex)
			{
				BackupLogger.LogWarning(TempCleanupLogName, "Orphaned cleanup failed", ex.Message);
			}
		}

		/// <summary>
		/// Scan a directory for orphaned temp subdirectories and attempt to clean them.
		/// Skips any directories in the skipPaths set.
		/// </summary>
		private static void CleanupOrphanedInDirectory(
			string basePath,
			IReadOnlySet<string>? skipPaths,
			CancellationToken cancellationToken)
		{
			try
			{
				var dirInfo = new DirectoryInfo(basePath);
				foreach (var subDir in dirInfo.EnumerateDirectories())
				{
					if (cancellationToken.IsCancellationRequested)
						break;

					// Skip if explicitly marked as in-use
					if (skipPaths?.Contains(subDir.FullName) == true)
					{
						BackupLogger.LogInfo(TempCleanupLogName, "Skipping active directory", subDir.FullName);
						continue;
					}

					// Check if this directory matches our patterns
					bool isOurPattern = KnownTempPatterns.Any(pattern =>
						subDir.Name.Contains(pattern, StringComparison.OrdinalIgnoreCase));

					if (!isOurPattern)
						continue;

					// Check if it's currently active
					if (SecureServerBackupCommon.TempDirectoryTracker.IsDirectoryActive(subDir.FullName))
						continue;

					// Check if it's old enough to be considered orphaned (>1 hour)
					var age = DateTime.UtcNow - subDir.LastWriteTimeUtc;
					if (age.TotalMinutes < 60)
						continue;

					// Try to delete it
					try
					{
						DeleteDirectoryTree(subDir.FullName, maxRetries: 2);
						BackupLogger.LogSuccess(TempCleanupLogName, "Deleted orphaned directory", subDir.FullName);
					}
					catch (Exception ex)
					{
						BackupLogger.LogWarning(TempCleanupLogName, "Failed to delete orphaned directory", $"{subDir.FullName}: {ex.Message}");
					}
				}
			}
			catch (UnauthorizedAccessException)
			{
				// Expected if we don't have permissions to some system temp dirs
			}
		}

		/// <summary>
		/// Delete a directory and all its contents, with retry logic for file locks.
		/// </summary>
		private static void DeleteDirectoryTree(string path, int maxRetries = MaxRetries)
		{
			if (!Directory.Exists(path))
				return;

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
							// Log but continue with other files
							Debug.WriteLine(TempCleanupLogName + $" Failed to delete file {file.FullName}: {ex.Message}");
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
							// Log but continue with other directories
							Debug.WriteLine(TempCleanupLogName + $" Failed to delete directory {dir.FullName}: {ex.Message}");
						}
					}

					// Delete the root directory
					dirInfo.Delete(false);
					return; // Success
				}
				catch (UnauthorizedAccessException) when (attempt < maxRetries - 1)
				{
					// File may be locked, wait and retry
					Thread.Sleep(RetryDelayMs);
				}
				catch (Exception ex) when (!(ex is OutOfMemoryException))
				{
					if (attempt == maxRetries - 1)
						throw;
					Thread.Sleep(RetryDelayMs);
				}
			}
		}

		/// <summary>
		/// Check if a directory is currently mounted or in use.
		/// </summary>
		public static bool IsDirectoryInUse(string path)
		{
			if (!Directory.Exists(path))
				return false;

			return SecureServerBackupCommon.TempDirectoryTracker.IsDirectoryActive(path);
		}

		/// <summary>
		/// Get current active temp directories being tracked.
		/// </summary>
		public static IReadOnlyList<SecureServerBackupCommon.TempDirectoryTracker.TempDirectoryInfo> GetActiveDirectories()
		{
			return SecureServerBackupCommon.TempDirectoryTracker.GetAllActiveDirectories();
		}

		/// <summary>
		/// Get total count of tracked active directories.
		/// </summary>
		public static int GetActiveDirectoryCount()
		{
			return SecureServerBackupCommon.TempDirectoryTracker.GetActiveDirectoryCount();
		}
	}
}
