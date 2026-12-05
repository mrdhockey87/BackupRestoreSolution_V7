using System.Windows.Forms;

namespace SecureServerBackup.WinForms
{
	internal sealed partial class ServiceInstallationProgressForm : Form
	{
		public ServiceInstallationProgressForm()
		{
			InitializeComponent();
		}

		public void UpdateStatus(string message)
		{
			statusLabel.Text = message;
			Application.DoEvents();  // Allow UI to refresh
		}

		public void SetMessage(string message)
		{
			messageLabel.Text = message;
			Application.DoEvents();
		}
	}
}
