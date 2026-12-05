using SecureServerBackupService;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.ServiceProcess;

try
{
	// Set Normal process priority to prevent Efficiency mode
	// Only backup operations should run at lower priority (BelowNormal)
	try
	{
		Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.Normal;
	}
	catch (Exception prioEx)
	{
		System.Diagnostics.Debug.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Warning: Failed to set priority: Startup ERROR: " +
								 $"{prioEx.Message}{Environment.NewLine}Stack: {prioEx.StackTrace}");
	}

	// Set service description with current version
	try
	{
		SetServiceDescription();
	}
	catch (Exception ex)
	{
		System.Diagnostics.Debug.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}]  Failed to set Service description ERROR: " +
								 $"{ex.Message}{Environment.NewLine}Stack: {ex.StackTrace}");
	}

	var builder = Host.CreateApplicationBuilder(args);
	builder.Services.AddWindowsService(options =>
	{
		options.ServiceName = "SecureServerBackupService";
	});

	var communicationInstance = new BackupServiceCommunication();
	builder.Services.AddSingleton(communicationInstance);
	builder.Services.AddHostedService(sp => communicationInstance);

	builder.Services.AddHostedService<BackupSchedulerService>();
	builder.Services.AddSingleton<JobManager>();
	builder.Services.AddSingleton<BackupExecutor>();
	builder.Services.AddSingleton<BackupProgressTracker>();

	var host = builder.Build();
	
	await host.RunAsync();
}
catch (Exception ex)
{
	System.Diagnostics.Debug.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Startup ERROR: " +
							 $"{ex.Message}{Environment.NewLine}Stack: {ex.StackTrace}");

	throw;
}

static void SetServiceDescription()
{
	try
	{
		// Get version from assembly
		var assembly = Assembly.GetExecutingAssembly();
		var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
				   ?? assembly.GetName().Version?.ToString()
				   ?? "Unknown";
		
		// Strip Git commit hash if present
		int plusIndex = version.IndexOf('+');
		if (plusIndex > 0)
		{
			version = version.Substring(0, plusIndex);
		}
		
		// Set service description
		using (var sc = new ServiceController("SecureServerBackupService"))
		{
			// Use WMI to set description
			var wmiPath = $"Win32_Service.Name='SecureServerBackupService'";
			using (var service = new System.Management.ManagementObject(wmiPath))
			{
				service.Get();
				var description = $"Secure Server Backup Service for Secure Server Backup Application (Version {version})";
				service["Description"] = description;
				service.Put();
			}
		}
	}
	catch (Exception ex)
	{

		System.Diagnostics.Debug.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] NON Critical Startup ERROR: " +
								 $"{ex.Message}{Environment.NewLine}Stack: {ex.StackTrace}");
		// Ignore errors - not critical
	}
}


