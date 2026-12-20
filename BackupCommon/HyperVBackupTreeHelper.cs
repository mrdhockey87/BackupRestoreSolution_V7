using System;
using System.Collections.Generic;
using System.Buffers.Binary;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using SecureServerBackupCommon;

namespace SecureServerBackupCommon
{
	/// <summary>
	/// Helper methods for Hyper-V backup tree operations and system disk detection.
	/// </summary>
	public static class HyperVBackupTreeHelper
	{
		/// <summary>
		/// Determines whether SetupCl should be scheduled for a Hyper-V clone operation.
		/// </summary>
		public static bool ShouldScheduleSetupCl(
			bool renameHyperVSystem,
			string? renameHyperVSystemName,
			BackupTarget target,
			IEnumerable<string>? sourcePaths,
			IEnumerable<int>? protectedDiskIndexes = null)
		{
			bool renamedClone = renameHyperVSystem && !string.IsNullOrWhiteSpace(renameHyperVSystemName);
			HashSet<int> protectedDisks = protectedDiskIndexes?
				.Where(index => index >= 0)
				.ToHashSet() ?? new HashSet<int>();

			bool clonedFromSystemDisk = target == BackupTarget.Disk && (sourcePaths?.Any(path =>
				TryGetPhysicalDriveNumber(path, out int diskNumber) && protectedDisks.Contains(diskNumber)) ?? false);

			return renamedClone || clonedFromSystemDisk;
		}

		public static bool TryResolvePhysicalDiskNumber(string? sourcePath, out int diskNumber, Action<string>? logger = null)
		{
			diskNumber = -1;
			if (string.IsNullOrWhiteSpace(sourcePath))
			{
				return false;
			}

			if (TryGetPhysicalDriveNumber(sourcePath, out diskNumber))
			{
				return true;
			}

			if (sourcePath.Length >= 2 && sourcePath[1] == ':' && char.IsLetter(sourcePath[0]))
			{
				return TryResolveDriveLetterToDiskNumber(sourcePath, out diskNumber, logger);
			}

			if (sourcePath.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase))
			{
				return TryResolveVolumeGuidToDiskNumber(sourcePath, out diskNumber, logger);
			}

			return false;
		}

		private static bool TryResolveDriveLetterToDiskNumber(string sourcePath, out int diskNumber, Action<string>? logger)
		{
			diskNumber = -1;

			try
			{
				string driveLetter = sourcePath[0].ToString().ToUpperInvariant();
				string logicalDiskName = $"{driveLetter}:";
				logger?.Invoke($"[INFO] Resolving drive '{driveLetter}' to a physical disk...");

				using var logicalDiskSearcher = new ManagementObjectSearcher(
					$"SELECT * FROM Win32_LogicalDisk WHERE Name = '{logicalDiskName}'");
				foreach (ManagementObject logicalDisk in logicalDiskSearcher.Get().Cast<ManagementObject>())
				{
					using var partitionSearcher = new ManagementObjectSearcher(
						$"ASSOCIATORS OF {{Win32_LogicalDisk.DeviceID='{logicalDiskName}'}} WHERE AssocClass = Win32_LogicalDiskToPartition");

					foreach (ManagementObject partition in partitionSearcher.Get().Cast<ManagementObject>())
					{
						object? partitionDeviceId = partition["DeviceID"];
						if (partitionDeviceId == null)
						{
							continue;
						}

						using var diskSearcher = new ManagementObjectSearcher(
							$"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{partitionDeviceId}'}} WHERE AssocClass = Win32_DiskDriveToDiskPartition");

						foreach (ManagementObject disk in diskSearcher.Get().Cast<ManagementObject>())
						{
							if (disk["Index"] != null && int.TryParse(disk["Index"].ToString(), out diskNumber))
							{
								logger?.Invoke($"[INFO] Successfully resolved drive '{driveLetter}' to \\\\.\\PHYSICALDRIVE{diskNumber}");
								return true;
							}
						}
					}
				}
			}
			catch (Exception ex)
			{
				logger?.Invoke($"[WARNING] Error resolving drive letter '{sourcePath}' to physical disk: {ex.Message}");
			}

			return false;
		}

