using SecureServerBackup.Controls;
using SecureServerBackup.Models;
using SecureServerBackup.Services;
using SecureServerBackup.Util;

using SecureServerBackupCommon;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SecureServerBackup.WinForms
{
	public partial class BackupTabForm : Form
	{
		private readonly JobManager jobManager = new();
		private Form? _owner;

		public event EventHandler? JobsChanged;

		public BackupTabForm()
		{
			InitializeComponent();
			this.BackColor = WinFormsThemeManager.PanelBackground;
			this.TopLevel = false;
			this.FormBorderStyle = FormBorderStyle.None;
			this.Dock = DockStyle.Fill;
			this.ControlBox = false;
			this.ShowIcon = false;
			this.ShowInTaskbar = false;
		}

		public void ConfigureForEmbeddedHost(Form owner)
		{
			_owner = owner;
		}

		protected override void OnLoad(EventArgs e)
		{
			base.OnLoad(e);
			_ = LoadBackupJobs();
		}

		private void OpenNewBackup(object sender, EventArgs e)
		{
			Form owner = ResolveOwner();
			using var form = new BackupNewEditForm();
			SecureServerBackup.Util.Util.CenterForm(form, owner);
			form.ShowDialog(owner);
			_ = LoadBackupJobs();
			JobsChanged?.Invoke(this, EventArgs.Empty);
		}

		private void OpenImportBackup(object sender, EventArgs e)
		{
			Form owner = ResolveOwner();
			using var form = new ImportBackupForm();
			SecureServerBackup.Util.Util.CenterForm(form, owner);
			form.ShowDialog(owner);
			_ = LoadBackupJobs();
			JobsChanged?.Invoke(this, EventArgs.Empty);
		}

		public async void RefreshBackupJobs(object sender, EventArgs e)
		{
			await LoadBackupJobs();
			JobsChanged?.Invoke(this, EventArgs.Empty);
		}

		private Form ResolveOwner()
		{
			if (_owner is not null && !_owner.IsDisposed)
			{
				return _owner.ParentForm ?? _owner;
			}

			return ParentForm ?? this;
		}

		public async Task RefreshBackupJobs()
		{
			await LoadBackupJobs();
			JobsChanged?.Invoke(this, EventArgs.Empty);
		}

		private async Task LoadBackupJobs()
		{
			// Add a small delay to ensure file writes are flushed
			//await System.Threading.Tasks.Task.Delay(100);

			var jobs = jobManager.GetAllJobs();
			System.Diagnostics.Debug.WriteLine($"[LoadBackupJobs] Loaded {jobs.Count} jobs");
			foreach (var job in jobs)
			{
				System.Diagnostics.Debug.WriteLine($"  - {job.Name}: IsCurrentlyRunning={job.IsCurrentlyRunning}");
			}

			this.SuspendLayout();
			flowJobs.Controls.Clear();

			foreach (BackupJob job in jobs.OrderBy(job => job.Name))
			{
				JobsControl card = CreateBackupJobCard(job);
				card.JobsChanged += (_, _) =>
				{
					_ = RefreshBackupJobs();
				};
				card.Margin = new Padding(4,4,4,0);
				flowJobs.Controls.Add(card);
			}
			if(jobs.Count == 0)
			{
				Label emptyBackupJobsLabel = new Label
				{
					AutoSize = true,
					Margin = new Padding(0, 10, 10, 10),
					Text = "No backup jobs have been created or No backup jobs found. Click 'New Backup' to create one.",
					Dock = DockStyle.Top,
					Visible = true,
				};

				flowJobs.Controls.Add(emptyBackupJobsLabel);
			}

			this.ResumeLayout();
			ResizeBackupJobCards();

			// Refresh restore/verify/mount lists when backup status changes
			// This ensures all tabs stay in sync when backups complete
			//LoadRestoreBackups();
			//LoadVerifyBackups();
			/*
			if (mountBackupTabView != null && !mountBackupTabView.IsDisposed)
			{
				mountBackupTabView.RefreshAvailableBackups();
			}*/
		}

		private JobsControl CreateBackupJobCard(BackupJob job)
		{
			Form? mainForm = this.ParentForm;
			JobsControl jobCard = new(job, mainForm);
			return jobCard;
		}

		protected override void OnResize(EventArgs e)
		{
			base.OnResize(e);
			ResizeBackupJobCards();
		}

		public void ResizeBackupJobCards()
		{
			int parentWidth = this.Width;
			//int width = Math.Max(flowJobs.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 20, parentWidth);
			int scrollBarWidth = SystemInformation.VerticalScrollBarWidth/2;
			int width = flowJobs.ClientSize.Width - scrollBarWidth; // SystemInformation.VerticalScrollBarWidth;
			System.Diagnostics.Debug.WriteLine($"width  - {width}");

			foreach (Control control in flowJobs.Controls)
			{
				if (control is JobsControl card && string.Equals(card.Tag as string, card.BackupJobCardTag, StringComparison.Ordinal))
				{
					card.MinimumSize = new Size(width, 0);
					card.MaximumSize = new Size(width, 0);
					card.Width = width;

					// Also set MinimumSize on the root FlowLayoutPanel inside the card
					if (card.Controls.Count > 0 && card.Controls[0] is FlowLayoutPanel root)
					{
						root.MinimumSize = new Size(width - card.Padding.Left - card.Padding.Right, 0);
						root.MaximumSize = new Size(width - card.Padding.Left - card.Padding.Right, 0);
					}
				}
			}
		}
	}
}
