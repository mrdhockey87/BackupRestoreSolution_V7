using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SecureServerBackupCommon
{
	/// <summary>
	/// Tracks active temporary directories to prevent deletion of in-use directories.
	/// Also scans and identifies orphaned temp directories that need cleanup.
	/// Thread-safe tracking of which temp directories are currently mounted or being processed.
	/// </summary>
	public static class TempDirectoryTracker
	{
		private static readonly ConcurrentDictionary<string, TempDirectoryInfo> ActiveDirectories =
			new(StringComparer.OrdinalIgnoreCase);

		private static readonly object SyncLock = new();

		/// <summary>
		/// Directory patterns we're responsible for cleaning (created by our app).
		/// </summary>
		private static readonly string[] KnownTempDirNames = new[]
		{
			"SecureServerBackupService",
			"SecureServerBackup",
			"BackupRestoreApp",
			"BackupMounts",
		};

		/// <summary>
		/// Information about a tracked temporary directory.
		/// </summary>
		public sealed class TempDirectoryInfo
		{
			public string Path { get; set; } = string.Empty;
			public string SessionId { get; set; } = string.Empty;
			public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
			public string? Description { get; set; }
			public TempDirectoryStatus Status { get; set; } = TempDirectoryStatus.Active;
		}

		/// <summary>
		/// Status of a temporary directory entry.
		/// </summary>
		public enum TempDirectoryStatus
		{
			Active,       // Currently in use by running operation
			Orphaned,     // Not in use, available for cleanup
			Cleaning,     // Currently being cleaned up
			Cleaned       // Successfully cleaned
		}

		/// <summary>
		/// Information about a directory and its contents that need cleanup.
		/// </summary>
		public sealed class CleanupCandidate
		{
			public string FullPath { get; set; } = string.Empty;
			public string RootName { get; set; } = string.Empty;      // e.g., "SecureServerBackup"
			public DateTime LastModified { get; set; }
			public long SizeBytes { get; set; }
			public int FileCount { get; set; }
			public int DirectoryCount { get; set; }
			public TimeSpan Age => DateTime.UtcNow - LastModified;
		}

		/// <summary>
		/// Register an active temporary directory that should not be deleted.
		/// </summary>
		public static void RegisterDirectory(string path, string sessionId, string? description = null)
		{
			if (string.IsNullOrWhiteSpace(path))
				return;

			lock (SyncLock)
			{
				var info = new TempDirectoryInfo
				{
					Path = Path.GetFullPath(path),
					SessionId = sessionId,
					Description = description,
					RegisteredAt = DateTime.UtcNow,
					Status = TempDirectoryStatus.Active
				};

				ActiveDirectories[info.Path] = info;
			}
		}

		/// <summary>
		/// Unregister a temporary directory (it can now be safely deleted).
		/// </summary>
		public static void UnregisterDirectory(string path)
		{
			if (string.IsNullOrWhiteSpace(path))
				return;

			lock (SyncLock)
			{
				string fullPath = Path.GetFullPath(path);
				ActiveDirectories.TryRemove(fullPath, out _);
			}
		}

		/// <summary>
		/// Mark a directory as orphaned (not in use, available for cleanup).
		/// </summary>
		public static void MarkAsOrphaned(string path)
		{
			if (string.IsNullOrWhiteSpace(path))
				return;

			lock (SyncLock)
			{
				string fullPath = Path.GetFullPath(path);
				if (ActiveDirectories.TryGetValue(fullPath, out var info))
				{
					info.Status = TempDirectoryStatus.Orphaned;
				}
			}
		}

		/// <summary>
		/// Check if a directory is currently tracked as active.
		/// </summary>
		public static bool IsDirectoryActive(string path)
		{
			if (string.IsNullOrWhiteSpace(path))
				return false;

			lock (SyncLock)
			{
				string fullPath = Path.GetFullPath(path);
				if (ActiveDirectories.TryGetValue(fullPath, out var info))
				{
					return info.Status == TempDirectoryStatus.Active;
				}
				return false;
			}
		}

		/// <summary>
		/// Get all active directories for a specific session.
		/// </summary>
		public static IReadOnlyList<string> GetActiveDirectoriesForSession(string sessionId)
		{
			lock (SyncLock)
			{
				return [.. ActiveDirectories.Values
					.Where(d => d.SessionId == sessionId && d.Status == TempDirectoryStatus.Active)
					.Select(d => d.Path)];
			}
		}

		/// <summary>
		/// Get all active directories.
		/// </summary>
		public static IReadOnlyList<TempDirectoryInfo> GetAllActiveDirectories()
		{
			lock (SyncLock)
			{
				return [.. ActiveDirectories.Values.Where(d => d.Status == TempDirectoryStatus.Active)];
			}
		}

		/// <summary>
		/// Get all tracked directories (including orphaned and being-cleaned ones).
		/// </summary>
		public static IReadOnlyList<TempDirectoryInfo> GetAllTrackedDirectories()
		{
			lock (SyncLock)
			{
				return [.. ActiveDirectories.Values];
			}
		}

		/// <summary>
		/// Scan known temporary locations and return directories eligible for cleanup.
		/// Returns directories that are not currently in the active list.
		/// </summary>
		public static IReadOnlyList<CleanupCandidate> ScanForCleanupCandidates()
		{
			var candidates = new List<CleanupCandidate>();

			try
			{
				var tempPaths = new[]
				{
					Path.GetTempPath(),
					Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp")
				};

				lock (SyncLock)
				{
					var activePathsLower = new HashSet<string>(
						ActiveDirectories.Keys.Select(p => p.ToLowerInvariant()),
						StringComparer.OrdinalIgnoreCase);

					foreach (var tempRoot in tempPaths)
					{
						if (!Directory.Exists(tempRoot))
							continue;

						foreach (var knownDir in KnownTempDirNames)
						{
							var targetPath = Path.Combine(tempRoot, knownDir);
							if (!Directory.Exists(targetPath))
								continue;

							string targetPathLower = targetPath.ToLowerInvariant();
							string targetPathPrefix = targetPathLower.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
							if (activePathsLower.Any(activePath =>
								activePath.Equals(targetPathLower, StringComparison.OrdinalIgnoreCase) ||
								activePath.StartsWith(targetPathPrefix, StringComparison.OrdinalIgnoreCase)))
								continue;

							try
							{
								var dirInfo = new DirectoryInfo(targetPath);
								var candidate = new CleanupCandidate
								{
									FullPath = targetPath,
									RootName = knownDir,
									LastModified = dirInfo.LastWriteTimeUtc,
									SizeBytes = GetDirectorySize(targetPath, out int fileCount, out int dirCount),
									FileCount = fileCount,
									DirectoryCount = dirCount
								};

								candidates.Add(candidate);
							}
							catch
							{
								// Skip inaccessible directories
								continue;
							}
						}
					}
				}
			}
			catch
			{
				// If scanning fails, return empty list rather than throwing
			}

			return candidates;
		}

		/// <summary>
		/// Get cleanup candidates older than the specified minimum age.
		/// </summary>
		public static IReadOnlyList<CleanupCandidate> GetCleanupCandidatesOlderThan(TimeSpan minimumAge)
		{
			var allCandidates = ScanForCleanupCandidates();
			return [.. allCandidates.Where(c => c.Age >= minimumAge)];
		}

		/// <summary>
		/// Get total disk usage of all orphaned temp directories.
		/// </summary>
		public static long GetOrphanedDirectoriesTotalSize()
		{
			var candidates = ScanForCleanupCandidates();
			return candidates.Sum(c => c.SizeBytes);
		}

		/// <summary>
		/// Get the count of orphaned directories requiring cleanup.
		/// </summary>
		public static int GetOrphanedDirectoryCount()
		{
			return ScanForCleanupCandidates().Count;
		}

		/// <summary>
		/// Clear all tracked directories (typically for testing or on app shutdown).
		/// </summary>
		public static void Clear()
		{
			lock (SyncLock)
			{
				ActiveDirectories.Clear();
			}
		}

		/// <summary>
		/// Get the count of active directories.
		/// </summary>
		public static int GetActiveDirectoryCount()
		{
			lock (SyncLock)
			{
				return ActiveDirectories.Values.Count(d => d.Status == TempDirectoryStatus.Active);
			}
		}

		/// <summary>
		/// Helper: Calculate directory size recursively and count files/directories.
		/// </summary>
		private static long GetDirectorySize(string path, out int fileCount, out int dirCount)
		{
			fileCount = 0;
			dirCount = 0;
			long size = 0;

			try
			{
				var dirInfo = new DirectoryInfo(path);

				// Count and sum files
				foreach (var file in dirInfo.EnumerateFiles("*", SearchOption.AllDirectories))
				{
					try
					{
						size += file.Length;
						fileCount++;
					}
					catch
					{
						// Skip inaccessible files
					}
				}

				// Count directories
				foreach (var dir in dirInfo.EnumerateDirectories("*", SearchOption.AllDirectories))
				{
					dirCount++;
				}
			}
			catch
			{
				// Return partial count on error
			}

			return size;
		}
	}
}
