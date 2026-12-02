using System;
using System.Collections.Generic;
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
}
