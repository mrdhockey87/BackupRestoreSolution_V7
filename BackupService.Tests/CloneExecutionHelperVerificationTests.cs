using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using SecureServerBackupCommon;
using Xunit;

namespace SecureServerBackupService.Tests;

public sealed class CloneExecutionHelperVerificationTests : IDisposable
{
	private readonly string _tempDirectory;

	public CloneExecutionHelperVerificationTests()
	{
		_tempDirectory = Path.Combine(Path.GetTempPath(), "SecureServerBackupTests", nameof(CloneExecutionHelperVerificationTests), Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDirectory);
		CloneExecutionHelper.ResetTestOverrides();
	}

	[Fact]
	public void ExecuteExportHyperVSystemJob_WhenVmSourceSelected_ExportsWithoutImportOrVerification()
	{
		BackupJob job = new()
		{
			Name = "ExportJob",
			DestinationPath = _tempDirectory,
			Type = BackupType.ExportHyperVSystem
		};
		job.HyperVMachines.Add("SourceVm");

		string exportedDiskPath = Path.Combine(_tempDirectory, "ExportJob", "SourceVm", "Virtual Hard Disks", "SourceVm.vhdx");
		Directory.CreateDirectory(Path.GetDirectoryName(exportedDiskPath)!);
		File.WriteAllText(exportedDiskPath, string.Empty);

		var progressMessages = new List<string>();
		int importInvocationCount = 0;
		int setupClInvocationCount = 0;
		int macResetInvocationCount = 0;
		int verifyInvocationCount = 0;

		CloneExecutionHelper.CreateCloneHyperVVirtualDiskFromVmOverride = (_, clonePaths, renameArtifacts, _) =>
		{
			Assert.False(renameArtifacts);
			Assert.Equal(Path.Combine(_tempDirectory, "ExportJob"), clonePaths.RootDirectory);
			return exportedDiskPath;
		};
		CloneExecutionHelper.CreateCloneHyperVVirtualMachineFromExportOverride = (_, _) => importInvocationCount++;
		CloneExecutionHelper.ScheduleSetupClPendingRequestOverride = _ => setupClInvocationCount++;
		CloneExecutionHelper.RegenerateHyperVVirtualMachineMacAddressOverride = _ => macResetInvocationCount++;
		CloneExecutionHelper.VerifyHyperVCloneOverride = parameters =>
		{
			verifyInvocationCount++;
			return (0, CreatePassingReport());
		};

		string exportPath = CloneExecutionHelper.ExecuteExportHyperVSystemJob(job, (percentage, message) => progressMessages.Add($"{percentage}:{message}"));

		Assert.Equal(Path.Combine(_tempDirectory, "ExportJob"), exportPath);
		Assert.Equal(0, importInvocationCount);
		Assert.Equal(0, setupClInvocationCount);
		Assert.Equal(0, macResetInvocationCount);
		Assert.Equal(0, verifyInvocationCount);
		Assert.Contains(progressMessages, message => message.Contains("Starting Hyper-V System export 'ExportJob'", StringComparison.Ordinal));
		Assert.Contains(progressMessages, message => message.Contains("Hyper-V System export completed", StringComparison.Ordinal));
	}

	[Fact]
	public void ExecuteCloneHyperVSystemJob_WhenVmSourceCloneVerificationRuns_PassesExportedDiskPathExportRootAndTargetVmName()
	{
		BackupJob job = new()
		{
			Name = "CloneJob",
			DestinationPath = _tempDirectory,
			RenameHyperVSystem = true,
			RenameHyperVSystemName = "RenamedClone"
		};
		job.HyperVMachines.Add("SourceVm");

		string exportedDiskPath = Path.Combine(_tempDirectory, "RenamedClone", "Win10OEM", "Virtual Hard Disks", "SourceVm.avhdx");
		Directory.CreateDirectory(Path.GetDirectoryName(exportedDiskPath)!);
		File.WriteAllText(exportedDiskPath, string.Empty);

		var progressMessages = new List<string>();
		BackupEngineInterop.HyperVVerifyParams? capturedVerifyParams = null;
		int importInvocationCount = 0;
		int setupClInvocationCount = 0;
		int macResetInvocationCount = 0;

		CloneExecutionHelper.CreateCloneHyperVVirtualDiskFromVmOverride = (_, clonePaths, _, _) => exportedDiskPath;
		CloneExecutionHelper.CreateCloneHyperVVirtualMachineFromExportOverride = (vmName, exportRoot) =>
		{
			importInvocationCount++;
			Assert.Equal("RenamedClone", vmName);
			Assert.Equal(Path.Combine(_tempDirectory, "RenamedClone"), exportRoot);
		};
		CloneExecutionHelper.ScheduleSetupClPendingRequestOverride = virtualDiskPath =>
		{
			setupClInvocationCount++;
			Assert.Equal(exportedDiskPath, virtualDiskPath);
		};
		CloneExecutionHelper.RegenerateHyperVVirtualMachineMacAddressOverride = vmName =>
		{
			macResetInvocationCount++;
			Assert.Equal("RenamedClone", vmName);
		};
		CloneExecutionHelper.VerifyHyperVCloneOverride = parameters =>
		{
			capturedVerifyParams = parameters;
			return (0, CreatePassingReport());
		};

		CloneExecutionHelper.ExecuteCloneHyperVSystemJob(job, (percentage, message) => progressMessages.Add($"{percentage}:{message}"));

		Assert.Equal(1, importInvocationCount);
		Assert.Equal(1, setupClInvocationCount);
		Assert.Equal(1, macResetInvocationCount);
		Assert.NotNull(capturedVerifyParams);
		Assert.Equal("SourceVm", capturedVerifyParams.Value.SourceVmName);
		Assert.Equal("RenamedClone", capturedVerifyParams.Value.CloneVmName);
		Assert.Equal(exportedDiskPath, capturedVerifyParams.Value.CloneVhdxPath);
		Assert.Equal(Path.Combine(_tempDirectory, "RenamedClone", "Win10OEM"), capturedVerifyParams.Value.CloneExportPath);
		Assert.Contains(progressMessages, message => message.Contains("Verifying cloned Hyper-V VM 'RenamedClone'", StringComparison.Ordinal));
	}

