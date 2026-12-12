using CommunityToolkit.Mvvm.ComponentModel;

using SecureServerBackup.Enums;
using SecureServerBackup.Helpers;
using SecureServerBackup.Models;
using SecureServerBackup.Services;
using SecureServerBackup.WinForms;
using SecureServerBackupCommon;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SecureServerBackup.Controls
{
	public partial class JobsControl : UserControl
	{
		private const int IdleHeight = 164;
		private const int RunningHeight = 194;
		private readonly BindingSource _bindingSource = new BindingSource();
		private readonly JobManager _jobManager = new();
		private Form? _owner;

		public event EventHandler? JobsChanged;

		public JobsControl(BackupJob job) : this(job, null)
		{
		}

		public JobsControl(BackupJob job, Form? owner)
		{
			_owner = owner;
			Data = job;
			InitializeComponent();
			ApplyControlTheme();
			//this.BackColor = WinFormsThemeManager.WindowBackground;
			BackupJobCardTag = job.Id.ToString();
			this.Tag = BackupJobCardTag;
			lblJobName.DataBindings.Add(nameof(lblJobName.Text), _bindingSource, nameof(BackupJob.Name), true, DataSourceUpdateMode.OnPropertyChanged);
			lblType.DataBindings.Add(nameof(lblType.Text), _bindingSource, nameof(BackupJob.BackupTypeDisplay), true, DataSourceUpdateMode.OnPropertyChanged);
			lblSource.DataBindings.Add(nameof(lblSource.Text), _bindingSource, nameof(BackupJob.SourceSummary), true, DataSourceUpdateMode.OnPropertyChanged);
			lblSchedule.DataBindings.Add(nameof(lblSchedule.Text), _bindingSource, nameof(BackupJob.ScheduleSummary), true, DataSourceUpdateMode.OnPropertyChanged);
			lblNextRun.DataBindings.Add(nameof(lblNextRun.Text), _bindingSource, nameof(BackupJob.NextRunSummary), true, DataSourceUpdateMode.OnPropertyChanged);
			lblDestination.DataBindings.Add(nameof(lblDestination.Text), _bindingSource, nameof(BackupJob.DestinationPath), true, DataSourceUpdateMode.OnPropertyChanged);
			
			// React to the running flag directly instead of binding Visible.
			job.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(BackupJob.IsCurrentlyRunning))
					ApplyRunningState();
			};

			btnRunNow.Click += async (_, _) =>
			{
				if (Data != null)
				{
					bool started = await RunBackupJobHelper.RunBackupJobAsync(ResolveOwner(), Data);
					if (started)
					{
						Data.IsCurrentlyRunning = true;
						_bindingSource.ResetCurrentItem();
						RefreshCardLayoutForRunningState();
					}

					JobsChanged?.Invoke(this, EventArgs.Empty);
				}
			};
			btnEdit.Click += (_, _) => EditJob();
			btnDelete.Click += (_, _) => DeleteJob();
			btnClearRunningStatus.Click += (_, _) => ClearRunningStatus();
			//btnClearRunningStatus.VisibleChanged += (_, _) => RefreshCardLayoutForRunningState();
			ApplyRunningState();
			RefreshCardLayoutForRunningState();
		}
		private void ApplyControlTheme()
		{
			BackColor = WinFormsThemeManager.WindowBackground;
			tableLayoutPanelRoot.BackColor = WinFormsThemeManager.WindowBackground;
			tableLayoutPanel1.BackColor = WinFormsThemeManager.WindowBackground;
			tableLayoutPanel2.BackColor = WinFormsThemeManager.WindowBackground;
			flowLayoutPanel2.BackColor = WinFormsThemeManager.WindowBackground;

			WinFormsThemeManager.ApplyButtonTheme(btnRunNow, WinFormsThemeManager.ButtonBackground);
			WinFormsThemeManager.ApplyButtonTheme(btnEdit, WinFormsThemeManager.ButtonBackground);
			WinFormsThemeManager.ApplyButtonTheme(btnDelete, WinFormsThemeManager.DangerColor);
			WinFormsThemeManager.ApplyButtonTheme(btnClearRunningStatus, WinFormsThemeManager.ButtonBackground);
		}

		private void ApplyRunningState()
		{
			bool running = Data?.IsCurrentlyRunning ?? false;
			lblStatus.Text = running ? "Running" : "Idle";
			btnClearRunningStatus.Visible = running;
			// Run OnLayout on this card so the height is updated now.
			PerformLayout();

			// If the card is inside a FlowLayoutPanel or TableLayoutPanel, the parent
			// also needs to re-flow so the cards below move to fit the new height.
			Parent?.PerformLayout();
		}
		public BackupJob? Data
		{
			get => _bindingSource.DataSource as BackupJob;
			set => _bindingSource.DataSource = value;
		}

		private Form ResolveOwner()
		{
			if (_owner is not null && !_owner.IsDisposed)
			{
				return _owner.ParentForm ?? _owner;
			}

			Form? form = FindForm();
			return form?.ParentForm ?? form ?? Form.ActiveForm ?? throw new InvalidOperationException("A parent form is required for backup job actions.");
		}

		private void EditJob()
		{
			if (Data == null)
			{
				return;
			}

			Form owner = ResolveOwner();
			using var form = new SecureServerBackup.WinForms.BackupNewEditForm(Data);
			SecureServerBackup.Util.Util.CenterForm(form, owner);
			form.ShowDialog(owner);
			JobsChanged?.Invoke(this, EventArgs.Empty);
		}

		private void DeleteJob()
		{
			if (Data == null)
			{
				return;
			}

			Form owner = ResolveOwner();
			CustomDialogResult result = SecureServerBackup.Services.CustomDialogService.ShowQuestion(
				owner,
				$"Are you sure you want to delete the backup job '{Data.Name}'?",
				"Confirm Delete");

			if (result != CustomDialogResult.Yes)
			{
				return;
			}

			try
			{
				_jobManager.DeleteJob(Data.Id);
				SecureServerBackup.Services.CustomDialogService.ShowInfo(owner, "Backup job deleted successfully.", "Success");
				JobsChanged?.Invoke(this, EventArgs.Empty);
			}
			catch (Exception ex)
			{
				SecureServerBackup.Services.CustomDialogService.ShowInfo(owner, $"Failed to delete backup job: {ex.Message}", "Delete Error");
			}
		}

		private void ClearRunningStatus()
		{
			if (Data == null)
			{
				return;
			}

			Form owner = ResolveOwner();
			CustomDialogResult result = SecureServerBackup.Services.CustomDialogService.ShowQuestion(
				owner,
				$"Clear the running status for job '{Data.Name}'? This should only be done if the job is stuck.",
				"Confirm Clear Running Status");

			if (result != CustomDialogResult.Yes)
			{
				return;
			}

			try
			{
				BackupJob? latestJob = _jobManager.GetJob(Data.Id);
				if (latestJob == null)
				{
					throw new InvalidOperationException("The selected backup job could not be found.");
				}

				latestJob.IsCurrentlyRunning = false;
				_jobManager.UpdateJob(latestJob);

				if (Data != null)
				{
					Data.IsCurrentlyRunning = false;
					_bindingSource.ResetCurrentItem();
					RefreshCardLayoutForRunningState();
				}

				SecureServerBackup.Services.CustomDialogService.ShowInfo(owner, "Job running status cleared successfully.", "Success");
				JobsChanged?.Invoke(this, EventArgs.Empty);
			}
			catch (Exception ex)
			{
				SecureServerBackup.Services.CustomDialogService.ShowInfo(owner, $"Failed to clear running status: {ex.Message}", "Clear Status Error");
			}
		}

		private void RefreshCardLayoutForRunningState()
		{
			if (Parent is FlowLayoutPanel parent)
			{
				parent.PerformLayout();
				parent.Invalidate();
			}

			PerformLayout();
			Invalidate(true);
		}

		protected override void OnLayout(LayoutEventArgs e)
		{
			if (Parent is FlowLayoutPanel parent)
			{
				int availableWidth = parent.ClientSize.Width - parent.Padding.Horizontal - Margin.Horizontal;
				if (availableWidth > 0 && Width != availableWidth)
				{
					Width = availableWidth;
				}
			}

			int requiredHeight = btnClearRunningStatus.Visible ? RunningHeight : IdleHeight;
			if (Height != requiredHeight)
			{
				Height = requiredHeight;
			}

			base.OnLayout(e);
		}
		
		public string BackupJobCardTag { get; set; }
	}
}
