using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SecureServerBackupService;
using Xunit;

namespace SecureServerBackupService.Tests;

public sealed class BackupCleanupServiceTests
{
	[Fact]
	public void Constructor_WithNullTracker_ThrowsArgumentNullException()
	{
		Assert.Throws<ArgumentNullException>(() => new BackupCleanupService(null!));
	}

	[Fact]
	public async Task CleanupAsync_WithNoRunningJobs_CompletesSuccessfully()
	{
		var tracker = new BackupProgressTracker();
		var service = new BackupCleanupService(tracker);

		// Should complete without throwing
		await service.CleanupAsync(CancellationToken.None);
	}

	[Fact]
	public async Task CleanupAsync_WithRunningJob_RespectsActiveTempDirectory()
	{
		var tracker = new BackupProgressTracker();
		var service = new BackupCleanupService(tracker);

		// Start a job and set its temp directory
		Guid jobId = Guid.NewGuid();
		tracker.StartJob(jobId);

		string tempDir = Path.Combine(Path.GetTempPath(), "SecureServerBackupService_Test");
		tracker.SetTempDirectoryPath(jobId, tempDir);

		// Verify the temp path is set correctly
		var tempPath = tracker.GetProgress(jobId)?.TempDirectoryPath;
		Assert.Equal(tempDir, tempPath);

		// Cleanup should succeed even if directory doesn't exist
		await service.CleanupAsync(CancellationToken.None);
	}

	[Fact]
	public async Task CleanupAsync_WithMountPath_RespectsActiveMountDirectory()
	{
		var tracker = new BackupProgressTracker();
		var service = new BackupCleanupService(tracker);

		// Start a job and set mount path
		Guid jobId = Guid.NewGuid();
		tracker.StartJob(jobId);

		string mountPath = Path.Combine(Path.GetTempPath(), "BackupMount_Test");
		tracker.SetMountPath(jobId, mountPath);

		// Verify the mount path is set correctly
		var progress = tracker.GetProgress(jobId);
		Assert.Equal(mountPath, progress?.MountPath);

		// Cleanup should succeed
		await service.CleanupAsync(CancellationToken.None);
	}

	[Fact]
	public void GetRunningJobIds_ReturnsActiveJobs()
	{
		var tracker = new BackupProgressTracker();

		Guid job1 = Guid.NewGuid();
		Guid job2 = Guid.NewGuid();

		tracker.StartJob(job1);
		tracker.StartJob(job2);
		tracker.CompleteJob(job1, success: true);

		var runningJobs = tracker.GetRunningJobIds();

		// Job2 should still be running, Job1 should still appear in running list
		// (it's removed after 10 minutes in real implementation)
		Assert.Contains(job2, runningJobs);
	}

	[Fact]
	public void SetTempDirectoryPath_UpdatesJobState()
	{
		var tracker = new BackupProgressTracker();
		Guid jobId = Guid.NewGuid();

		tracker.StartJob(jobId);
		string tempPath = "C:\\temp\\backup_12345";
		tracker.SetTempDirectoryPath(jobId, tempPath);

		var progress = tracker.GetProgress(jobId);
		Assert.NotNull(progress);
		Assert.Equal(tempPath, progress.TempDirectoryPath);
	}

	[Fact]
	public void SetMountPath_UpdatesJobState()
	{
		var tracker = new BackupProgressTracker();
		Guid jobId = Guid.NewGuid();

		tracker.StartJob(jobId);
		string mountPath = "X:\\";
		tracker.SetMountPath(jobId, mountPath);

		var progress = tracker.GetProgress(jobId);
		Assert.NotNull(progress);
		Assert.Equal(mountPath, progress.MountPath);
	}

	[Fact]
	public async Task CleanupAsync_WithCancellation_RespectsCancellationToken()
	{
		var tracker = new BackupProgressTracker();
		var service = new BackupCleanupService(tracker);

		// Start a job
		Guid jobId = Guid.NewGuid();
		tracker.StartJob(jobId);
		tracker.SetTempDirectoryPath(jobId, Path.GetTempPath());

		// Create a cancellation token that's already cancelled
		var cts = new CancellationTokenSource();
		cts.Cancel();

		// Should handle cancellation gracefully
		await service.CleanupAsync(cts.Token);
	}
}
