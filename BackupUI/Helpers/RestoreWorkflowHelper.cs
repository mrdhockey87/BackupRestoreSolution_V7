using SecureServerBackup.Enums;
using SecureServerBackup.Models;
using SecureServerBackup.Services;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Shapes;

using static SecureServerBackup.Services.NativeBackupMountManager;

namespace SecureServerBackup.Helpers
{
	internal static class RestoreWorkflowHelper
	{
		private static readonly ConcurrentDictionary<string, IReadOnlyList<string>> BackupItemCache =
			new(StringComparer.OrdinalIgnoreCase);
		private static readonly ConcurrentDictionary<string, IReadOnlyList<RestorePointArchiveImage>> ArchiveImageCache =
			new(StringComparer.OrdinalIgnoreCase);
		internal static readonly string[] list = ["(Complete - max buffer attempts reached)"];
		internal static readonly string[] list0 = ["(Complete - error retrieving remaining items)"];

		internal static IReadOnlyList<RestorePoint> GetRestorePointsForBackup(string backupPath)
		{
			return GetRestorePointsForBackup(backupPath, backupJobName: null);
		}

		internal static IReadOnlyList<RestorePoint> GetRestorePointsForBackup(string backupPath, string? backupJobName)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(backupPath);

			// Get archive images - required for all restore points (calls GetImageInfoWithRestoreMetadata)
			IReadOnlyList<RestorePointArchiveImage> archiveImages = GetRestorePointArchiveImages(backupPath);
			DateTime timestamp = GetRestorePointTimestamp(backupPath, archiveImages);

			// Detect selected-files backups by filename marker or lightweight image metadata.
			bool isSelectedFilesBackup = IsSelectedFilesBackupArchive(backupPath, archiveImages);
			if (isSelectedFilesBackup)
			{
				return CreateRestorePointsForBackupFile(
					backupPath,
					"Selected Files",
					timestamp,
					startingPointNumber: 1,
					archiveImages,
					forceSingleRestorePoint: false,
					backupJobName: backupJobName);
			}

			// For non-selected-files backups, determine type from filename pattern.
			string backupType = DetermineBackupTypeForPath(backupPath);

			return CreateRestorePointsForBackupFile(backupPath, backupType, timestamp, startingPointNumber: 1, archiveImages, forceSingleRestorePoint: false, backupJobName: backupJobName);
		}

		internal static string DetermineBackupTypeForArchive(string backupPath, IReadOnlyList<string> backupItems)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(backupPath);
			ArgumentNullException.ThrowIfNull(backupItems);

