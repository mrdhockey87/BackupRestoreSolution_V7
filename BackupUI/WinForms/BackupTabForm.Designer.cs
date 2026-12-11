namespace SecureServerBackup.WinForms
{
	partial class BackupTabForm
	{
		/// <summary>
		/// Required designer variable.
		/// </summary>
		private System.ComponentModel.IContainer components = null;

		/// <summary>
		/// Clean up any resources being used.
		/// </summary>
		/// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
		protected override void Dispose(bool disposing)
		{
			if (disposing && (components != null))
			{
				components.Dispose();
			}
			base.Dispose(disposing);
		}

		#region Windows Form Designer generated code

		/// <summary>
		/// Required method for Designer support - do not modify
		/// the contents of this method with the code editor.
		/// </summary>
		private void InitializeComponent()
		{
			tableLayoutPanel1 = new System.Windows.Forms.TableLayoutPanel();
			flowLayoutPanel1 = new System.Windows.Forms.FlowLayoutPanel();
			label1 = new System.Windows.Forms.Label();
			btnNewBackup = new System.Windows.Forms.Button();
			btnImportBackup = new System.Windows.Forms.Button();
			btnRefresh = new System.Windows.Forms.Button();
			flowJobs = new System.Windows.Forms.FlowLayoutPanel();
			tableLayoutPanel1.SuspendLayout();
			flowLayoutPanel1.SuspendLayout();
			SuspendLayout();
			// 
			// tableLayoutPanel1
			// 
			tableLayoutPanel1.ColumnCount = 1;
			tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
			tableLayoutPanel1.Controls.Add(flowLayoutPanel1, 0, 0);
			tableLayoutPanel1.Controls.Add(flowJobs, 0, 1);
			tableLayoutPanel1.Dock = System.Windows.Forms.DockStyle.Fill;
			tableLayoutPanel1.Location = new System.Drawing.Point(0, 0);
			tableLayoutPanel1.Name = "tableLayoutPanel1";
			tableLayoutPanel1.RowCount = 2;
			tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 12.1681414F));
			tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 87.8318558F));
			tableLayoutPanel1.Size = new System.Drawing.Size(800, 458);
			tableLayoutPanel1.TabIndex = 0;
			// 
			// flowLayoutPanel1
			// 
			flowLayoutPanel1.Controls.Add(label1);
			flowLayoutPanel1.Controls.Add(btnNewBackup);
			flowLayoutPanel1.Controls.Add(btnImportBackup);
			flowLayoutPanel1.Controls.Add(btnRefresh);
			flowLayoutPanel1.Dock = System.Windows.Forms.DockStyle.Fill;
			flowLayoutPanel1.Location = new System.Drawing.Point(3, 3);
			flowLayoutPanel1.Name = "flowLayoutPanel1";
			flowLayoutPanel1.Size = new System.Drawing.Size(794, 49);
			flowLayoutPanel1.TabIndex = 0;
			// 
			// label1
			// 
			label1.AutoSize = true;
			label1.Font = new System.Drawing.Font("Segoe UI", 8.830189F, System.Drawing.FontStyle.Bold);
			label1.Location = new System.Drawing.Point(15, 15);
			label1.Margin = new System.Windows.Forms.Padding(15);
			label1.Name = "label1";
			label1.Size = new System.Drawing.Size(88, 17);
			label1.TabIndex = 0;
			label1.Text = "Backup Jobs:";
			// 
			// btnNewBackup
			// 
			btnNewBackup.BackColor = System.Drawing.Color.DarkCyan;
			btnNewBackup.FlatAppearance.BorderSize = 0;
			btnNewBackup.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
			btnNewBackup.Location = new System.Drawing.Point(121, 10);
			btnNewBackup.Margin = new System.Windows.Forms.Padding(3, 10, 3, 10);
			btnNewBackup.Name = "btnNewBackup";
			btnNewBackup.Padding = new System.Windows.Forms.Padding(10, 0, 10, 0);
			btnNewBackup.Size = new System.Drawing.Size(127, 29);
			btnNewBackup.TabIndex = 1;
			btnNewBackup.Text = "New Backup...";
			btnNewBackup.UseVisualStyleBackColor = false;
			btnNewBackup.Click += OpenNewBackup;
			// 
			// btnImportBackup
			// 
			btnImportBackup.BackColor = System.Drawing.Color.DarkCyan;
			btnImportBackup.FlatAppearance.BorderSize = 0;
			btnImportBackup.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
			btnImportBackup.Location = new System.Drawing.Point(254, 10);
			btnImportBackup.Margin = new System.Windows.Forms.Padding(3, 10, 3, 10);
			btnImportBackup.Name = "btnImportBackup";
			btnImportBackup.Padding = new System.Windows.Forms.Padding(10, 0, 10, 0);
			btnImportBackup.Size = new System.Drawing.Size(129, 29);
			btnImportBackup.TabIndex = 2;
			btnImportBackup.Text = "Import Backup...";
			btnImportBackup.UseVisualStyleBackColor = false;
			btnImportBackup.Click += OpenImportBackup;
			// 
			// btnRefresh
			// 
			btnRefresh.BackColor = System.Drawing.Color.DarkCyan;
			btnRefresh.FlatAppearance.BorderSize = 0;
			btnRefresh.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
			btnRefresh.Location = new System.Drawing.Point(389, 10);
			btnRefresh.Margin = new System.Windows.Forms.Padding(3, 10, 3, 10);
			btnRefresh.Name = "btnRefresh";
			btnRefresh.Padding = new System.Windows.Forms.Padding(10, 0, 10, 0);
			btnRefresh.Size = new System.Drawing.Size(102, 29);
			btnRefresh.TabIndex = 3;
			btnRefresh.Text = "Refresh";
			btnRefresh.UseVisualStyleBackColor = false;
			btnRefresh.Click += RefreshBackupJobs;
			// 
			// flowJobs
			// 
			flowJobs.AutoScroll = true;
			flowJobs.BackColor = System.Drawing.Color.FromArgb(86, 214, 214);
			flowJobs.Dock = System.Windows.Forms.DockStyle.Fill;
			flowJobs.FlowDirection = System.Windows.Forms.FlowDirection.TopDown;
			flowJobs.Location = new System.Drawing.Point(0, 55);
			flowJobs.Margin = new System.Windows.Forms.Padding(0);
			flowJobs.Name = "flowJobs";
			flowJobs.Size = new System.Drawing.Size(800, 403);
			flowJobs.TabIndex = 1;
			flowJobs.WrapContents = false;
			// 
			// BackupTabForm
			// 
			AutoScaleDimensions = new System.Drawing.SizeF(7F, 17F);
			AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
			BackColor = System.Drawing.Color.PaleTurquoise;
			ClientSize = new System.Drawing.Size(800, 458);
			Controls.Add(tableLayoutPanel1);
			Name = "BackupTabForm";
			Text = "BackupTabForm";
			tableLayoutPanel1.ResumeLayout(false);
			flowLayoutPanel1.ResumeLayout(false);
			flowLayoutPanel1.PerformLayout();
			ResumeLayout(false);
		}

		#endregion

		private System.Windows.Forms.TableLayoutPanel tableLayoutPanel1;
		private System.Windows.Forms.FlowLayoutPanel flowLayoutPanel1;
		private System.Windows.Forms.Label label1;
		private System.Windows.Forms.Button btnNewBackup;
		private System.Windows.Forms.Button btnImportBackup;
		private System.Windows.Forms.Button btnRefresh;
		public System.Windows.Forms.FlowLayoutPanel flowJobs;
	}
}