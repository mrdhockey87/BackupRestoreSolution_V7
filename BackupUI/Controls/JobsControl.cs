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

		public JobsControl()
		{
			InitializeComponent();
		}

		public string JobName
		{
			get => lblJobName.Text;
			set => lblJobName.Text = value ?? string.Empty;
		}

		public string JobType
		{
			get => lblType.Text;
			set => lblType.Text = value ?? string.Empty;
		}

		public string Source
		{
			get => lblSource.Text;
			set => lblSource.Text = value ?? string.Empty;
		}

		public string Destination
		{
			get => lblDestination.Text;
			set => lblDestination.Text = value ?? string.Empty;
		}

		public string Schedule
		{
			get => lblSchedule.Text;
			set => lblSchedule.Text = value ?? string.Empty;
		}

		public string NextRun
		{
			get => lblNextRun.Text;
			set => lblNextRun.Text = value ?? string.Empty;
		}

		public string Status
		{
			get => lblStatus.Text;
			set
			{
				lblStatus.Text = value ?? string.Empty;
				IsCurrentlyRunning = string.Equals(value?.Trim(), "Running", StringComparison.OrdinalIgnoreCase);
			}
		}

		public bool IsCurrentlyRunning
		{
			get => btnClearRunningStatus.Visible;
			set
			{
				btnClearRunningStatus.Visible = value;
				PerformLayout();
			}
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

			int requiredHeight = IsCurrentlyRunning ? RunningHeight : IdleHeight;
			if (Height != requiredHeight)
			{
				Height = requiredHeight;
			}

			base.OnLayout(e);
		}
	}
}
