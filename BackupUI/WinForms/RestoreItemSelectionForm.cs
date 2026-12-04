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
		private List<BackupFileEntry> allItems = new List<BackupFileEntry>();
		private CancellationTokenSource? _loadingCancellationTokenSource;

		public RestoreItemSelectionForm() : this(CreateDesignTimeBackup(), CreateDesignTimeRestorePoint(), new List<BackupFileEntry>())
		{
			System.Diagnostics.Debug.WriteLine("RestoreImageSelectionForm initialized CreateDesignTimeRestorePoint()");
		}

		public RestoreItemSelectionForm(AvailableBackupInfo backup, RestorePoint restorePoint, List<BackupFileEntry> items)
		{
			System.Diagnostics.Debug.WriteLine("RestoreImageSelectionForm initialized AvailableBackupInfo, RestorePoint, BackupFileEntry list");
			ArgumentNullException.ThrowIfNull(backup);
			ArgumentNullException.ThrowIfNull(restorePoint);

			Backup = backup;
			RestorePoint = restorePoint;
			allItems = items ?? new List<BackupFileEntry>();
			InitializeComponent();
			summaryLabel!.Text = $"Restore point: {restorePoint.DisplayName}{Environment.NewLine}Source: {restorePoint.FilePath}";
			helpLabel!.Text = "Select one or more files or folders to restore, then click Next.";

			// Initialize DataGridView columns
			InitializeDataGridViewColumns();

			// Hook Shown event instead of Load - fires AFTER form is fully rendered
			this.Shown += RestoreItemSelectionForm_Shown;
			this.FormClosing += RestoreItemSelectionForm_FormClosing;

			nextButton!.Enabled = itemsDataGridView!.Rows.Count > 0;
		}

		private void InitializeDataGridViewColumns()
		{
			itemsDataGridView!.Columns.Clear();

			// Add checkbox column
			DataGridViewCheckBoxColumn checkboxColumn = new DataGridViewCheckBoxColumn
			{
				Name = "Selected",
				HeaderText = "Select",
				Width = 60,
				ReadOnly = false
			};
			itemsDataGridView.Columns.Add(checkboxColumn);

			// Add relative path column
			DataGridViewTextBoxColumn pathColumn = new DataGridViewTextBoxColumn
			{
				Name = "RelativePath",
				HeaderText = "File Path",
				ReadOnly = true,
				AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
			};
			itemsDataGridView.Columns.Add(pathColumn);

			// Add size column
			DataGridViewTextBoxColumn sizeColumn = new DataGridViewTextBoxColumn
			{
				Name = "Size",
				HeaderText = "Size",
				ReadOnly = true,
				Width = 100
			};
			itemsDataGridView.Columns.Add(sizeColumn);

			// Add type column (Directory/File)
			DataGridViewTextBoxColumn typeColumn = new DataGridViewTextBoxColumn
			{
				Name = "Type",
				HeaderText = "Type",
				ReadOnly = true,
				Width = 80
			};
			itemsDataGridView.Columns.Add(typeColumn);
		}

		private void RestoreItemSelectionForm_FormClosing(object? sender, FormClosingEventArgs e)
		{
			_loadingCancellationTokenSource?.Cancel();
			_loadingCancellationTokenSource?.Dispose();

			// Cleanup temp files when form closes (abort or complete)
			// Fire and forget - don't wait for cleanup to complete
			var sessionId = Guid.NewGuid().ToString("N");
			//_ = TempFileCleanupManager.CleanupAsync(sessionId);
			// Starts the cleanup helper and returns immediately.
			BackupEngineInterop.TC_OnStartup();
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

			// Keep form on top while loading so MessageBox doesn't hide it
			this.TopMost = true;

			// Ensure loading panel is visible and styled
			pnlLoading.Visible = true;
			pnlLoading.BringToFront();
			pbLoading!.Style = ProgressBarStyle.Marquee;
			pbLoading.MarqueeAnimationSpeed = 30;
			txtLoadingStatus!.Text = "Loading backup contents…";
			nextButton!.Enabled = false;
			backButton!.Enabled = false;
			selectAllButton!.Enabled = false;
			unselectAllButton!.Enabled = false;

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
				itemsDataGridView!.Rows.Clear();
				allItems.Clear();
				allItems.AddRange(items);

				foreach (var item in items)
				{
					string relativePath = item.RelativePath ?? string.Empty;
					string sizeStr = FormatFileSize(item.Size);
					string typeStr = item.IsDirectory ? "Folder" : "File";

					itemsDataGridView.Rows.Add(false, relativePath, sizeStr, typeStr);
				}

				System.Diagnostics.Debug.WriteLine($"RestoreItemSelectionForm_Shown: Loaded {itemsDataGridView.Rows.Count} items");
			}
			catch (OperationCanceledException)
			{
				System.Diagnostics.Debug.WriteLine($"RestoreItemSelectionForm_Shown: Operation cancelled");
				pnlLoading.Visible = false;
				this.TopMost = false;
				DialogResult = DialogResult.Cancel;
				Close();
				return;
			}
			catch (Exception ex)
			{
				System.Diagnostics.Debug.WriteLine($"RestoreItemSelectionForm_Shown: Exception: {ex.Message}");
				pnlLoading.Visible = false;
				this.TopMost = false;
				CustomDialogService.ShowError(this, 
					$"Failed to load backup contents: {ex.Message}", 
					"Load Error");
				DialogResult = DialogResult.Cancel;
				Close();
				return;
			}

			// Hide loading panel and restore normal window behavior
			pnlLoading.Visible = false;
			this.TopMost = false;  // Return to normal z-order
			nextButton!.Enabled = itemsDataGridView!.Rows.Count > 0;
			backButton!.Enabled = true;  // Always enable Back button after loading
			selectAllButton!.Enabled = itemsDataGridView.Rows.Count > 0;
			unselectAllButton!.Enabled = itemsDataGridView.Rows.Count > 0;

			System.Diagnostics.Debug.WriteLine($"RestoreItemSelectionForm_Shown: Final state - itemsDataGridView.Rows.Count={itemsDataGridView.Rows.Count}");

			if (itemsDataGridView.Rows.Count == 0)
			{
				// Use CustomDialogService for better window handling
				CustomDialogService.ShowWarning(this, 
					"No selectable files or folders were found for the selected restore point.", 
					"Restore Items Unavailable");
				DialogResult = DialogResult.Cancel;
				Close();
			}
		}

		public AvailableBackupInfo Backup { get; }

		public RestorePoint RestorePoint { get; }

		public IReadOnlyList<string> SelectedItems { get; private set; } = Array.Empty<string>();

		private void ConfirmSelection()
		{
			List<string> selectedItems = new List<string>();

			foreach (DataGridViewRow row in itemsDataGridView!.Rows)
			{
				if (row.Cells["Selected"].Value is true)
				{
					string path = row.Cells["RelativePath"].Value?.ToString() ?? string.Empty;
					if (!string.IsNullOrWhiteSpace(path))
					{
						selectedItems.Add(path);
					}
				}
			}

			if (selectedItems.Count == 0)
			{
				CustomDialogService.ShowWarning(this, "Please select at least one file or folder to continue.", "Restore Items Required");
				return;
			}

			SelectedItems = selectedItems;
			DialogResult = DialogResult.OK;
			Close();
		}

		private void SelectAllButton_Click(object? sender, EventArgs e)
		{
			foreach (DataGridViewRow row in itemsDataGridView!.Rows)
			{
				row.Cells["Selected"].Value = true;
				row.Selected = true;
			}
		}

		private void UnselectAllButton_Click(object? sender, EventArgs e)
		{
			foreach (DataGridViewRow row in itemsDataGridView!.Rows)
			{
				row.Cells["Selected"].Value = false;
				row.Selected = false;
			}
		}

		private void ItemsDataGridView_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
		{
			// Refresh row formatting when checkbox changes
			if (e.ColumnIndex == 0 && e.RowIndex >= 0) // "Selected" column is index 0
			{
				itemsDataGridView!.InvalidateRow(e.RowIndex);
			}
		}

		private void ItemsDataGridView_CellClick(object? sender, DataGridViewCellEventArgs e)
		{
			// Toggle checkbox when any cell in the row is clicked
			if (e.RowIndex >= 0 && e.ColumnIndex >= 0)
			{
				DataGridViewRow row = itemsDataGridView!.Rows[e.RowIndex];
				DataGridViewCheckBoxCell checkboxCell = (DataGridViewCheckBoxCell)row.Cells["Selected"];

				// Toggle the checkbox value
				bool currentValue = checkboxCell.Value is true;
				checkboxCell.Value = !currentValue;
			}
		}

		private void ItemsDataGridView_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
		{
			// Apply row background color based on checkbox selection state
			if (e.RowIndex >= 0)
			{
				DataGridViewRow row = itemsDataGridView!.Rows[e.RowIndex];
				bool isSelected = row.Cells["Selected"].Value is true;

				// Set row background color based on selection state
				if (isSelected)
				{
					row.DefaultCellStyle.BackColor = SystemColors.Highlight;
					row.DefaultCellStyle.ForeColor = SystemColors.HighlightText;
				}
				else
				{
					row.DefaultCellStyle.BackColor = SystemColors.Window;
					row.DefaultCellStyle.ForeColor = SystemColors.WindowText;
				}
			}
		}

		private static string FormatFileSize(ulong bytes)
		{
			string[] sizes = { "B", "KB", "MB", "GB", "TB" };
			double len = bytes;
			int order = 0;

			while (len >= 1024 && order < sizes.Length - 1)
			{
				order++;
				len = len / 1024;
			}

			return $"{len:0.##} {sizes[order]}";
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

		private void BackButton_Click(object? sender, EventArgs e)
		{
			// Close this form with Retry result to signal "go back to restore point selection"
			DialogResult = DialogResult.Retry;
			Close();
		}
	}
}

