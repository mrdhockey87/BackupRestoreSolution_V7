using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using SecureServerBackup.Enums;
using SecureServerBackup.Helpers;
using SecureServerBackup.Models;
using SecureServerBackup.Services;
using SecureServerBackupCommon;

namespace SecureServerBackup.WinForms
{
	internal sealed partial class ServiceManagementForm : Form
	{
		private static bool IsInDesignMode => LicenseManager.UsageMode == LicenseUsageMode.Designtime;
		private readonly BackupServiceManager serviceManager = new();

		public ServiceManagementForm()
		{
			InitializeComponent();
			uiVersionValueLabel.Text = VersionClass.GetAssemblyVersion();

			if (IsInDesignMode)
			{
				LoadDesignTimeStatus();
			}
			else
			{
				// Keep all action buttons disabled until the async refresh determines actual state.
				SetLoadingState();
				Load += ServiceManagementForm_Load;
			}
		}

		private async void ServiceManagementForm_Load(object? sender, EventArgs e)
		{
			await RefreshStatusAsync();
		}

		private async void RefreshStatusButton_Click(object? sender, EventArgs e)
		{
			await RefreshStatusAsync();
		}

		private async void AbortRetriesButton_Click(object? sender, EventArgs e)
		{
			await AbortFailedRetriesAsync();
		}

		private async void StartButton_Click(object? sender, EventArgs e)
		{
			await StartServiceAsync();
		}

		private async void StopButton_Click(object? sender, EventArgs e)
		{
			await StopServiceAsync();
		}

		private async void RestartButton_Click(object? sender, EventArgs e)
		{
			await RestartServiceAsync();
		}

		private async void InstallButton_Click(object? sender, EventArgs e)
		{
			await InstallServiceAsync();
		}

		private async void UninstallButton_Click(object? sender, EventArgs e)
		{
			await UninstallServiceAsync();
		}

		private void SetLoadingState()
		{
			installedValueLabel.Text = "Checking…";
			statusValueLabel.Text = "Checking…";
			serviceVersionValueLabel.Text = "Checking…";
			versionWarningLabel.Visible = false;
			startButton.Enabled = false;
			stopButton.Enabled = false;
			restartButton.Enabled = false;
			installButton.Enabled = false;
			uninstallButton.Enabled = false;
		}

		private void LoadDesignTimeStatus()
		{
			installedValueLabel.Text = "Yes";
			statusValueLabel.Text = "Running";
			serviceVersionValueLabel.Text = VersionClass.GetAssemblyVersion();
			versionWarningLabel.Text = string.Empty;
			versionWarningLabel.Visible = false;
			startButton.Enabled = false;
			stopButton.Enabled = true;
			restartButton.Enabled = true;
			installButton.Enabled = false;
			uninstallButton.Enabled = true;
		}