		private static bool TryResolveVolumeGuidToDiskNumber(string sourcePath, out int diskNumber, Action<string>? logger)
		{
			diskNumber = -1;

			try
			{
				string normalizedVolume = NormalizeVolumeDevicePath(sourcePath);
				logger?.Invoke($"[INFO] Resolving volume '{normalizedVolume}' to a physical disk...");

				if (TryResolveVolumeGuidUsingDiskExtents(normalizedVolume, out diskNumber))
				{
					logger?.Invoke($"[INFO] Successfully resolved volume '{normalizedVolume}' to \\\\.\\PHYSICALDRIVE{diskNumber}");
					return true;
				}

				using var volumeSearcher = new ManagementObjectSearcher(
					"SELECT DeviceID, DriveLetter FROM Win32_Volume");

				foreach (ManagementObject volume in volumeSearcher.Get().Cast<ManagementObject>())
				{
					string? volumeDeviceId = volume["DeviceID"]?.ToString();
					if (string.IsNullOrWhiteSpace(volumeDeviceId) ||
						!string.Equals(NormalizeVolumeDevicePath(volumeDeviceId), normalizedVolume, StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}

					string? driveLetter = volume["DriveLetter"]?.ToString();
					if (!string.IsNullOrWhiteSpace(driveLetter) &&
						TryResolveDriveLetterToDiskNumber(driveLetter, out diskNumber, logger))
					{
						logger?.Invoke($"[INFO] Successfully resolved volume '{normalizedVolume}' to \\\\.\\PHYSICALDRIVE{diskNumber}");
						return true;
					}

					using var volumePartitionSearcher = new ManagementObjectSearcher("SELECT Antecedent, Dependent FROM Win32_VolumeToPartition");
					foreach (ManagementObject relation in volumePartitionSearcher.Get().Cast<ManagementObject>())
					{
						ManagementBaseObject? antecedent = relation["Antecedent"] as ManagementBaseObject;
						ManagementBaseObject? dependent = relation["Dependent"] as ManagementBaseObject;
						string? antecedentDeviceId = antecedent?["DeviceID"]?.ToString();
						string? partitionDeviceId = dependent?["DeviceID"]?.ToString();

						if (string.IsNullOrWhiteSpace(antecedentDeviceId) ||
							string.IsNullOrWhiteSpace(partitionDeviceId) ||
							!string.Equals(NormalizeVolumeDevicePath(antecedentDeviceId), normalizedVolume, StringComparison.OrdinalIgnoreCase))
						{
							continue;
						}

						string escapedPartitionDeviceId = partitionDeviceId.Replace("'", "''", StringComparison.Ordinal);
						using var diskSearcher = new ManagementObjectSearcher(
							$"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{escapedPartitionDeviceId}'}} WHERE AssocClass = Win32_DiskDriveToDiskPartition");
						foreach (ManagementObject disk in diskSearcher.Get().Cast<ManagementObject>())
						{
							if (disk["Index"] != null && int.TryParse(disk["Index"].ToString(), out diskNumber))
							{
								logger?.Invoke($"[INFO] Successfully resolved volume '{normalizedVolume}' to \\\\.\\PHYSICALDRIVE{diskNumber}");
								return true;
							}
						}
					}

					foreach (ManagementObject partition in volume.GetRelated(
						"Win32_DiskPartition",
						"Win32_VolumeToPartition",
						null,
						null,
						null,
						null,
						false,
						null).Cast<ManagementObject>())
					{
						foreach (ManagementObject disk in partition.GetRelated(
							"Win32_DiskDrive",
							"Win32_DiskDriveToDiskPartition",
							null,
							null,
							null,
							null,
							false,
							null).Cast<ManagementObject>())
						{
							if (disk["Index"] != null && int.TryParse(disk["Index"].ToString(), out diskNumber))
							{
								logger?.Invoke($"[INFO] Successfully resolved volume '{normalizedVolume}' to \\\\.\\PHYSICALDRIVE{diskNumber}");
								return true;
							}
						}
					}
				}
			}
			catch (Exception ex)
			{
				logger?.Invoke($"[WARNING] Error resolving volume '{sourcePath}' to physical disk: {ex.Message}");
			}

			return false;
		}

		private static string NormalizeVolumeDevicePath(string volumePath)
		{
			if (string.IsNullOrWhiteSpace(volumePath))
			{
				return string.Empty;
			}

			return volumePath.Trim().TrimEnd('\\');
		}

		private const uint IoctlVolumeGetVolumeDiskExtents = 0x00070000;

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
		private static extern nint CreateFileW(
			string lpFileName,
			uint dwDesiredAccess,
			uint dwShareMode,
			nint lpSecurityAttributes,
			uint dwCreationDisposition,
			uint dwFlagsAndAttributes,
			nint hTemplateFile);

		[DllImport("kernel32.dll", SetLastError = true)]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool DeviceIoControl(
			nint hDevice,
			uint dwIoControlCode,
			nint lpInBuffer,
			uint nInBufferSize,
			byte[] lpOutBuffer,
			uint nOutBufferSize,
			out uint lpBytesReturned,
			nint lpOverlapped);

		[DllImport("kernel32.dll", SetLastError = true)]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool CloseHandle(nint hObject);

		private static bool TryResolveVolumeGuidUsingDiskExtents(string normalizedVolume, out int diskNumber)
		{
			diskNumber = -1;
			if (string.IsNullOrWhiteSpace(normalizedVolume) || !normalizedVolume.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}

			nint volumeHandle = CreateFileW(
				normalizedVolume + "\\",
				0,
				7,
				nint.Zero,
				3,
				0,
				nint.Zero);

			if (volumeHandle == nint.Zero || volumeHandle == new nint(-1))
			{
				return false;
			}

			try
			{
				byte[] buffer = new byte[4096];
				if (!DeviceIoControl(
					volumeHandle,
					IoctlVolumeGetVolumeDiskExtents,
					nint.Zero,
					0,
					buffer,
					(uint)buffer.Length,
					out _,
					nint.Zero))
				{
					return false;
				}

				uint extentCount = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(0, 4));
				if (extentCount == 0)
				{
					return false;
				}

				const int diskExtentOffset = 8;
				diskNumber = (int)BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(diskExtentOffset, 4));
				return diskNumber >= 0;
			}
			finally
			{
				CloseHandle(volumeHandle);
			}
		}

		public static bool TryGetPhysicalDriveNumber(string? path, out int diskNumber)
		{
			diskNumber = -1;
			if (string.IsNullOrWhiteSpace(path))
			{
				return false;
			}

			const string physicalDrivePrefix = "PHYSICALDRIVE";
			int prefixIndex = path.LastIndexOf(physicalDrivePrefix, StringComparison.OrdinalIgnoreCase);
			if (prefixIndex < 0)
			{
				return false;
			}

			string suffix = path[(prefixIndex + physicalDrivePrefix.Length)..].Trim();
			return int.TryParse(suffix, out diskNumber);
		}
	}
}