	[Fact]
	public void ExecuteCloneHyperVSystemJob_WhenVmSourceCloneVerificationFails_ThrowsFirstFailureDetail()
	{
		BackupJob job = new()
		{
			Name = "CloneJob",
			DestinationPath = _tempDirectory
		};
		job.HyperVMachines.Add("SourceVm");

		string exportedDiskPath = Path.Combine(_tempDirectory, "CloneJob", "ExportedVm", "Virtual Hard Disks", "SourceVm.vhdx");
		Directory.CreateDirectory(Path.GetDirectoryName(exportedDiskPath)!);
		File.WriteAllText(exportedDiskPath, string.Empty);

		CloneExecutionHelper.CreateCloneHyperVVirtualDiskFromVmOverride = (_, _, _, _) => exportedDiskPath;
		CloneExecutionHelper.CreateCloneHyperVVirtualMachineFromExportOverride = (_, _) => { };
		CloneExecutionHelper.VerifyHyperVCloneOverride = _ =>
		{
			BackupEngineInterop.HyperVVerifyReport report = CreatePassingReport();
			report.OverallPass = false;
			report.FirstFailureDetail = "Parent locator present but parent file not found";
			return (-1, report);
		};

		InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() =>
			CloneExecutionHelper.ExecuteCloneHyperVSystemJob(job, (_, _) => { }));