		private async Task RefreshStatusAsync()
		{
			// Check if running in Windows PE - service not applicable
			if (EnvironmentHelper.IsRunningInWindowsPE())
			{
				installedValueLabel.Text = "N/A";
				statusValueLabel.Text = "Not Applicable";
				serviceVersionValueLabel.Text = "N/A (PE mode)";
				versionWarningLabel.Text = "Service not required in Windows PE - restore-only mode";
				versionWarningLabel.ForeColor = Color.Blue;
				versionWarningLabel.Visible = true;
				startButton.Enabled = false;
				stopButton.Enabled = false;
				restartButton.Enabled = false;
				installButton.Enabled = false;
				uninstallButton.Enabled = false;
				return;
			}

			SetLoadingState();
			try
			{
				bool isInstalled = await serviceManager.IsServiceInstalledAsync();
				installedValueLabel.Text = isInstalled ? "Yes" : "No";

				if (!isInstalled)
				{
					statusValueLabel.Text = "Not Installed";
					serviceVersionValueLabel.Text = "N/A (not installed)";
					versionWarningLabel.Visible = false;
					startButton.Enabled = false;
					stopButton.Enabled = false;
					restartButton.Enabled = false;
					installButton.Enabled = true;
					uninstallButton.Enabled = false;
					return;
				}

				ServiceControllerStatus? status = await serviceManager.GetServiceStatusAsync();
				statusValueLabel.Text = status.HasValue ? FormatServiceStatus(status.Value) : "Unknown";
				startButton.Enabled = status != ServiceControllerStatus.Running;
				stopButton.Enabled = status == ServiceControllerStatus.Running;
				restartButton.Enabled = status == ServiceControllerStatus.Running;
				installButton.Enabled = false;
				uninstallButton.Enabled = true;

				if (status == ServiceControllerStatus.Running)
				{
					await CheckServiceVersionAsync();
				}
				else if (status == ServiceControllerStatus.Stopped)
				{
					// Service is stopped but installed - user can start it
					serviceVersionValueLabel.Text = "N/A (stopped)";
					versionWarningLabel.Text = "Click Start to run the service";
					versionWarningLabel.ForeColor = Color.DarkOrange;
					versionWarningLabel.Visible = true;
				}
				else
				{
					// Service is in some other state (paused, pending, etc.)
					serviceVersionValueLabel.Text = "N/A (not ready)";
					versionWarningLabel.Text = $"Service is {FormatServiceStatus(status ?? ServiceControllerStatus.Stopped)}";
					versionWarningLabel.ForeColor = Color.DarkOrange;
					versionWarningLabel.Visible = true;
				}
			}
			catch (Exception ex)
			{
				CustomDialogService.ShowError(this, $"Failed to refresh status: {ex.Message}", "Error");
			}
		}

		private async Task StartServiceAsync()
		{
			bool success = await serviceManager.StartServiceAsync();
			CustomDialogService.Show(this, success ? "Service started successfully." : "Failed to start service.",
				success ? "Success" : "Error",
				DialogButtons.OK,
				success ? DialogIcon.Information : DialogIcon.Error);
			await RefreshStatusAsync();
		}

		private async Task StopServiceAsync()
		{
			bool success = await serviceManager.StopServiceAsync();
			CustomDialogService.Show(this, success ? "Service stopped successfully." : "Failed to stop service.",
				success ? "Success" : "Error",
				DialogButtons.OK,
				success ? DialogIcon.Information : DialogIcon.Error);
			await RefreshStatusAsync();
		}

		private async Task RestartServiceAsync()
		{
			bool success = await serviceManager.RestartServiceAsync();
			CustomDialogService.Show(this, success ? "Service restarted successfully." : "Failed to restart service.",
				success ? "Success" : "Error",
				DialogButtons.OK,
				success ? DialogIcon.Information : DialogIcon.Error);
			await RefreshStatusAsync();
		}

		private async Task InstallServiceAsync()
		{
			if (!IsRunningAsAdministrator())
			{
				CustomDialogService.ShowError(this, "Application is not running elevated. Please restart Secure Server Backup as Administrator.", "Administrator Required");
				return;
			}

			string? servicePath = ServiceInstaller.GetServiceExecutablePath();
			if (string.IsNullOrWhiteSpace(servicePath) || !File.Exists(servicePath))
			{
				CustomDialogService.ShowError(this, $"Service executable not found in: {AppDomain.CurrentDomain.BaseDirectory}", "Error");
				return;
			}

			using var progressForm = new ServiceInstallationProgressForm();
			Util.Util.CenterForm(progressForm, this);
			progressForm.Show(this);
			progressForm.UpdateStatus("Installing service...");

			try
			{
				var (installSuccess, installMessage) = await serviceManager.InstallServiceAsync(servicePath);
				if (!installSuccess)
				{
					progressForm.Close();
					CustomDialogService.ShowError(this, $"Failed to install service.\n\n{installMessage}", "Error");
					return;
				}

				progressForm.UpdateStatus("Service installed successfully. Starting service...");
				await Task.Delay(1000);

				bool startSuccess = await serviceManager.StartServiceAsync();
				progressForm.UpdateStatus(startSuccess ? "Service started successfully!" : "Failed to start service automatically.");
				await Task.Delay(1500);

				progressForm.Close();

				string message = startSuccess
					? "Service installed and started successfully!"
					: "Service installed successfully, but failed to start automatically.";

				if (!string.IsNullOrWhiteSpace(installMessage) && !installMessage.Equals("Service installed successfully.", StringComparison.OrdinalIgnoreCase))
				{
					message = $"{message}\n\n{installMessage}";
				}

				CustomDialogService.Show(this, message,
					startSuccess ? "Success" : "Partial Success",
					DialogButtons.OK,
					startSuccess ? DialogIcon.Success : DialogIcon.Warning);
				await RefreshStatusAsync();
			}
			catch (Exception ex)
			{
				progressForm.Close();
				CustomDialogService.ShowError(this, $"An error occurred during installation: {ex.Message}", "Error");
			}
		}