			return ShouldTreatBackupAsSingleFileRestorePoint(backupPath, backupItems)
				? "Selected Files" : DetermineBackupTypeForPath(backupPath);
		}

		public static IReadOnlyList<string> GetBackupItemsForRestorePoint(RestorePoint restorePoint)
		{
			ArgumentNullException.ThrowIfNull(restorePoint);

			string cacheKey = $"{restorePoint.FilePath}|{Math.Max(restorePoint.ImageIndex, 1)}";
			return BackupItemCache.GetOrAdd(cacheKey, _ => LoadBackupItems(restorePoint.FilePath, Math.Max(restorePoint.ImageIndex, 1), onBatchLoaded: null));
		}

		public static async Task<IReadOnlyList<string>> GetBackupItemsForRestorePointWithProgress(
			RestorePoint restorePoint, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(restorePoint);

			// Load with progress callback - reports items after each buffer parse
			List<BackupFileEntry> items = await ListArchiveContentsAsync(restorePoint.FilePath, Math.Max(restorePoint.ImageIndex, 1), cancellationToken);
			List<string> itemPaths = [.. items.Select(entry => entry.RelativePath ?? string.Empty)];

			return itemPaths;
		}
		public static async Task<List<BackupFileEntry>> ListArchiveContentsAsync(string archivePath, int snapshotIndex = 1, CancellationToken cancellationToken = default)
		{
			List<BackupFileEntry> entries = [];

			BackupEngineInterop.FileEntryCallback callback = (path, size, attrs, isDir) =>
			{
				// Check for cancellation
				if (cancellationToken.IsCancellationRequested)
				{
					return 0; // Return 0 to abort enumeration
				}

				entries.Add(new BackupFileEntry(path, size, attrs, isDir));
				return 1;
			};

			int result = BackupEngineInterop.EnumerateBackupFiles(archivePath, snapshotIndex, callback, null);
			GC.KeepAlive(callback);

			// 1235 = ERROR_REQUEST_ABORTED (returned when callback returns 0)
			if (result != 0 && result != 1235)
			{
				throw new Win32Exception(result);
			}

			cancellationToken.ThrowIfCancellationRequested();
			return entries;
		}

		private static System.Collections.ObjectModel.ReadOnlyCollection<string> LoadBackupItems(string backupPath, int imageIndex, Action<IReadOnlyList<string>>? onBatchLoaded = null)
		{
			try
			{
				System.Diagnostics.Debug.WriteLine($"LoadBackupItems: Starting for {backupPath}, imageIndex={imageIndex}");
				using PreparedBackupFile preparedBackup = EncryptedBackupFileService.PrepareForRead(null, backupPath, System.IO.Path.GetFileNameWithoutExtension(backupPath));
				int bufferSize = 32768;
				List<string> allItems = [];

				for (int attempt = 0; attempt < 8; attempt++)
				{
					System.Diagnostics.Debug.WriteLine($"LoadBackupItems: Attempt {attempt} with bufferSize={bufferSize}");
					StringBuilder buffer = new(bufferSize);
					int result = BackupEngineInterop.ListBackupContents(preparedBackup.WorkingPath, imageIndex, buffer, buffer.Capacity);

					if (result == 0)
					{
						// Successfully read all items in this buffer - parse and report them
						IReadOnlyList<string> batchItems = ParseListedBackupItems(buffer.ToString());
						System.Diagnostics.Debug.WriteLine($"LoadBackupItems: Attempt {attempt} succeeded, parsed {batchItems.Count} items from buffer");
						allItems.AddRange(batchItems);

						// Report this batch to UI immediately
						if (batchItems.Count > 0 && onBatchLoaded != null)
						{
							System.Diagnostics.Debug.WriteLine($"LoadBackupItems: Reporting batch of {batchItems.Count} items to UI");
							onBatchLoaded.Invoke(batchItems);
						}

						System.Diagnostics.Debug.WriteLine($"LoadBackupItems: Completed with {allItems.Count} total items");
						return allItems.AsReadOnly();
					}

					if (result == -3)
					{
						// Buffer overflow - parse current buffer, report to UI, then grow buffer and retry
						IReadOnlyList<string> batchItems = ParseListedBackupItems(buffer.ToString());
						System.Diagnostics.Debug.WriteLine($"LoadBackupItems: Attempt {attempt} buffer overflow, parsed {batchItems.Count} items before overflow");
						allItems.AddRange(batchItems);

						// Report this batch to UI immediately so it can display them while we continue
						if (batchItems.Count > 0 && onBatchLoaded != null)
						{
							System.Diagnostics.Debug.WriteLine($"LoadBackupItems: Reporting batch of {batchItems.Count} items to UI before retry");
							onBatchLoaded.Invoke(batchItems);
						}

						// Grow buffer and loop to get remaining items
						bufferSize *= 2;
						System.Diagnostics.Debug.WriteLine($"LoadBackupItems: Growing buffer to {bufferSize} and retrying");
						continue;
					}

					// Error other than buffer overflow
					System.Diagnostics.Debug.WriteLine($"LoadBackupItems: Attempt {attempt} failed with result={result}");
					if (allItems.Count > 0 && onBatchLoaded != null)
					{
						System.Diagnostics.Debug.WriteLine($"LoadBackupItems: Reporting partial {allItems.Count} items on error");
						onBatchLoaded.Invoke(list0.AsReadOnly());
					}
					return allItems.AsReadOnly();
				}

				System.Diagnostics.Debug.WriteLine($"LoadBackupItems: All 8 buffer growth attempts exhausted");
				if (allItems.Count > 0 && onBatchLoaded != null)
				{
					System.Diagnostics.Debug.WriteLine($"LoadBackupItems: Reporting partial {allItems.Count} items (all attempts exhausted)");
					onBatchLoaded.Invoke(list.AsReadOnly());
				}
			}
			catch (Exception ex)
			{
				System.Diagnostics.Debug.WriteLine($"LoadBackupItems error: {ex.Message}");
				return new System.Collections.ObjectModel.ReadOnlyCollection<string>([]);
			}

			return new System.Collections.ObjectModel.ReadOnlyCollection<string>([]);
		}

		/// <summary>
		/// Returns true only when the backup type string explicitly identifies a file/folder backup.
		/// Defaults to false (treat as volume/disk) for any unknown or volume-type string so we never
		/// accidentally skip the volume dialog for a real volume backup.
		/// </summary>
		internal static bool IsFileFolderBackupType(string? backupType, string? filePath)
		{
			if (string.Equals(backupType, "SelectedFilesAndFolders", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(backupType, "Selected Files", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(backupType, "Selected Files & Folder", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}

			// Filename pattern fallback for ad-hoc / imported backups whose type string is unknown.
			if (!string.IsNullOrWhiteSpace(filePath))
			{
				return System.IO.Path.GetFileName(filePath)
					.Contains("_SelectedFiles_", StringComparison.OrdinalIgnoreCase);
			}

			return false;
		}

		internal static IReadOnlyList<VolumeInfo> GetBackupVolumesForRestorePoint(RestorePoint restorePoint)
		{
			ArgumentNullException.ThrowIfNull(restorePoint);

			try
			{
				(bool Success, List<SsbImageInfoResult> Images, string Error) = NativeBackupMountManager.GetImageInfoWithRestoreMetadata(restorePoint.FilePath);
				if (!Success || Images.Count == 0)
				{
					return [];
				}

				IReadOnlyList<SsbImageInfoResult> selectedRestorePointImages = SelectImagesForRestorePoint(restorePoint, Images);
				return [.. selectedRestorePointImages
					.Where(image => image.ImageIndex > 0)
					.Select((image, idx) => new VolumeInfo
					{
						ImageIndex = image.ImageIndex,
						Label = !string.IsNullOrWhiteSpace(image.RestoreMetadata?.SourceVolumeLabel)
							? image.RestoreMetadata.SourceVolumeLabel
							: (!string.IsNullOrWhiteSpace(image.Name) ? image.Name : $"Volume {idx + 1}"),
						Size = image.RestoreMetadata?.PartitionLengthBytes > 0
							? (long)image.RestoreMetadata.PartitionLengthBytes
							: 0,
						UsedSpace = image.RestoreMetadata?.SourceUsedSpaceBytes > 0
							? (long)image.RestoreMetadata.SourceUsedSpaceBytes
							: 0,
						PartitionNumber = image.RestoreMetadata?.PartitionNumber ?? 0,
						PartitionOffsetBytes = image.RestoreMetadata?.PartitionOffsetBytes ?? 0,
						PartitionLengthBytes = image.RestoreMetadata?.PartitionLengthBytes ?? 0,
						PartitionStyle = image.RestoreMetadata?.PartitionStyle ?? string.Empty,
						PartitionType = image.RestoreMetadata?.PartitionType ?? string.Empty,
						SourceVolumeGuidPath = image.RestoreMetadata?.SourceVolumeGuidPath ?? string.Empty,
						SourceVolumeMountPath = image.RestoreMetadata?.SourceVolumeMountPath ?? string.Empty,
						IsBootVolume = image.RestoreMetadata?.IsBootVolume == true,
						IsSystemVolume = image.RestoreMetadata?.IsSystemVolume == true,
						FileSystem = image.RestoreMetadata?.SourceFileSystem ?? string.Empty,
						IsResizable = true,
						TargetSize = image.RestoreMetadata?.PartitionLengthBytes > 0
							? (long)image.RestoreMetadata.PartitionLengthBytes
							: 0
					})
					.OrderBy(volume => volume.PartitionOffsetBytes)
					.ThenBy(volume => volume.PartitionNumber)];
			}
			catch
			{
				return [];
			}
		}

		internal static IReadOnlyList<SsbImageInfoResult> SelectImagesForRestorePoint(
			RestorePoint restorePoint,
			IReadOnlyList<SsbImageInfoResult> archiveImages)
		{
			ArgumentNullException.ThrowIfNull(restorePoint);
			ArgumentNullException.ThrowIfNull(archiveImages);

			if (archiveImages.Count == 0)
			{
				return [];
			}

			if (restorePoint.ImageIndex > 0)
			{
				SsbImageInfoResult? selectedImage = archiveImages.FirstOrDefault(image => image.ImageIndex == restorePoint.ImageIndex);
				if (selectedImage == null)
				{
					return [];
				}

				DateTime? selectedBackupStartTime = selectedImage.RestoreMetadata?.BackupStartTime;
				if (selectedBackupStartTime.HasValue)
				{
					IReadOnlyList<SsbImageInfoResult> matchingImages = [.. archiveImages
						.Where(image => image.RestoreMetadata?.BackupStartTime.HasValue == true)
						.Where(image => AreSameRestorePointTimestamp(image.RestoreMetadata!.BackupStartTime!.Value, selectedBackupStartTime.Value))
						.OrderBy(image => image.ImageIndex)];

					if (matchingImages.Count > 0)
					{
						return matchingImages;
					}
				}

				return [selectedImage];
			}

			if (restorePoint.Timestamp != default)
			{
				IReadOnlyList<SsbImageInfoResult> matchingByTimestamp = [.. archiveImages
					.Where(image => image.RestoreMetadata?.BackupStartTime.HasValue == true)
					.Where(image => AreSameRestorePointTimestamp(image.RestoreMetadata!.BackupStartTime!.Value, restorePoint.Timestamp))
					.OrderBy(image => image.ImageIndex)];

				if (matchingByTimestamp.Count > 0)
				{
					return matchingByTimestamp;
				}
			}

			return [.. archiveImages.OrderBy(image => image.ImageIndex)];
		}

		private static bool AreSameRestorePointTimestamp(DateTime left, DateTime right)
		{
			return Math.Abs((left - right).TotalSeconds) < 1;
		}

		internal static bool IsSelectedFilesBackupArchive(string backupPath)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(backupPath);
			return IsSelectedFilesBackupArchive(backupPath, GetRestorePointArchiveImages(backupPath));
		}

		internal static bool IsSelectedFilesBackupArchive(string backupPath, IReadOnlyList<RestorePointArchiveImage> archiveImages)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(backupPath);
			ArgumentNullException.ThrowIfNull(archiveImages);

			if (!string.Equals(System.IO.Path.GetExtension(backupPath), ".ssb", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}

			if (System.IO.Path.GetFileName(backupPath).Contains("_SelectedFiles_", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}

			return archiveImages.Any(image => string.Equals(image.BackupKind, "FILE_FOLDER_IMAGE", StringComparison.OrdinalIgnoreCase));
		}

		internal static bool ShouldTreatBackupAsSingleFileRestorePoint(string backupPath, IReadOnlyList<string> backupItems)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(backupPath);
			ArgumentNullException.ThrowIfNull(backupItems);

			if (!string.Equals(System.IO.Path.GetExtension(backupPath), ".ssb", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}

			string fileName = System.IO.Path.GetFileName(backupPath);
			if (fileName.Contains("_SelectedFiles_", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}

			return backupItems.Count > 0 &&
				DetermineRestoreTargetKind("Unknown", backupPath, backupItems) == RestoreTargetKind.FileOrFolder;
		}

		internal static IReadOnlyList<RestorePoint> CreateRestorePointsForBackupFile(
			string backupPath, string backupType, DateTime timestamp, int startingPointNumber,
			IReadOnlyList<RestorePointArchiveImage>? archiveImages = null, bool forceSingleRestorePoint = false,
			string? backupJobName = null)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(backupPath);
			ArgumentException.ThrowIfNullOrWhiteSpace(backupType);

			// If backup type is "Unknown" and we have a job name, use the job name instead
			string displayType = backupType;
			if (string.Equals(backupType, "Unknown", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(backupJobName))
			{
				displayType = backupJobName;
			}

			List<RestorePoint> restorePointsForBackup = [];
			IReadOnlyList<RestorePointArchiveImage> orderedArchiveImages = OrderRestorePointArchiveImages(archiveImages);

			bool isSelectedFilesBackupType = string.Equals(backupType, "Selected Files", StringComparison.OrdinalIgnoreCase);
			bool isDiskVolumeBackup = IsDiskVolumeBackup(orderedArchiveImages);

			// Collapse to single restore point if:
			// 1. Explicitly forced, OR
			// 2. No archive images available, OR
			// 3. It's a disk/volume backup (always use single point regardless of metadata), OR
			// 4. It's NOT a selected-files backup AND metadata says to collapse
			if (forceSingleRestorePoint ||
				orderedArchiveImages.Count == 0 ||
				isDiskVolumeBackup ||
				(!isSelectedFilesBackupType && ShouldCollapseArchiveImagesToSingleRestorePoint(orderedArchiveImages)))
			{
				restorePointsForBackup.Add(new RestorePoint
				{
					DisplayName = $"Point {startingPointNumber}: {displayType} Backup",
					Description = $"Created: {timestamp:yyyy-MM-dd HH:mm:ss}",
					BackupType = backupType,
					FilePath = backupPath,
					Timestamp = timestamp
				});

				return restorePointsForBackup;
			}

			int pointNumber = startingPointNumber;
			foreach (RestorePointArchiveImage archiveImage in orderedArchiveImages)
			{
				string volumeDisplay = GetRestorePointVolumeDisplayName(archiveImage);
				restorePointsForBackup.Add(new RestorePoint
				{
					DisplayName = $"Point {pointNumber}: {displayType} Backup - {volumeDisplay}",
					Description = $"Created: {timestamp:yyyy-MM-dd HH:mm:ss}",
					BackupType = backupType,
					FilePath = backupPath,
					Timestamp = timestamp,
					ImageIndex = archiveImage.ImageIndex
				});

				pointNumber++;
			}

			return restorePointsForBackup;
		}

		internal static RestoreTargetKind DetermineRestoreTargetKind(string? backupType, string? filePath, IEnumerable<string> backupItems)
		{
			ArgumentNullException.ThrowIfNull(backupItems);

			if (string.Equals(backupType, "Selected Files", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(backupType, "SelectedFilesAndFolders", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(backupType, "Selected Files & Folder", StringComparison.OrdinalIgnoreCase))
			{
				return RestoreTargetKind.FileOrFolder;
			}

			bool hasItems = false;
			bool hasDisk = false;
			bool hasVolume = false;
			bool hasNonDiskOrVolumeItem = false;

			foreach (string itemText in backupItems.Where(item => !string.IsNullOrWhiteSpace(item)))
			{
				hasItems = true;

				if (IsDiskBackupSurface(itemText))
				{
					hasDisk = true;
					continue;
				}

				if (IsVolumeBackupSurface(itemText))
				{
					hasVolume = true;
					continue;
				}

				hasNonDiskOrVolumeItem = true;
				break;
			}

			if (hasNonDiskOrVolumeItem)
			{
				return RestoreTargetKind.FileOrFolder;
			}

			if (hasDisk)
			{
				return RestoreTargetKind.Disk;
			}

			if (hasVolume)
			{
				return RestoreTargetKind.Volume;
			}

			if (!hasItems)
			{
				string normalizedFilePath = filePath ?? string.Empty;
				if (normalizedFilePath.Contains("disk", StringComparison.OrdinalIgnoreCase) ||
					normalizedFilePath.Contains("drive", StringComparison.OrdinalIgnoreCase) ||
					normalizedFilePath.Contains("physical", StringComparison.OrdinalIgnoreCase))
				{
					return RestoreTargetKind.Disk;
				}

				if (normalizedFilePath.Contains("volume", StringComparison.OrdinalIgnoreCase) ||
					normalizedFilePath.Contains("partition", StringComparison.OrdinalIgnoreCase))
				{
					return RestoreTargetKind.Volume;
				}
			}

			return RestoreTargetKind.FileOrFolder;
		}

		internal static bool ShouldKeepRestoreCompletionWindowOpen(RestoreTargetKind restoreTargetKind,
			bool requireAlternateDestination, VolumeInfo? selectedRestoreVolume, IReadOnlyList<VolumeInfo>? selectedRestoreDiskGroup)
		{
			if (restoreTargetKind == RestoreTargetKind.FileOrFolder)
			{
				return requireAlternateDestination;
			}

			if (selectedRestoreVolume?.IsBootVolume == true)
			{
				return true;
			}

			return selectedRestoreDiskGroup?.Any(volume => volume.IsBootVolume) == true;
		}

		private static string DetermineBackupTypeForPath(string backupPath)
		{
			string fileName = System.IO.Path.GetFileName(backupPath);
			if (fileName.Contains("_SelectedFiles_", StringComparison.OrdinalIgnoreCase))
			{
				return "Selected Files";
			}

			if (fileName.Contains("incremental", StringComparison.OrdinalIgnoreCase))
			{
				return "Incremental";
			}

			if (fileName.Contains("differential", StringComparison.OrdinalIgnoreCase))
			{
				return "Differential";
			}

			if (fileName.Contains("full", StringComparison.OrdinalIgnoreCase))
			{
				return "Full";
			}

			return "Unknown";
		}

		private static IReadOnlyList<RestorePointArchiveImage> GetRestorePointArchiveImages(string backupPath)
		{
			if (!string.Equals(System.IO.Path.GetExtension(backupPath), ".ssb", StringComparison.OrdinalIgnoreCase))
			{
				return [];
			}

			// Include file modification time in cache key to detect when backup file changes
			// This ensures cache is invalidated when incremental backups are added to the file
			string cacheKey = backupPath;
			try
			{
				if (File.Exists(backupPath))
				{
					var fileInfo = new FileInfo(backupPath);
					cacheKey = $"{backupPath}|{fileInfo.LastWriteTimeUtc.Ticks}";
				}
			}
			catch
			{
				// If we can't get file info, use just the path as key
				// This is acceptable; worst case we reload from disk
			}

			return ArchiveImageCache.GetOrAdd(cacheKey, _ => LoadRestorePointArchiveImages(backupPath));
		}

		private static IReadOnlyList<RestorePointArchiveImage> LoadRestorePointArchiveImages(string backupPath)
		{
			try
			{
				var (Success, Images, Error) = NativeBackupMountManager.GetImageInfoWithRestoreMetadata(backupPath);
				if (Success && Images.Count > 0)
				{
					return OrderRestorePointArchiveImages([.. Images.Select(image => new RestorePointArchiveImage
					{
						ImageIndex = image.ImageIndex,
						Name = image.Name,
						VolumeLabel = image.RestoreMetadata?.SourceVolumeLabel ?? string.Empty,
						SourceVolumeMountPath = image.RestoreMetadata?.SourceVolumeMountPath ?? string.Empty,
						PartitionOffsetBytes = image.RestoreMetadata?.PartitionOffsetBytes ?? 0,
						VolumeIndex = image.RestoreMetadata?.VolumeIndex ?? 0,
						BackupStartTime = image.RestoreMetadata?.BackupStartTime,
						BackupKind = image.RestoreMetadata?.BackupKind ?? string.Empty,
						CollapseToSingleRestorePoint = image.RestoreMetadata is not null
					})]);
				}

				var images = NativeBackupMountManager.GetImageInfo(backupPath);
				if (images.Success && images.Images.Count > 0)
				{
					return OrderRestorePointArchiveImages([.. images.Images.Select(image => new RestorePointArchiveImage
					{
						ImageIndex = image.ImageIndex,
						Name = image.Name
					})]);
				}
			}
			catch
			{
			}

			return [];
		}

		private static DateTime GetRestorePointTimestamp(string backupPath, IReadOnlyList<RestorePointArchiveImage> archiveImages)
		{
			if (TryGetBackupStartTime(backupPath, archiveImages, out DateTime backupStartTime))
			{
				return backupStartTime;
			}

			return GetEntryTimestamp(backupPath);
		}

		private static bool TryGetBackupStartTime(string backupPath, IReadOnlyList<RestorePointArchiveImage> archiveImages, out DateTime backupStartTime)
		{
			if (TryGetArchiveBackupStartTime(archiveImages, out backupStartTime))
			{
				return true;
			}

			return TryGetFileBackupStartTime(backupPath, out backupStartTime);
		}

		private static bool TryGetArchiveBackupStartTime(IReadOnlyList<RestorePointArchiveImage> archiveImages, out DateTime backupStartTime)
		{
			backupStartTime = default;

			if (archiveImages == null)
			{
				return false;
			}

			DateTime? earliestStartTime = archiveImages
				.Select(image => image.BackupStartTime)
				.Where(timestamp => timestamp.HasValue)
				.OrderBy(timestamp => timestamp)
				.FirstOrDefault();

			if (!earliestStartTime.HasValue)
			{
				return false;
			}

			backupStartTime = earliestStartTime.Value;
			return true;
		}

		private static bool TryGetFileBackupStartTime(string backupPath, out DateTime backupStartTime)
		{
			backupStartTime = default;

			string metadataPath = System.IO.Path.Combine(backupPath, "backup_metadata.dat");
			if (!Directory.Exists(backupPath) || !File.Exists(metadataPath))
			{
				return false;
			}

			foreach (string line in File.ReadLines(metadataPath))
			{
				if (!line.StartsWith("#BACKUP_START_TIME|", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}

				string timestampText = line["#BACKUP_START_TIME|".Length..].Trim();
				if (DateTime.TryParse(timestampText, out backupStartTime))
				{
					return true;
				}

				return false;
			}

			return false;
		}

		private static IReadOnlyList<string> ParseListedBackupItems(string listedContents)
		{
			if (string.IsNullOrWhiteSpace(listedContents))
			{
				return [];
			}

			return [.. listedContents
				.Split('\n', StringSplitOptions.RemoveEmptyEntries)
				.Select(item => item.Trim())
				.Where(item => !string.IsNullOrWhiteSpace(item) && !string.Equals(item, "(No files in backup)", StringComparison.OrdinalIgnoreCase))];
		}

		private static DateTime GetEntryTimestamp(string path)
		{
			return File.Exists(path) ? File.GetCreationTime(path) : Directory.GetCreationTime(path);
		}

		private static bool ShouldCollapseArchiveImagesToSingleRestorePoint(IReadOnlyList<RestorePointArchiveImage> archiveImages)
		{
			if (archiveImages == null || archiveImages.Count == 0)
			{
				return false;
			}

			return archiveImages.Any(image => image.CollapseToSingleRestorePoint);
		}

		private static bool IsDiskVolumeBackup(IReadOnlyList<RestorePointArchiveImage> archiveImages)
		{
			if (archiveImages == null || archiveImages.Count <= 1)
			{
				return false;
			}

			// A disk/volume backup has multiple images and is NOT a file/folder backup.
			// File/folder backups have BackupKind = "FILE_FOLDER_IMAGE"
			// Disk/volume backups have VolumeIndex > 0 or SourceVolumeMountPath set
			bool isFileFolderBackup = archiveImages.Any(image => string.Equals(image.BackupKind, "FILE_FOLDER_IMAGE", StringComparison.OrdinalIgnoreCase));

			if (isFileFolderBackup)
			{
				return false;
			}

			// Check if any image has volume indicators (VolumeIndex or SourceVolumeMountPath)
			return archiveImages.Any(image => image.VolumeIndex > 0 || !string.IsNullOrWhiteSpace(image.SourceVolumeMountPath));
		}

		private static IReadOnlyList<RestorePointArchiveImage> OrderRestorePointArchiveImages(IReadOnlyList<RestorePointArchiveImage>? archiveImages)
		{
			if (archiveImages == null || archiveImages.Count == 0)
			{
				return [];
			}

			return [.. archiveImages
				.Where(image => image.ImageIndex > 0)
				.OrderBy(image => image.PartitionOffsetBytes)
				.ThenBy(image => image.VolumeIndex <= 0 ? int.MaxValue : image.VolumeIndex)
				.ThenBy(image => image.ImageIndex)];
		}

		private static string GetRestorePointVolumeDisplayName(RestorePointArchiveImage archiveImage)
		{
			ArgumentNullException.ThrowIfNull(archiveImage);

			if (!string.IsNullOrWhiteSpace(archiveImage.VolumeLabel))
			{
				return archiveImage.VolumeLabel.Trim();
			}

			if (!string.IsNullOrWhiteSpace(archiveImage.SourceVolumeMountPath))
			{
				return archiveImage.SourceVolumeMountPath.TrimEnd('\\');
			}

			if (archiveImage.VolumeIndex > 0)
			{
				return $"Volume {archiveImage.VolumeIndex}";
			}

			if (!string.IsNullOrWhiteSpace(archiveImage.Name))
			{
				return archiveImage.Name.Trim();
			}

			return $"Image {archiveImage.ImageIndex}";
		}

		private static bool IsDiskBackupSurface(string itemText)
		{
			return itemText.Contains("PHYSICALDRIVE", StringComparison.OrdinalIgnoreCase);
		}

		private static bool IsVolumeBackupSurface(string itemText)
		{
			if (string.IsNullOrWhiteSpace(itemText))
			{
				return false;
			}

			string trimmed = itemText.Trim();
			return trimmed.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase) ||
				   trimmed.StartsWith("\\?\\Volume{", StringComparison.OrdinalIgnoreCase) ||
				   trimmed.EndsWith(@":\", StringComparison.OrdinalIgnoreCase) ||
				   (trimmed.Length == 2 && char.IsLetter(trimmed[0]) && trimmed[1] == ':');
		}
	}
}