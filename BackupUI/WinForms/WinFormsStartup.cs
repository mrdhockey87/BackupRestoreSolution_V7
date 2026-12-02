using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

using SecureServerBackup.Services;
using SecureServerBackupCommon;

namespace SecureServerBackup.WinForms
{
	internal static class WinFormsStartup
	{
		private const string MutexName = "SecureServerBackup_SingleInstance_Mutex";
		private const int SW_RESTORE = 9;

		private static Mutex? singleInstanceMutex;

		[DllImport("user32.dll")]
		private static extern bool SetForegroundWindow(IntPtr hWnd);

		[DllImport("user32.dll")]
		private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

		[DllImport("user32.dll")]
		private static extern bool IsIconic(IntPtr hWnd);
				
		public static void Run()
		{
			if (!TryAcquireSingleInstance())
			{
				return;
			}

			Application.ApplicationExit += (_, _) =>
			{
				// No blocking cleanup on exit - MainForm.OnFormClosing handles fire-and-forget cleanup
				ReleaseSingleInstance();
			};

			try
			{
				SetNormalPriority();
				WinFormsThemeManager.Initialize();

				if (!EnsureAdministrator())
				{
					return;
				}

				var splash = new SplashScreenForm();
				WinFormsThemeManager.ApplyTheme(splash);

				var appContext = new ApplicationContext(splash);

				// 3. Attach the initialization step, passing BOTH the form and the context
				splash.Shown += async (s, e) => await InitializeApplicationAsync(splash, appContext);

				// 4. Start EXACTLY ONE message loop. This will run until the appContext tells it to stop.
				Application.Run(appContext);
			}
			catch (Exception ex)
			{
				CustomDialogService.ShowError(
					$"Error during application startup: {ex.Message}",
					"Startup Error");
			}
			finally
			{
				ReleaseSingleInstance();
			}
		}
		private static async Task InitializeApplicationAsync(SplashScreenForm splash, ApplicationContext context)
		{
			try
			{
				splash.UpdateStatus("Checking components...");
				await Task.Delay(150);

				splash.UpdateStatus("Verifying SecureServerBackupEngine.dll...");
				CheckBackupEngineDll();
				await Task.Delay(150);

				splash.UpdateStatus("Initializing services...");
				NotificationService.Initialize();
				await Task.Delay(150);

				splash.UpdateStatus("Loading main window...");

				var mainForm = new MainForm();
				WinFormsThemeManager.ApplyTheme(mainForm);
				await Task.Delay(150);

				splash.UpdateStatus("Ready!");
				await Task.Delay(100);

				splash.Hide();
				context.MainForm = mainForm;
				mainForm.Show();
				splash.Close();

				// Fire-and-forget cleanup of orphaned temp files after main window is visible
				// This runs on thread pool thread and doesn't block UI
				_ = CleanupTempFilesInBackgroundAsync();
			}
			catch (Exception ex)
			{
				CustomDialogService.ShowError(
					$"Initialization failed: {ex.Message}",
					"Startup Error");
			}
			finally
			{
				if (!splash.IsDisposed)
				{
					splash.Close();
				}
			}
		}

		/// <summary>
		/// Fire-and-forget async cleanup of orphaned temp directories.
		/// Runs on thread pool thread to avoid blocking UI.
		/// </summary>
		private static async Task CleanupTempFilesInBackgroundAsync()
		{
			try
			{
				// Let app fully initialize and UI render
				await Task.Delay(500);

				// Run cleanup on thread pool thread
				await TempFileCleanupManager.CleanupOrphanedDirectoriesAsync();
			}
			catch (Exception ex)
			{
				BackupLogger.LogWarning("[WinFormsStartup]", "Background cleanup failed", ex.Message);
			}
		}

		private static bool TryAcquireSingleInstance()
		{
			singleInstanceMutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
			if (createdNew)
			{
				return true;
			}

			ActivateExistingInstance();
			singleInstanceMutex.Dispose();
			singleInstanceMutex = null;
			return false;
		}

		private static void ReleaseSingleInstance()
		{
			if (singleInstanceMutex == null)
			{
				return;
			}

			try
			{
				singleInstanceMutex.ReleaseMutex();
			}
			catch (ApplicationException)
			{
			}
			finally
			{
				singleInstanceMutex.Dispose();
				singleInstanceMutex = null;
			}
		}

		private static void ActivateExistingInstance()
		{
			try
			{
				string? exeName = Path.GetFileNameWithoutExtension(Process.GetCurrentProcess().MainModule?.FileName);
				if (string.IsNullOrEmpty(exeName))
				{
					return;
				}

				foreach (Process proc in Process.GetProcessesByName(exeName))
				{
					if (proc.Id == Environment.ProcessId)
					{
						continue;
					}

					IntPtr hWnd = proc.MainWindowHandle;
					if (hWnd == IntPtr.Zero)
					{
						continue;
					}

					if (IsIconic(hWnd))
					{
						ShowWindow(hWnd, SW_RESTORE);
					}

					SetForegroundWindow(hWnd);
					break;
				}
			}
			catch (Exception ex)
			{
				Debug.WriteLine($"[WinFormsStartup.ActivateExistingInstance] {ex.Message}");
			}
		}

		private static void SetNormalPriority()
		{
			try
			{
				Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.Normal;
				Debug.WriteLine("[WinFormsStartup] Process priority set to Normal");
			}
			catch (Exception ex)
			{
				Debug.WriteLine($"[WinFormsStartup] Warning: Failed to set process priority: {ex.Message}");
			}
		}

		private static bool EnsureAdministrator()
		{
			if (IsRunningAsAdministrator())
			{
				return true;
			}

			try
			{
				var processInfo = new ProcessStartInfo
				{
					UseShellExecute = true,
					WorkingDirectory = Environment.CurrentDirectory,
					FileName = Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty,
					Verb = "runas"
				};

				ReleaseSingleInstance();
				Process.Start(processInfo);
			}
			catch (Exception)
			{
				CustomDialogService.ShowWarning(
					"This application requires administrator privileges to access backup services, VSS snapshots, and Hyper-V.\n\nPlease run as Administrator.",
					"Administrator Rights Required");
			}

			return false;
		}

		private static void CheckBackupEngineDll()
		{
			var dllPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SecureServerBackupEngine.dll");
			if (!File.Exists(dllPath))
			{
				throw new FileNotFoundException(
					$"SecureServerBackupEngine.dll was not found. Expected location: {dllPath}",
					dllPath);
			}
		}

		private static bool IsRunningAsAdministrator()
		{
			try
			{
				var identity = WindowsIdentity.GetCurrent();
				var principal = new WindowsPrincipal(identity);
				return principal.IsInRole(WindowsBuiltInRole.Administrator);
			}
			catch
			{
				return false;
			}
		}
	}
}
