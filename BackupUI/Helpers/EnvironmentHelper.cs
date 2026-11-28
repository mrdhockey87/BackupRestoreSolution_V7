using System;

namespace SecureServerBackup.Helpers
{
	public static class EnvironmentHelper
	{
		public static bool IsRunningInWindowsPE()
		{
			try
			{
				// PE sets the PEEnv environment variable
				string? peEnv = Environment.GetEnvironmentVariable("PEEnv");
				if (!string.IsNullOrEmpty(peEnv))
				{
					return true;
				}

				// Alternative: PE uses X: drive by default for Windows directory
				string? winDir = Environment.GetEnvironmentVariable("WINDIR");
				if (!string.IsNullOrEmpty(winDir) && 
					winDir.StartsWith("X:\\", StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}

				return false;
			}
			catch
			{
				return false;
			}
		}
	}
}
