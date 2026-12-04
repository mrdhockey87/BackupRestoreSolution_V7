using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace SecureServerBackup.WinForms
{
	#nullable enable
	partial class RestoreItemSelectionForm
	{
		private IContainer? components = null;
		private Label summaryLabel = null!;
		private DataGridView itemsDataGridView = null!;
		private Panel pnlLoading = null!;
		private Label txtLoadingStatus = null!;
		private ProgressBar pbLoading = null!;
		private Label helpLabel = null!;
		private Button nextButton = null!;
		private Button backButton = null!;
		private Button selectAllButton = null!;
		private Button unselectAllButton = null!;
		private Button? cancelButton;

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
			summaryLabel = new Label();
			itemsDataGridView = new DataGridView();
			pnlLoading = new Panel();
			pbLoading = new ProgressBar();
			txtLoadingStatus = new Label();
			helpLabel = new Label();
			nextButton = new Button();
			backButton = new Button();
			selectAllButton = new Button();
			unselectAllButton = new Button();
			cancelButton = new Button();
			((ISupportInitialize)itemsDataGridView).BeginInit();
			pnlLoading.SuspendLayout();
			SuspendLayout();
			// 
			// summaryLabel
			// 
			summaryLabel.Location = new Point(14, 14);
			summaryLabel.Name = "summaryLabel";
			summaryLabel.Size = new Size(630, 41);
			summaryLabel.TabIndex = 0;
			// 
			// itemsDataGridView
			// 
			itemsDataGridView.AllowUserToAddRows = false;
			itemsDataGridView.AllowUserToDeleteRows = false;
			itemsDataGridView.AllowUserToResizeRows = false;
			itemsDataGridView.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
			itemsDataGridView.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells;
			itemsDataGridView.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
			itemsDataGridView.Location = new Point(14, 63);
			itemsDataGridView.Name = "itemsDataGridView";
			itemsDataGridView.RowHeadersWidth = 45;
			itemsDataGridView.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
			itemsDataGridView.Size = new Size(630, 244);
			itemsDataGridView.TabIndex = 1;
			itemsDataGridView.CellClick += ItemsDataGridView_CellClick;
			itemsDataGridView.CellValueChanged += ItemsDataGridView_CellValueChanged;
			itemsDataGridView.CellFormatting += ItemsDataGridView_CellFormatting;
			// 
			// pnlLoading
			// 
			pnlLoading.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
			pnlLoading.BackColor = Color.FromArgb(224, 247, 247);
			pnlLoading.Controls.Add(pbLoading);
			pnlLoading.Controls.Add(txtLoadingStatus);
			pnlLoading.Location = new Point(14, 63);
			pnlLoading.Name = "pnlLoading";
			pnlLoading.Size = new Size(630, 244);
			pnlLoading.TabIndex = 2;
			// 
			// pbLoading
			// 
			pbLoading.Anchor = AnchorStyles.None;
			pbLoading.Location = new Point(220, 126);
			pbLoading.MarqueeAnimationSpeed = 30;
			pbLoading.Name = "pbLoading";
			pbLoading.Size = new Size(190, 18);
			pbLoading.Style = ProgressBarStyle.Marquee;
			pbLoading.TabIndex = 1;
			// 
			// txtLoadingStatus
			// 
			txtLoadingStatus.Anchor = AnchorStyles.None;
			txtLoadingStatus.ForeColor = Color.Black;
			txtLoadingStatus.Location = new Point(170, 101);
			txtLoadingStatus.Name = "txtLoadingStatus";
			txtLoadingStatus.Size = new Size(290, 20);
			txtLoadingStatus.TabIndex = 0;
			txtLoadingStatus.Text = "Loading backup contents…";
			txtLoadingStatus.TextAlign = ContentAlignment.MiddleCenter;
			// 
			// helpLabel
			// 
			helpLabel.Location = new Point(14, 308);
			helpLabel.Name = "helpLabel";
			helpLabel.Size = new Size(630, 20);
			helpLabel.TabIndex = 3;
			helpLabel.Text = "Select one or more files or folders to restore, then click Next.";
			// 
			// nextButton
			// 
			nextButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
			nextButton.Location = new Point(472, 367);
			nextButton.Name = "nextButton";
			nextButton.Size = new Size(84, 27);
			nextButton.TabIndex = 6;
			nextButton.Text = "Next";
			nextButton.UseVisualStyleBackColor = true;
			nextButton.Click += NextButton_Click;
			// 
			// backButton
			// 
			backButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
			backButton.Location = new Point(382, 367);
			backButton.Name = "backButton";
			backButton.Size = new Size(84, 27);
			backButton.TabIndex = 8;
			backButton.Text = "Back";
			backButton.UseVisualStyleBackColor = true;
			backButton.Click += BackButton_Click;
			// 
			// selectAllButton
			// 
			selectAllButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
			selectAllButton.Location = new Point(14, 367);
			selectAllButton.Name = "selectAllButton";
			selectAllButton.Size = new Size(84, 27);
			selectAllButton.TabIndex = 4;
			selectAllButton.Text = "Select All";
			selectAllButton.UseVisualStyleBackColor = true;
			selectAllButton.Click += SelectAllButton_Click;
			// 
			// unselectAllButton
			// 
			unselectAllButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
			unselectAllButton.Location = new Point(102, 367);
			unselectAllButton.Name = "unselectAllButton";
			unselectAllButton.Size = new Size(84, 27);
			unselectAllButton.TabIndex = 5;
			unselectAllButton.Text = "Unselect All";
			unselectAllButton.UseVisualStyleBackColor = true;
			unselectAllButton.Click += UnselectAllButton_Click;
			// 
			// cancelButton
			// 
			cancelButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
			cancelButton.DialogResult = DialogResult.Cancel;
			cancelButton.Location = new Point(560, 367);
			cancelButton.Name = "cancelButton";
			cancelButton.Size = new Size(84, 27);
			cancelButton.TabIndex = 7;
			cancelButton.Text = "Cancel";
			cancelButton.UseVisualStyleBackColor = true;
			// 
			// RestoreItemSelectionForm
			// 
			AcceptButton = nextButton;
			AutoScaleDimensions = new SizeF(7F, 17F);
			AutoScaleMode = AutoScaleMode.Font;
			BackColor = Color.White;
			CancelButton = cancelButton;
			ClientSize = new Size(755, 402);
			Controls.Add(cancelButton);
			Controls.Add(nextButton);
			Controls.Add(backButton);
			Controls.Add(unselectAllButton);
			Controls.Add(selectAllButton);
			Controls.Add(helpLabel);
			Controls.Add(itemsDataGridView);
			Controls.Add(pnlLoading);
			Controls.Add(summaryLabel);
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = false;
			MinimizeBox = false;
			MinimumSize = new Size(667, 372);
			Name = "RestoreItemSelectionForm";
			ShowInTaskbar = false;
			StartPosition = FormStartPosition.CenterParent;
			Text = "Select Restore Items";
			((ISupportInitialize)itemsDataGridView).EndInit();
			pnlLoading.ResumeLayout(false);
			ResumeLayout(false);
		}
	}
}
