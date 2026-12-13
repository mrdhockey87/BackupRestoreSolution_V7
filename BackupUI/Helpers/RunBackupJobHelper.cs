using SecureServerBackup.Enums;
using SecureServerBackup.Services;
using SecureServerBackup.WinForms;

using SecureServerBackupCommon;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SecureServerBackup.Helpers
{
	public static class RunBackupJobHelper
	{
		public static async Task<bool> RunBackupJobAsync(Form owner, BackupJob job)
		{
			if (!CheckBackupService(owner))
			{
				return false;
			}

			CustomDialogResult result = CustomDialogService.ShowQuestion(
				owner,
				$"Run backup job '{job.Name}' now?\n\nThe backup will run in the background service and continue even if you close this window.",
				"Run Backup");

			if (result != CustomDialogResult.Yes)
			{
				return false;
			}

			try
			{
				BackupLogger.LogInfo(job.Name, "User initiated manual backup from the Backup tab (Run Now clicked)");

				var serviceClient = new BackupServiceClient();
				bool success = await serviceClient.RunBackupNowAsync(job.Id);

				if (success)
				{
					BackupLogger.LogInfo(job.Name, "Service accepted backup request - backup is starting");

					var progressForm = new BackupProgressForm(owner, job.Id, job.Name);
					Util.Util.CenterForm(progressForm, owner.Parent?.FindForm());// progressForm.ParentForm);
					progressForm.Show();
					return true;
				}

				BackupLogger.LogError(job.Name, "Failed to communicate with Secure Server Backup Service - backup was not started");

				CustomDialogService.ShowError(
					owner,
					"Failed to start backup. The service may be busy or not responding.\n\nTry again in a few moments, or restart the Secure Server Backup Service from Windows Services.",
					"Service Error");
				return false;
			}
			catch (Exception ex)
			{
				BackupLogger.LogError(job.Name, $"Error starting backup job from the Backup tab: {ex.Message}");

				CustomDialogService.ShowError(
					owner,
					$"Error starting backup job: {ex.Message}",
					"Run Backup Error");
				return false;
			}
		}

		public static bool CheckBackupService(Form owner)
		{
			try
			{
				using var service = new System.ServiceProcess.ServiceController("SecureServerBackupService");

				if (service.Status != System.ServiceProcess.ServiceControllerStatus.Running)
				{
					BackupLogger.LogWarning("System", $"Secure Server Backup Service is not running (Status: {service.Status})");

					CustomDialogResult result = CustomDialogService.ShowQuestion(
						owner,
						$"The Secure Server Backup Service is not running (Status: {service.Status}).\n\nWould you like to start it now?\n\nNote: You may need to run this application as Administrator to start the service.",
						"Service Not Running");

					if (result == CustomDialogResult.Yes)
					{
						try
						{
							BackupLogger.LogInfo("System", "Attempting to start Secure Server Backup Service...");
							service.Start();
							service.WaitForStatus(System.ServiceProcess.ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
							BackupLogger.LogInfo("System", "Secure Server Backup Service started successfully");

							CustomDialogService.ShowInfo(
								owner,
								"Secure Server Backup Service started successfully.",
								"Service Started");

							return true;
						}
						catch (Exception ex)
						{
							BackupLogger.LogError("System", $"Failed to start Secure Server Backup Service: {ex.Message}");

							CustomDialogService.ShowError(
								owner,
								$"Failed to start service: {ex.Message}\n\nPlease start the service manually from Windows Services (services.msc) or run this application as Administrator.",
								"Service Start Failed");

							return false;
						}
					}

					return false;
				}

				return true;
			}
			catch (System.InvalidOperationException)
			{
				BackupLogger.LogError("System", "Secure Server Backup Service is not installed on this system");

				CustomDialogResult result = CustomDialogService.ShowQuestion(owner,
					"The Secure Server Backup Service is not installed on this system.\n\nWould you like to open the Service Management window to install it?",
					"Service Not Installed");

				if (result == CustomDialogResult.Yes)
				{
					try
					{
						using var form = new ServiceManagementForm();
						Util.Util.CenterForm(form, owner);
						form.ShowDialog(owner);
					}
					catch (Exception ex)
					{
						BackupLogger.LogError("System", $"Error opening Service Management Form: {ex.Message}");
						CustomDialogService.ShowError(
							owner,
							$"Error opening Service Management window: {ex.Message}",
							"Error");
					}
				}

				return false;
			}
			catch (Exception ex)
			{
				BackupLogger.LogError("System", $"Error checking Secure Server Backup Service status: {ex.Message}");

				CustomDialogService.ShowError(
					owner,
					$"Error checking service status: {ex.Message}",
					"Service Check Error");

				return false;
			}
		}

	}
}
