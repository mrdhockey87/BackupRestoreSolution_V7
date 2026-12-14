using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SecureServerBackupCommon
{
	public partial class BackupJob : ObservableObject
	{
		public Guid Id { get; set; }
		public string Name { get; set; } = string.Empty;
		public BackupType Type { get; set; }
		public BackupTarget Target { get; set; }
		public List<string> SourcePaths { get; set; } = new();
		public List<string> SelectedFilesSourceRoots { get; set; } = new();
		public string DestinationPath { get; set; } = string.Empty;
		public bool IncludeSystemState { get; set; }
		public bool CompressData { get; set; } = true;
		public bool VerifyAfterBackup { get; set; }
		[ObservableProperty]
		public DateTime? _lastRunTime;
		[ObservableProperty]
		[NotifyPropertyChangedFor(nameof(ScheduleSummary))]
		[NotifyPropertyChangedFor(nameof(NextRunSummary))]
		public BackupSchedule? _schedule;
		public bool IsHyperVBackup { get; set; }
		public List<string> HyperVMachines { get; set; } = new();
		
		// Retention settings
		public int RetainFullBackupCount { get; set; } = 1; // Default: keep only 1 full backup
		public int SelectedFilesRetentionCount { get; set; } = 7; // Keep this many of the most recent Selected Files history points
		public int CloneRetentionCount { get; set; } = 7; // Keep this many of the most recent clone/export outputs (CloneToVirtualDisk, CloneHyperVSystem, ExportHyperVSystem)

		// Retry tracking
		public int ConsecutiveFailures { get; set; } = 0; // Track consecutive backup failures for retry limit

		// Scheduling and execution tracking
		[ObservableProperty]
		[NotifyPropertyChangedFor(nameof(NextRunSummary))]
		public DateTime? _nextScheduledRun; // When this job should next execute (replaces Schedule.NextRunTime)
		[ObservableProperty]
		public bool _isCurrentlyRunning = false; // True if backup is currently executing (prevents concurrent runs)

		// Auto-recovery: Force full backup on next run if incremental/differential verification fails
		public bool ForceFullBackupOnNextRun { get; set; } = false;

		// Import support
		public bool IsImported { get; set; } = false; // True if imported from external backup
		public bool UseCompression { get; set; } = true; // True to create .brs (compressed), false for .wim

		// User-defined exclusions (editable by user)
		public List<string> UserExclusions { get; set; } = new(); // Files, folders, or patterns (*.tmp) to exclude from backup

		// Optional AES-128 backup encryption settings
		public bool EncryptBackup { get; set; } = false;
		public string ProtectedEncryptionPassword { get; set; } = string.Empty;

		// Optional Clone Hyper-V System rename settings
		public bool RenameHyperVSystem { get; set; } = false;
		public string RenameHyperVSystemName { get; set; } = string.Empty;

		public string SourceSummary => GetSourceSummary(this);
		public string ScheduleSummary => GetScheduleSummary(this);
		public string NextRunSummary => GetNextRunSummary(this);
		public string BackupTypeDisplay => GetBackupTypeDisplay(this);

		public string GetVirtualDiskClonePath()
		{
			string fileName = string.IsNullOrWhiteSpace(Name)
				? "Clone.vhdx"
				: $"{SanitizeFileName(Name)}.vhdx";

			return Path.Combine(DestinationPath, fileName);
		}

		public bool ShouldCloneToVirtualDiskAsDisk()
		{
			if (Target == BackupTarget.Disk)
			{
				return true;
			}

			if (Target != BackupTarget.Volume)
			{
				return false;
			}

			return SourcePaths
				.Where(path => !string.IsNullOrWhiteSpace(path))
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.Count() > 1;
		}

		private static string SanitizeFileName(string value)
		{
			if (string.IsNullOrWhiteSpace(value))
			{
				return "Clone";
			}

			char[] invalidCharacters = Path.GetInvalidFileNameChars();
			return new string(value.Select(ch => invalidCharacters.Contains(ch) ? '_' : ch).ToArray());
		}

		public static string GetBackupTypeDisplay(BackupJob job)
		{
			return job.Type switch
			{
				BackupType.Full => "Full Backup",
				BackupType.Incremental => "Full then Incremental",
				BackupType.Differential => "Full then Differential",
				BackupType.SelectedFilesAndFolders => "Selected Files & Folder",
				BackupType.CloneToDisk => "Clone to Disk",
				BackupType.CloneToVirtualDisk => "Clone to Virtual Disk (Hyper-V)",
				BackupType.CloneHyperVSystem => "Clone Hyper-V System",
				BackupType.ExportHyperVSystem => "Export Hyper-V System",
				_ => job.Type.ToString()
			};
		}
		public static string GetSourceSummary(BackupJob job)
		{
			string SourceDescription;
			// Source description - CHECK DISK/VOLUME FIRST before FilesAndFolders
			// This prevents disk paths from being misidentified as file paths
			if (job.IsHyperVBackup && job.HyperVMachines.Count > 0)
			{
				SourceDescription = $"Hyper-V: {string.Join(", ", job.HyperVMachines)}";
			}
			else if (job.Target == BackupTarget.Disk)
			{
				// Disk backup - show device paths
				SourceDescription = $"Disk: {string.Join(", ", job.SourcePaths)}";
			}
			else if (job.Target == BackupTarget.Volume)
			{
				// Volume backup - show volume paths
				SourceDescription = $"Volume: {string.Join(", ", job.SourcePaths)}";
			}
			else if (job.Target == BackupTarget.FilesAndFolders)
			{
				// Files & Folders backup - extract drive letters and add suffix
				var volumeLetters = job.SourcePaths
					.Select(p => System.IO.Path.GetPathRoot(p)?.TrimEnd('\\'))
					.Distinct()
					.Where(v => !string.IsNullOrEmpty(v));

				SourceDescription = $"{string.Join(", ", volumeLetters)} - Files & Folders";
			}
			else
			{
				// Unknown/fallback - just show paths
				SourceDescription = string.Join(", ", job.SourcePaths);
			}
			return string.IsNullOrWhiteSpace(SourceDescription) ? "No Source Found!" : SourceDescription;
		}
		public static string GetScheduleSummary(BackupJob job)
		{
			if (job.Schedule == null || !job.Schedule.Enabled)
			{
				return "No schedule (manual only)";
			}

			string timeText = DateTime.Today.Add(job.Schedule.Time).ToString("h:mm tt");

			return job.Schedule.Frequency switch
			{
				ScheduleFrequency.Daily => $"Daily at {timeText}",
				ScheduleFrequency.Weekly => job.Schedule.DaysOfWeek == null || job.Schedule.DaysOfWeek.Count == 0
					? $"Weekly at {timeText}"
					: $"Weekly on {string.Join(", ", job.Schedule.DaysOfWeek)} at {timeText}",
				ScheduleFrequency.Monthly => $"Monthly on day {job.Schedule.DayOfMonth} at {timeText}",
				ScheduleFrequency.Once => $"Once at {timeText}",
				_ => "Scheduled"
			};
		}

		public static string GetNextRunSummary(BackupJob job)
		{
			DateTime? nextRun = job.NextScheduledRun ?? job.Schedule?.NextRunTime;
			return nextRun.HasValue ? nextRun.Value.ToString("g") : "Not scheduled";
		}
	}
}
