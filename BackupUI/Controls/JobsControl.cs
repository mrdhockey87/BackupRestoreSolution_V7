using CommunityToolkit.Mvvm.ComponentModel;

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

namespace SecureServerBackup.Controls
{
	public partial class JobsControl : UserControl
	{
		private const int IdleHeight = 164;
		private const int RunningHeight = 194;
		private readonly BindingSource _bindingSource = new BindingSource();

		public JobsControl()
		{
			InitializeComponent();
			lblJobName.DataBindings.Add(nameof(lblJobName.Text), _bindingSource, nameof(BackupJob.Name), true, DataSourceUpdateMode.OnPropertyChanged);
			lblType.DataBindings.Add(nameof(lblType.Text), _bindingSource, nameof(BackupJob.BackupTypeDisplay), true, DataSourceUpdateMode.OnPropertyChanged);
			lblSource.DataBindings.Add(nameof(lblSource.Text), _bindingSource, nameof(BackupJob.SourceSummary), true, DataSourceUpdateMode.OnPropertyChanged);
			lblSchedule.DataBindings.Add(nameof(lblSchedule.Text), _bindingSource, nameof(BackupJob.ScheduleSummary), true, DataSourceUpdateMode.OnPropertyChanged);
			lblNextRun.DataBindings.Add(nameof(lblNextRun.Text), _bindingSource, nameof(BackupJob.NextRunSummary), true, DataSourceUpdateMode.OnPropertyChanged);
			lblDestination.DataBindings.Add(nameof(lblDestination.Text), _bindingSource, nameof(BackupJob.DestinationPath), true, DataSourceUpdateMode.OnPropertyChanged);
			lblStatus.DataBindings.Add(nameof(lblStatus.Text), _bindingSource, nameof(BackupJob.IsCurrentlyRunning), true, DataSourceUpdateMode.OnPropertyChanged, "Idle", "Running");
			btnClearRunningStatus.DataBindings.Add(nameof(Control.Visible), _bindingSource, nameof(BackupJob.IsCurrentlyRunning), true, DataSourceUpdateMode.OnPropertyChanged, nullValue: false);
		}

		public BackupJob? Data
		{
			get => _bindingSource.DataSource as BackupJob;
			set => _bindingSource.DataSource = value;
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
	}
}
