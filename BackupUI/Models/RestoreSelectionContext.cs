using System;
using System.Collections.Generic;
using SecureServerBackup.Enums;
using SecureServerBackup.Services;

namespace SecureServerBackup.Models
{
	public sealed class RestoreSelectionContext
	{
		public AvailableBackupInfo Backup { get; init; } = new();

		public RestorePoint RestorePoint { get; init; } = new();

		public bool RequireAlternateDestination { get; init; }

		public RestoreScopeKind ScopeKind { get; init; } = RestoreScopeKind.All;

		public IReadOnlyList<string> SelectedItems { get; init; } = Array.Empty<string>();

		public IReadOnlyList<VolumeInfo> SelectedVolumes { get; init; } = Array.Empty<VolumeInfo>();

		/// <summary>
		/// Pre-computed by MainForm during RestoreSelectionContext creation.
		/// Avoids redundant HyperV detection in RestoreImageSelectionForm.
		/// </summary>
		public bool IsHyperVBackupPoint { get; init; }

		/// <summary>
		/// Pre-computed restore target kind (Disk, Volume, FileOrFolder, etc.).
		/// Set by MainForm to avoid re-scanning backup contents in RestoreImageSelectionForm.
		/// </summary>
		public RestoreTargetKind? PreDeterminedTargetKind { get; init; }

		/// <summary>
		/// Pre-loaded disk restore plan from MainForm.
		/// Avoids rebuilding plan from encrypted backup in RestoreImageSelectionForm.
		/// </summary>
		public NativeBackupMountManager.RestoreDiskPlan? PreLoadedDiskRestorePlan { get; init; }

		/// <summary>
		/// Source volumes from the backup (populated during MainForm scope selection).
		/// Reused to avoid re-scanning backup in RestoreImageSelectionForm.
		/// </summary>
		public IReadOnlyList<VolumeInfo> BackupSourceVolumes { get; init; } = Array.Empty<VolumeInfo>();
	}
}