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
				if (!await CheckBackupServiceAsync(owner))
				{
					return false;
				}
			}
			catch (Exception ex)
			{
				BackupLogger.LogError(job.Name, $"Error checking backup service before starting backup: {ex.Message}");
				CustomDialogService.ShowError(owner, $"Error checking backup service: {ex.Message}", "Service Check Error");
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

					Form? progressOwner = owner.Parent?.FindForm();
					Form trueOwner = progressOwner ?? owner;
					Form progressForm = new BackupProgressForm(trueOwner, job.Id, job.Name)
					{
						Owner = trueOwner
					};
					Util.Util.CenterForm(progressForm, trueOwner);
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

		public static async Task<bool> CheckBackupServiceAsync(Form owner)
		{
			try
			{
				CheckBackupServiceHelper cbsh = new(owner);
				bool serviceOk = await cbsh.CheckBackupServiceAsync();
				if (!serviceOk)
				{
					BackupLogger.LogWarning("System", "Secure Server Backup Service is not running or did not start successfully.");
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
