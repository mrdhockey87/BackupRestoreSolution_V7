using SecureServerBackup.WinForms;

using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

using SecureServerBackupCommon;

namespace SecureServerBackup
{
	internal static class Program
	{
		//private static extern void TC_OnShutdown();
		[STAThread]
		private static void Main()
		{
			// Starts the cleanup helper and returns immediately.
			BackupEngineInterop.TC_OnStartup();

			ApplicationConfiguration.Initialize();

			// Runs when the app exits normally. The cleanup keeps going in its own process.
			Application.ApplicationExit += (s, e) => BackupEngineInterop.TC_OnShutdown();

			WinFormsStartup.Run();
		}
	}
}