		Assert.Contains("Clone Hyper-V System verification failed", ex.Message, StringComparison.Ordinal);
		Assert.Contains("Parent locator present but parent file not found", ex.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void TryResolvePhysicalDiskNumber_WhenDevicePathProvided_ExtractsDiskNumber()
	{
		Assert.True(SecureServerBackupCommon.HyperVBackupTreeHelper.TryResolvePhysicalDiskNumber(@"\\.\PHYSICALDRIVE5", out int dotDiskNumber));
		Assert.Equal(5, dotDiskNumber);

		Assert.True(SecureServerBackupCommon.HyperVBackupTreeHelper.TryResolvePhysicalDiskNumber(@"\\?\PHYSICALDRIVE12", out int extendedDiskNumber));
		Assert.Equal(12, extendedDiskNumber);
	}

	[Fact]
	public void TryResolvePhysicalDiskNumber_WhenVolumeGuidHasDriveLetter_ResolvesBackingDisk()
	{
		using var volumeSearcher = new ManagementObjectSearcher("SELECT DeviceID, DriveLetter FROM Win32_Volume");
		ManagementObject? volumeWithLetter = volumeSearcher.Get()
			.Cast<ManagementObject>()
			.FirstOrDefault(volume => !string.IsNullOrWhiteSpace(volume["DriveLetter"]?.ToString()) &&
				!string.IsNullOrWhiteSpace(volume["DeviceID"]?.ToString()));

		if (volumeWithLetter == null)
		{
			return;
		}

		string volumeGuidPath = volumeWithLetter["DeviceID"]!.ToString()!;

		Assert.True(SecureServerBackupCommon.HyperVBackupTreeHelper.TryResolvePhysicalDiskNumber(volumeGuidPath, out int diskNumber));
		Assert.True(diskNumber >= 0);
	}

	[Fact]
	public void TryResolvePhysicalDiskNumber_WhenVolumeGuidHasNoDriveLetter_ResolvesBackingDisk()
	{
		using var volumeSearcher = new ManagementObjectSearcher("SELECT DeviceID, DriveLetter FROM Win32_Volume");
		ManagementObject? hiddenVolume = volumeSearcher.Get()
			.Cast<ManagementObject>()
			.FirstOrDefault(volume =>
				string.IsNullOrWhiteSpace(volume["DriveLetter"]?.ToString()) &&
				!string.IsNullOrWhiteSpace(volume["DeviceID"]?.ToString()) &&
				volume["DeviceID"]!.ToString()!.Contains(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase));

		if (hiddenVolume == null)
		{
			return;
		}

		string volumeGuidPath = hiddenVolume["DeviceID"]!.ToString()!;

		Assert.True(SecureServerBackupCommon.HyperVBackupTreeHelper.TryResolvePhysicalDiskNumber(volumeGuidPath, out int diskNumber));
		Assert.True(diskNumber >= 0);
	}

	[Fact]
	public void TryUseSingleResolvedDiskFallback_WhenHiddenVolumeAndOneKnownDisk_GroupsWithKnownDisk()
	{
		var resolvedDisks = new Dictionary<int, List<string>>
		{
			[3] = [@"C:\"]
		};

		bool resolved = SecureServerBackupCommon.CloneExecutionHelper.TryUseSingleResolvedDiskFallback(
			@"\\?\Volume{93f24654-5468-48be-b16e-34e0b5686389}\",
			resolvedDisks,
			_ => { },
			out int diskNumber);

		Assert.True(resolved);
		Assert.Equal(3, diskNumber);
	}

	[Fact]
	public void BuildArchivedVirtualDiskPath_UsesLastWriteTimestampAndSanitizesForFilename()
	{
		string virtualDiskPath = Path.Combine(_tempDirectory, "CloneJob.vhdx");
		DateTime lastWrite = new(2026, 12, 20, 14, 26, 0, DateTimeKind.Local);

		string archivedPath = CloneExecutionHelper.BuildArchivedVirtualDiskPath(virtualDiskPath, lastWrite, _ => false);

		Assert.Equal(Path.Combine(_tempDirectory, "CloneJob_Dec-20-2026_02-26_PM.vhdx"), archivedPath);
	}

	[Fact]
	public void TryArchiveExistingVirtualDisk_WhenFileExists_RenamesUsingLastWriteTimestamp()
	{
		string virtualDiskPath = Path.Combine(_tempDirectory, "CloneJob.vhdx");
		File.WriteAllText(virtualDiskPath, "existing");
		File.SetLastWriteTime(virtualDiskPath, new DateTime(2026, 12, 20, 14, 26, 0, DateTimeKind.Local));

		bool archived = CloneExecutionHelper.TryArchiveExistingVirtualDisk(virtualDiskPath, null, out string? archivedPath);

		Assert.True(archived);
		Assert.NotNull(archivedPath);
		Assert.False(File.Exists(virtualDiskPath));
		Assert.True(File.Exists(archivedPath));
		Assert.Equal("CloneJob_Dec-20-2026_02-26_PM.vhdx", Path.GetFileName(archivedPath));
	}

	[Fact]
	public void RestoreArchivedVirtualDiskOnFailure_RestoresOriginalPathFromArchivedFile()
	{
		string virtualDiskPath = Path.Combine(_tempDirectory, "CloneJob.vhdx");
		string archivedPath = Path.Combine(_tempDirectory, "CloneJob_Dec-20-2026_02-26_PM.vhdx");
		File.WriteAllText(virtualDiskPath, "new-partial");
		File.WriteAllText(archivedPath, "existing-good");

		CloneExecutionHelper.RestoreArchivedVirtualDiskOnFailure(virtualDiskPath, archivedPath, null);

		Assert.True(File.Exists(virtualDiskPath));
		Assert.False(File.Exists(archivedPath));
		Assert.Equal("existing-good", File.ReadAllText(virtualDiskPath));
	}

	[Fact]
	public void TryResolvePhysicalDiskNumber_WhenPathIsNotDiskOrDriveLetter_ReturnsFalse()
	{
		Assert.False(SecureServerBackupCommon.HyperVBackupTreeHelper.TryResolvePhysicalDiskNumber(@"\\?\Volume{1234}\", out int diskNumber));
		Assert.Equal(-1, diskNumber);
	}

	public void Dispose()
	{
		CloneExecutionHelper.ResetTestOverrides();

		if (Directory.Exists(_tempDirectory))
		{
			Directory.Delete(_tempDirectory, recursive: true);
		}
	}

	private static BackupEngineInterop.HyperVVerifyReport CreatePassingReport()
		=> new()
		{
			OverallPass = true,
			Checks = new BackupEngineInterop.HyperVVerifyCheckResult[32],
			SourceChecksum = string.Empty,
			CloneChecksum = string.Empty,
			FirstFailureDetail = string.Empty
		};
}
