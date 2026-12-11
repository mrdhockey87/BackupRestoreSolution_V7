using System;
using System.Diagnostics;
using System.ServiceProcess;
using System.Threading.Tasks;

namespace SecureServerBackup.Services
{
    public class BackupServiceManager
    {
        private const string ServiceName = "SecureServerBackupService";
        private const string ServiceDisplayName = "Secure Server Backup Service";
        private const string ServiceDescription = "Secure Server Backup Service for Secure Server Backup Application. Manages encrypted and unencrypted backups and restores for server infrastructure.";

        public async Task<bool> IsServiceInstalledAsync()
        {
            return await Task.Run(() =>
            {
                try
                {
                    using var sc = new ServiceController(ServiceName);
                    var status = sc.Status;
                    return true;
                }
                catch
                {
                    return false;
                }
            });
        }

        public async Task<ServiceControllerStatus?> GetServiceStatusAsync()
        {
            return await Task.Run<ServiceControllerStatus?>(() =>
            {
                try
                {
                    using var sc = new ServiceController(ServiceName);
                    sc.Refresh();
                    return sc.Status;
                }
                catch
                {
                    return null;
                }
            });
        }

        public async Task<bool> StartServiceAsync()
        {
            return await Task.Run(() =>
            {
                try
                {
                    using var sc = new ServiceController(ServiceName);
                    if (sc.Status != ServiceControllerStatus.Running)
                    {
                        sc.Start();
                        sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                    }
                    return true;
                }
                catch
                {
                    return false;
                }
            });
        }

        public async Task<bool> StopServiceAsync()
        {
            return await Task.Run(() =>
            {
                try
                {
                    using var sc = new ServiceController(ServiceName);
                    if (sc.Status != ServiceControllerStatus.Stopped)
                    {
                        sc.Stop();
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
                    }
                    return true;
                }
                catch
                {
                    return false;
                }
            });
        }

        public async Task<bool> RestartServiceAsync()
        {
            return await Task.Run(async () =>
            {
                if (await StopServiceAsync())
                {
                    await Task.Delay(2000);
                    return await StartServiceAsync();
                }
                return false;
            });
        }

        public async Task<(bool success, string message)> InstallServiceAsync(string executablePath)
        {
            return await Task.Run(() =>
            {
                try
                {
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = "sc.exe",
                        Arguments = $"create {ServiceName} binPath= \"{executablePath}\" start= auto DisplayName= \"{ServiceDisplayName}\"",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };

                    using var process = Process.Start(startInfo);
                    if (process == null)
                    {
                        return (false, "Failed to start sc.exe process.");
                    }

                    string output = process.StandardOutput.ReadToEnd();
                    string error = process.StandardError.ReadToEnd();
                    process.WaitForExit();

                    if (process.ExitCode != 0)
                    {
                        return (false, $"sc.exe create failed (ExitCode {process.ExitCode}).\n{output}\n{error}".Trim());
                    }

                    var descInfo = new ProcessStartInfo
                    {
                        FileName = "sc.exe",
                        Arguments = $"description {ServiceName} \"{ServiceDescription}\"",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };

                    using var descProcess = Process.Start(descInfo);
                    if (descProcess == null)
                    {
                        return (true, "Service installed successfully, but failed to update description.");
                    }

                    string descOutput = descProcess.StandardOutput.ReadToEnd();
                    string descError = descProcess.StandardError.ReadToEnd();
                    descProcess.WaitForExit();

                    if (descProcess.ExitCode != 0)
                    {
                        return (true, $"Service installed successfully, but description update failed (ExitCode {descProcess.ExitCode}).\n{descOutput}\n{descError}".Trim());
                    }

                    return (true, "Service installed successfully.");
                }
                catch (Exception ex)
                {
                    return (false, $"Error installing service: {ex.Message}");
                }
            });
        }

        public async Task<(bool success, string message)> UninstallServiceAsync()
        {
            return await Task.Run(async () =>
            {
                try
                {
                    await StopServiceAsync();

                    var startInfo = new ProcessStartInfo
                    {
                        FileName = "sc.exe",
                        Arguments = $"delete {ServiceName}",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };

                    using var process = Process.Start(startInfo);
                    if (process == null)
                    {
                        return (false, "Failed to start sc.exe process.");
                    }

                    string output = process.StandardOutput.ReadToEnd();
                    string error = process.StandardError.ReadToEnd();
                    process.WaitForExit();

                    if (process.ExitCode != 0)
                    {
                        return (false, $"sc.exe delete failed (ExitCode {process.ExitCode}).\n{output}\n{error}".Trim());
                    }

                    return (true, "Service uninstalled successfully.");
                }
                catch (Exception ex)
                {
                    return (false, $"Error uninstalling service: {ex.Message}");
                }
            });
        }
    }
}