		private async Task UninstallServiceAsync()
		{
			if (!IsRunningAsAdministrator())
			{
				CustomDialogService.ShowError(this, "Application is not running elevated. Please restart Secure Server Backup as Administrator.", "Administrator Required");
				return;
			}

			if (CustomDialogService.ShowQuestion(this, "Are you sure you want to uninstall the service?", "Confirm Uninstall") != CustomDialogResult.Yes)
			{
				return;
			}

			var (success, message) = await serviceManager.UninstallServiceAsync();
			CustomDialogService.Show(this, message,
				success ? "Success" : "Error",
				DialogButtons.OK,
				success ? DialogIcon.Success : DialogIcon.Error);
			await RefreshStatusAsync();
		}

		private async Task AbortFailedRetriesAsync()
		{
			try
			{
				if (CustomDialogService.ShowQuestion(this,
					"This will cancel all pending retry attempts for failed backups.\n\nFailed jobs will be rescheduled for their next normal run time.\n\nDo you want to continue?",
					"Abort Failed Retries") != CustomDialogResult.Yes)
				{
					return;
				}

				string jobsFilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SecureServerBackupService", "jobs.json");
				if (!File.Exists(jobsFilePath))
				{
					CustomDialogService.ShowInfo(this, "No backup jobs found.", "Information");
					return;
				}

				string json = await File.ReadAllTextAsync(jobsFilePath);
				var jobs = JsonSerializer.Deserialize<System.Collections.Generic.List<BackupJob>>(json);
				if (jobs == null || jobs.Count == 0)
				{
					CustomDialogService.ShowInfo(this, "No backup jobs found.", "Information");
					return;
				}

				int abortedCount = 0;
				DateTime now = DateTime.Now;
				foreach (BackupJob job in jobs)
				{
					if (job.Schedule?.NextRunTime == null)
					{
						continue;
					}

					TimeSpan timeUntilRun = job.Schedule.NextRunTime.Value - now;
					bool isInRetryMode = job.Schedule.NextRunTime.Value < now || timeUntilRun.TotalMinutes <= 20;
					if (!isInRetryMode)
					{
						continue;
					}

					RecalculateNextRunTime(job);
					abortedCount++;
				}

				if (abortedCount == 0)
				{
					CustomDialogService.ShowInfo(this, "No jobs found in retry mode.\n\nAll jobs are already scheduled for their normal run times.", "Information");
					return;
				}

				json = JsonSerializer.Serialize(jobs, new JsonSerializerOptions { WriteIndented = true });
				await File.WriteAllTextAsync(jobsFilePath, json);

				if (CustomDialogService.ShowQuestion(this,
					$"Aborted retry attempts for {abortedCount} job(s).\n\nJobs have been rescheduled for their next normal run time.\n\nDo you want to restart the service now to immediately stop all retries?",
					"Success - Restart Service?") == CustomDialogResult.Yes)
				{
					bool stopped = await serviceManager.StopServiceAsync();
					if (stopped)
					{
						await Task.Delay(2000);
						bool started = await serviceManager.StartServiceAsync();
						CustomDialogService.Show(started ? "Service restarted successfully.\nAll retries have been stopped." : "Service stopped but failed to restart.\nPlease start it manually.",
							started ? "Service Restarted" : "Restart Failed",
							DialogButtons.OK,
							started ? DialogIcon.Success : DialogIcon.Warning);
					}
					else
					{
						CustomDialogService.ShowWarning(this, "Failed to stop service. Changes saved but may take effect on next service restart.", "Restart Failed");
					}
				}

				await RefreshStatusAsync();
			}
			catch (Exception ex)
			{
				CustomDialogService.ShowError(this, $"Failed to abort retries: {ex.Message}", "Error");
			}
		}

