using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace SecureServerBackup.WinForms
{
	partial class ServiceInstallationProgressForm
	{
		private IContainer components;
		private Label messageLabel;
		private ProgressBar progressBar;
		private Label statusLabel;

		protected override void Dispose(bool disposing)
		{
			if (disposing && components != null)
			{
				components.Dispose();
			}

			base.Dispose(disposing);
		}

		private void InitializeComponent()
		{
			components = new Container();
			messageLabel = new Label();
			progressBar = new ProgressBar();
			statusLabel = new Label();

			SuspendLayout();

			// messageLabel
			messageLabel.AutoSize = true;
			messageLabel.Font = new Font("Segoe UI", 10F, FontStyle.Bold, GraphicsUnit.Point);
			messageLabel.Location = new Point(16, 16);
			messageLabel.Name = "messageLabel";
			messageLabel.Size = new Size(300, 20);
			messageLabel.TabIndex = 0;
			messageLabel.Text = "Installing and starting service...";

			// progressBar
			progressBar.Location = new Point(16, 50);
			progressBar.Name = "progressBar";
			progressBar.Size = new Size(400, 20);
			progressBar.TabIndex = 1;
			progressBar.Style = ProgressBarStyle.Marquee;

			// statusLabel
			statusLabel.Location = new Point(16, 85);
			statusLabel.Name = "statusLabel";
			statusLabel.Size = new Size(400, 40);
			statusLabel.TabIndex = 2;
			statusLabel.Text = "Preparing service installation...";
			statusLabel.AutoSize = false;
			statusLabel.Font = new Font("Segoe UI", 9F, GraphicsUnit.Point);

			// ServiceInstallationProgressForm
			AutoScaleDimensions = new SizeF(7F, 15F);
			AutoScaleMode = AutoScaleMode.Font;
			BackColor = Color.White;
			ClientSize = new Size(432, 150);
			ControlBox = false;
			Controls.Add(statusLabel);
			Controls.Add(progressBar);
			Controls.Add(messageLabel);
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = false;
			MinimizeBox = false;
			Name = "ServiceInstallationProgressForm";
			ShowInTaskbar = false;
			StartPosition = FormStartPosition.CenterParent;
			Text = "Service Installation";
			ResumeLayout(false);
			PerformLayout();
		}
	}
}
