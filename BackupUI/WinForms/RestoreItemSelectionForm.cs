using SecureServerBackup.Enums;
using SecureServerBackup.Helpers;
using SecureServerBackup.Models;
using SecureServerBackup.Services;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SecureServerBackup.WinForms
{
	internal sealed partial class RestoreItemSelectionForm : Form
	{

		private static bool IsInDesignMode => LicenseManager.UsageMode == LicenseUsageMode.Designtime;
		private List<string> allItems = new List<string>();
		private CancellationTokenSource? _loadingCancellationTokenSource;

		public RestoreItemSelectionForm() : this(CreateDesignTimeBackup(), CreateDesignTimeRestorePoint(), new List<BackupFileEntry>())
		{
			System.Diagnostics.Debug.WriteLine("RestoreImageSelectionForm initialized CreateDesignTimeRestorePoint(), [@\"Users\\\\Admin\\\\Documents\", @\"Users\\\\Admin\\\\Desktop\\\\Report.txt\"])");
		}

		public RestoreItemSelectionForm(AvailableBackupInfo backup, RestorePoint restorePoint, List<BackupFileEntry> items) //, IReadOnlyList<string> items)
		{
			System.Diagnostics.Debug.WriteLine("RestoreImageSelectionForm initialized AvailableBackupInfo, RestorePoint, IReadOnlyList<string>");
			ArgumentNullException.ThrowIfNull(backup);
			ArgumentNullException.ThrowIfNull(restorePoint);

			Backup = backup;
			RestorePoint = restorePoint;
			allItems = items.Select(entry => entry.RelativePath ?? string.Empty).ToList();
			InitializeComponent();
			summaryLabel!.Text = $"Restore point: {restorePoint.DisplayName}{Environment.NewLine}Source: {restorePoint.FilePath}";
			helpLabel!.Text = "Select one or more files or folders to restore, then click Next.";

			// Hook Shown event instead of Load - fires AFTER form is fully rendered
			this.Shown += RestoreItemSelectionForm_Shown;
			this.FormClosing += RestoreItemSelectionForm_FormClosing;

			nextButton!.Enabled = itemsListBox!.Items.Count > 0;
		}

		private void RestoreItemSelectionForm_FormClosing(object? sender, FormClosingEventArgs e)
		{
			_loadingCancellationTokenSource?.Cancel();
			_loadingCancellationTokenSource?.Dispose();
		}

		private async void RestoreItemSelectionForm_Shown(object? sender, EventArgs e)
		{
			// Unhook to prevent multiple calls
			this.Shown -= RestoreItemSelectionForm_Shown;

			if (pnlLoading is null)
			{
				return;
			}

			System.Diagnostics.Debug.WriteLine($"RestoreItemSelectionForm_Shown: Starting for {RestorePoint.DisplayName}");

			// Ensure loading panel is visible and styled
			pnlLoading.Visible = true;
			pnlLoading.BringToFront();
			pbLoading!.Style = ProgressBarStyle.Marquee;
			pbLoading.MarqueeAnimationSpeed = 30;
			txtLoadingStatus!.Text = "Loading backup contents…";
			nextButton!.Enabled = false;

			try
			{
				// Allow UI to render the loading panel
				await Task.Delay(100);

				System.Diagnostics.Debug.WriteLine($"RestoreItemSelectionForm_Shown: Starting GetBackupItemsForRestorePointWithProgress for {RestorePoint.FilePath}");

				// Create a new cancellation token source for this load operation
				_loadingCancellationTokenSource = new CancellationTokenSource();

				// Load items from the archive
				var items = await Task.Run(() =>
					RestoreWorkflowHelper.ListArchiveContentsAsync(
						RestorePoint.FilePath,
						RestorePoint.ImageIndex,
						_loadingCancellationTokenSource.Token),
					_loadingCancellationTokenSource.Token);

				// Update UI with loaded items
				itemsListBox!.BeginUpdate();
				itemsListBox.Items.Clear();
				allItems.Clear();

				foreach (var item in items)
				{
					var displayPath = item.RelativePath ?? string.Empty;
					allItems.Add(displayPath);
					itemsListBox.Items.Add(displayPath);
				}

				itemsListBox.EndUpdate();

				System.Diagnostics.Debug.WriteLine($"RestoreItemSelectionForm_Shown: Loaded {itemsListBox.Items.Count} items");
			}
			catch (OperationCanceledException)
			{
				System.Diagnostics.Debug.WriteLine($"RestoreItemSelectionForm_Shown: Operation cancelled");
				pnlLoading.Visible = false;
				DialogResult = DialogResult.Cancel;
				Close();
				return;
			}
			catch (Exception ex)
			{
				System.Diagnostics.Debug.WriteLine($"RestoreItemSelectionForm_Shown: Exception: {ex.Message}");
				pnlLoading.Visible = false;
				MessageBox.Show(this, $"Failed to load backup contents: {ex.Message}", "Load Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
				DialogResult = DialogResult.Cancel;
				Close();
				return;
			}

			// Hide loading panel
			pnlLoading.Visible = false;
			nextButton!.Enabled = itemsListBox!.Items.Count > 0;

			System.Diagnostics.Debug.WriteLine($"RestoreItemSelectionForm_Shown: Final state - itemsListBox.Items.Count={itemsListBox.Items.Count}");

			if (itemsListBox.Items.Count == 0)
			{
				MessageBox.Show(this, "No selectable files or folders were found for the selected restore point.", "Restore Items Unavailable", MessageBoxButtons.OK, MessageBoxIcon.Warning);
				DialogResult = DialogResult.Cancel;
				Close();
			}
		}

		public AvailableBackupInfo Backup { get; }

		public RestorePoint RestorePoint { get; }

		public IReadOnlyList<string> SelectedItems { get; private set; } = Array.Empty<string>();

		private void ConfirmSelection()
		{
			List<string> selectedItems = itemsListBox!.SelectedItems.Cast<object>()
				.Select(item => item?.ToString() ?? string.Empty)
				.Where(item => !string.IsNullOrWhiteSpace(item))
				.ToList();

			if (selectedItems.Count == 0)
			{
				CustomDialogService.ShowWarning(this, "Please select at least one file or folder to continue.", "Restore Items Required");
				return;
			}

			SelectedItems = selectedItems;
			DialogResult = DialogResult.OK;
			Close();
		}

		private static AvailableBackupInfo CreateDesignTimeBackup()
		{
			return new AvailableBackupInfo
			{
				BackupName = "Sample Backup",
				BackupType = "Full",
				BackupPath = @"D:\Backups\Sample.ssb"
			};
		}

		private static RestorePoint CreateDesignTimeRestorePoint()
		{
			return new RestorePoint
			{
				DisplayName = "2026-08-15 10:30 (Full)",
				BackupType = "Full",
				FilePath = @"D:\Backups\Sample.ssb",
				Timestamp = new DateTime(2026, 8, 15, 10, 30, 0)
			};
		}

		private void NextButton_Click(object? sender, EventArgs e)
		{
			ConfirmSelection();
		}
	}
}
