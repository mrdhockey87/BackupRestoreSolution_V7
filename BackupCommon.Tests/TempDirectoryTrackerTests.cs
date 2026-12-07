using System;
using System.Collections.Generic;
using System.IO;
using SecureServerBackupCommon;
using Xunit;

namespace SecureServerBackupCommon.Tests;

public sealed class TempDirectoryTrackerTests
{
	[Fact]
	public void RegisterDirectory_AddsDirectoryToTracking()
	{
		// Arrange
		TempDirectoryTracker.Clear();
		string testPath = @"C:\Temp\TestDir";
		string sessionId = Guid.NewGuid().ToString("N");

		// Act
		TempDirectoryTracker.RegisterDirectory(testPath, sessionId, "test description");

		// Assert
		Assert.True(TempDirectoryTracker.IsDirectoryActive(testPath));
	}

	[Fact]
	public void UnregisterDirectory_RemovesDirectoryFromTracking()
	{
		// Arrange
		TempDirectoryTracker.Clear();
		string testPath = @"C:\Temp\TestDir";
		string sessionId = Guid.NewGuid().ToString("N");
		TempDirectoryTracker.RegisterDirectory(testPath, sessionId);

		// Act
		TempDirectoryTracker.UnregisterDirectory(testPath);

		// Assert
		Assert.False(TempDirectoryTracker.IsDirectoryActive(testPath));
	}

	[Fact]
	public void IsDirectoryActive_ReturnsFalseForNullOrWhiteSpace()
	{
		// Arrange
		TempDirectoryTracker.Clear();

		// Act & Assert
		Assert.False(TempDirectoryTracker.IsDirectoryActive(null!));
		Assert.False(TempDirectoryTracker.IsDirectoryActive(""));
		Assert.False(TempDirectoryTracker.IsDirectoryActive("   "));
	}

	[Fact]
	public void GetActiveDirectoriesForSession_ReturnsSessioSpecificDirs()
	{
		// Arrange
		TempDirectoryTracker.Clear();
		string sessionId1 = Guid.NewGuid().ToString("N");
		string sessionId2 = Guid.NewGuid().ToString("N");

		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir1", sessionId1);
		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir2", sessionId1);
		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir3", sessionId2);

		// Act
		var dirs1 = TempDirectoryTracker.GetActiveDirectoriesForSession(sessionId1);
		var dirs2 = TempDirectoryTracker.GetActiveDirectoriesForSession(sessionId2);

		// Assert
		Assert.Equal(2, dirs1.Count);
		Assert.Single(dirs2);
	}

	[Fact]
	public void GetAllActiveDirectories_ReturnsAllTrackedDirs()
	{
		// Arrange
		TempDirectoryTracker.Clear();
		string sessionId = Guid.NewGuid().ToString("N");

		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir1", sessionId);
		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir2", sessionId);
		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir3", sessionId);

		// Act
		var allDirs = TempDirectoryTracker.GetAllActiveDirectories();

		// Assert
		Assert.Equal(3, allDirs.Count);
	}

	[Fact]
	public void GetActiveDirectoryCount_ReturnsCorrectCount()
	{
		// Arrange
		TempDirectoryTracker.Clear();
		string sessionId = Guid.NewGuid().ToString("N");

		// Act & Assert
		Assert.Equal(0, TempDirectoryTracker.GetActiveDirectoryCount());

		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir1", sessionId);
		Assert.Equal(1, TempDirectoryTracker.GetActiveDirectoryCount());

		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir2", sessionId);
		Assert.Equal(2, TempDirectoryTracker.GetActiveDirectoryCount());

		TempDirectoryTracker.UnregisterDirectory(@"C:\Temp\Dir1");
		Assert.Equal(1, TempDirectoryTracker.GetActiveDirectoryCount());
	}

	[Fact]
	public void Clear_RemovesAllTrackedDirectories()
	{
		// Arrange
		string sessionId = Guid.NewGuid().ToString("N");
		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir1", sessionId);
		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir2", sessionId);

		// Act
		TempDirectoryTracker.Clear();

		// Assert
		Assert.Equal(0, TempDirectoryTracker.GetActiveDirectoryCount());
	}

	[Fact]
	public void RegisterDirectory_IgnoresNullOrWhiteSpacePath()
	{
		// Arrange
		TempDirectoryTracker.Clear();
		string sessionId = Guid.NewGuid().ToString("N");

		// Act
		TempDirectoryTracker.RegisterDirectory(null!, sessionId);
		TempDirectoryTracker.RegisterDirectory("", sessionId);
		TempDirectoryTracker.RegisterDirectory("   ", sessionId);

		// Assert
		Assert.Equal(0, TempDirectoryTracker.GetActiveDirectoryCount());
	}

	[Fact]
	public void RegisterDirectory_NormalizesPathCasing()
	{
		// Arrange
		TempDirectoryTracker.Clear();
		string sessionId = Guid.NewGuid().ToString("N");

		// Act
		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir", sessionId);

		// Assert - Should be case-insensitive
		Assert.True(TempDirectoryTracker.IsDirectoryActive(@"c:\temp\dir"));
		Assert.True(TempDirectoryTracker.IsDirectoryActive(@"C:\TEMP\DIR"));
	}