		private static void RecalculateNextRunTime(BackupJob job)
		{
			if (job.Schedule == null)
			{
				return;
			}

			DateTime now = DateTime.Now;
			DateTime scheduledTime = now.Date.Add(job.Schedule.Time);
			switch (job.Schedule.Frequency)
			{
				case ScheduleFrequency.Daily:
					job.Schedule.NextRunTime = scheduledTime > now ? scheduledTime : scheduledTime.AddDays(1);
					break;
				case ScheduleFrequency.Weekly:
					DateTime nextRun = scheduledTime > now ? scheduledTime : scheduledTime.AddDays(1);
					while (!job.Schedule.DaysOfWeek.Contains(nextRun.DayOfWeek))
					{
						nextRun = nextRun.AddDays(1);
					}
					job.Schedule.NextRunTime = nextRun;
					break;
				case ScheduleFrequency.Monthly:
					DateTime nextMonth = new(now.Year, now.Month, job.Schedule.DayOfMonth, job.Schedule.Time.Hours, job.Schedule.Time.Minutes, 0);
					if (nextMonth <= now)
					{
						nextMonth = nextMonth.AddMonths(1);
					}
					job.Schedule.NextRunTime = nextMonth;
					break;
				case ScheduleFrequency.Once:
					job.Schedule.NextRunTime = null;
					job.Schedule.Enabled = false;
					break;
			}
		}

		private static bool IsRunningAsAdministrator()
		{
			try
			{
				using WindowsIdentity identity = WindowsIdentity.GetCurrent();
				WindowsPrincipal principal = new(identity);
				return principal.IsInRole(WindowsBuiltInRole.Administrator);
			}
			catch
			{
				return false;
			}
		}

		private static string FormatServiceStatus(ServiceControllerStatus status)
		{
			return status switch
			{
				ServiceControllerStatus.Running => "Running",
				ServiceControllerStatus.Stopped => "Stopped",
				ServiceControllerStatus.Paused => "Paused",
				ServiceControllerStatus.StartPending => "Start Pending",
				ServiceControllerStatus.StopPending => "Stop Pending",
				ServiceControllerStatus.ContinuePending => "Continue Pending",
				ServiceControllerStatus.PausePending => "Pause Pending",
				_ => status.ToString()
			};
		}

		private async Task CheckServiceVersionAsync()
		{
			try
			{
				var serviceClient = new BackupServiceClient();
				Task<string?> versionTask = serviceClient.GetServiceVersionAsync();
				Task completedTask = await Task.WhenAny(versionTask, Task.Delay(3000));
				string? serviceVersion = completedTask == versionTask ? await versionTask : null;

				if (!string.IsNullOrWhiteSpace(serviceVersion))
				{
					serviceVersionValueLabel.Text = serviceVersion;
					string uiVersion = VersionClass.GetAssemblyVersion();
					if (!string.Equals(serviceVersion, uiVersion, StringComparison.Ordinal))
					{
						versionWarningLabel.Text = "VERSION MISMATCH";
						versionWarningLabel.ForeColor = Color.DarkRed;
						versionWarningLabel.Visible = true;
					}
					else
					{
						versionWarningLabel.Visible = false;
					}
				}
				else
				{
					serviceVersionValueLabel.Text = "Unknown (old version)";
					versionWarningLabel.Text = "Reinstall Required";
					versionWarningLabel.ForeColor = Color.DarkOrange;
					versionWarningLabel.Visible = true;
				}
			}
			catch
			{
				serviceVersionValueLabel.Text = "Unknown (check failed)";
				versionWarningLabel.Text = "Check Failed";
				versionWarningLabel.ForeColor = Color.DarkOrange;
				versionWarningLabel.Visible = true;
			}
		}
	}
}
