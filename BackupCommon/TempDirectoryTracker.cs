using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SecureServerBackupCommon
{
	/// <summary>
	/// Tracks active temporary directories to prevent deletion of in-use directories.
	/// Thread-safe tracking of which temp directories are currently mounted or being processed.
	/// </summary>
	public static class TempDirectoryTracker
	{
		private static readonly ConcurrentDictionary<string, TempDirectoryInfo> ActiveDirectories =
			new(StringComparer.OrdinalIgnoreCase);

		private static readonly object SyncLock = new();

		/// <summary>
		/// Information about a tracked temporary directory.
		/// </summary>
		public sealed class TempDirectoryInfo
		{
			public string Path { get; set; } = string.Empty;
			public string SessionId { get; set; } = string.Empty;
			public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
			public string? Description { get; set; }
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
					RegisteredAt = DateTime.UtcNow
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
		/// Check if a directory is currently tracked as active.
		/// </summary>
		public static bool IsDirectoryActive(string path)
		{
			if (string.IsNullOrWhiteSpace(path))
				return false;

			lock (SyncLock)
			{
				string fullPath = Path.GetFullPath(path);
				return ActiveDirectories.ContainsKey(fullPath);
			}
		}

		/// <summary>
		/// Get all active directories for a specific session.
		/// </summary>
		public static IReadOnlyList<string> GetActiveDirectoriesForSession(string sessionId)
		{
			lock (SyncLock)
			{
				return ActiveDirectories.Values
					.Where(d => d.SessionId == sessionId)
					.Select(d => d.Path)
					.ToList();
			}
		}

		/// <summary>
		/// Get all active directories.
		/// </summary>
		public static IReadOnlyList<TempDirectoryInfo> GetAllActiveDirectories()
		{
			lock (SyncLock)
			{
				return ActiveDirectories.Values.ToList();
			}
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
				return ActiveDirectories.Count;
			}
		}
	}
}