	[Fact]
	public void MarkAsOrphaned_ChangesDirectoryStatus()
	{
		// Arrange
		TempDirectoryTracker.Clear();
		string testPath = @"C:\Temp\TestDir";
		string sessionId = Guid.NewGuid().ToString("N");
		TempDirectoryTracker.RegisterDirectory(testPath, sessionId);

		// Act
		TempDirectoryTracker.MarkAsOrphaned(testPath);

		// Assert
		Assert.False(TempDirectoryTracker.IsDirectoryActive(testPath));
	}

	[Fact]
	public void GetAllTrackedDirectories_ReturnsAllIncludingOrphaned()
	{
		// Arrange
		TempDirectoryTracker.Clear();
		string sessionId = Guid.NewGuid().ToString("N");
		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir1", sessionId);
		TempDirectoryTracker.RegisterDirectory(@"C:\Temp\Dir2", sessionId);
		TempDirectoryTracker.MarkAsOrphaned(@"C:\Temp\Dir1");

		// Act
		var allTracked = TempDirectoryTracker.GetAllTrackedDirectories();
		var activeOnly = TempDirectoryTracker.GetAllActiveDirectories();

		// Assert
		Assert.Equal(2, allTracked.Count);     // All tracked dirs
		Assert.Single(activeOnly);              // Only active dirs
	}

	[Fact]
	public void ScanForCleanupCandidates_SkipsActiveDirectories()
	{
		// Arrange
		TempDirectoryTracker.Clear();
		string sessionId = Guid.NewGuid().ToString("N");
		var tempPath = Path.GetTempPath();
		var testDir = Path.Combine(tempPath, "SecureServerBackup");

		// Register a directory to protect it
		if (!Directory.Exists(testDir))
		{
			Directory.CreateDirectory(testDir);
		}

		TempDirectoryTracker.RegisterDirectory(testDir, sessionId);

		// Act
		var candidates = TempDirectoryTracker.ScanForCleanupCandidates();

		// Assert - Should not include the registered directory
		Assert.DoesNotContain(candidates, c => c.FullPath.Equals(testDir, StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void ScanForCleanupCandidates_SkipsTopLevelDirectoryWithActiveDescendant()
	{
		TempDirectoryTracker.Clear();
		string topLevelPath = Path.Combine(Path.GetTempPath(), "SecureServerBackup");
		string activePath = Path.Combine(topLevelPath, "SSB", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(activePath);

		TempDirectoryTracker.RegisterDirectory(activePath, Guid.NewGuid().ToString("N"));

		try
		{
			var candidates = TempDirectoryTracker.ScanForCleanupCandidates();

			Assert.DoesNotContain(candidates, c => c.FullPath.Equals(topLevelPath, StringComparison.OrdinalIgnoreCase));
		}
		finally
		{
			TempDirectoryTracker.UnregisterDirectory(activePath);
			Directory.Delete(activePath, recursive: true);
			string ssbPath = Path.Combine(topLevelPath, "SSB");
			if (Directory.Exists(ssbPath) && Directory.GetFileSystemEntries(ssbPath).Length == 0)
			{
				Directory.Delete(ssbPath);
			}
		}
	}

	[Fact]
	public void GetCleanupCandidatesOlderThan_FiltersBeforeMinAge()
	{
		// Arrange
		TempDirectoryTracker.Clear();

		// Act - Look for directories older than 1 day (should be empty or only very old ones)
		var candidates = TempDirectoryTracker.GetCleanupCandidatesOlderThan(TimeSpan.FromDays(1));

		// Assert - Should return only directories older than 1 day
		foreach (var candidate in candidates)
		{
			Assert.True(candidate.Age >= TimeSpan.FromDays(1), 
				$"Directory {candidate.FullPath} is only {candidate.Age.TotalHours} hours old");
		}
	}

	[Fact]
	public void GetOrphanedDirectoryCount_ReturnsCorrectCount()
	{
		// Arrange
		TempDirectoryTracker.Clear();

		// Act
		int count = TempDirectoryTracker.GetOrphanedDirectoryCount();

		// Assert - Count should be >= 0 and reasonable
		Assert.True(count >= 0);
		Assert.True(count <= 1000, "Orphaned count seems unreasonably high");
	}

	[Fact]
	public void GetOrphanedDirectoriesTotalSize_ReturnsValidSize()
	{
		// Arrange
		TempDirectoryTracker.Clear();

		// Act
		long totalSize = TempDirectoryTracker.GetOrphanedDirectoriesTotalSize();

		// Assert - Size should be >= 0
		Assert.True(totalSize >= 0, "Size cannot be negative");
	}

	[Fact]
	public void CleanupCandidate_AgePropertyWorks()
	{
		// Arrange
		var candidate = new TempDirectoryTracker.CleanupCandidate
		{
			FullPath = @"C:\Temp\TestDir",
			RootName = "SecureServerBackup",
			LastModified = DateTime.UtcNow.AddHours(-24),
			SizeBytes = 1024,
			FileCount = 10,
			DirectoryCount = 2
		};

		// Act
		var age = candidate.Age;

		// Assert - Should be approximately 24 hours
		Assert.True(age.TotalHours >= 23 && age.TotalHours <= 25, 
			$"Age {age.TotalHours} hours not close to 24");
	}
}
