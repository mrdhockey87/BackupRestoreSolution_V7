namespace SecureServerBackup.Controls
{
	partial class JobsControl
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

		#region Component Designer generated code

		/// <summary> 
		/// Required method for Designer support - do not modify 
		/// the contents of this method with the code editor.
		/// </summary>
		private void InitializeComponent()
		{
			tableLayoutPanelRoot = new System.Windows.Forms.TableLayoutPanel();
			lblJobName = new System.Windows.Forms.Label();
			tableLayoutPanel1 = new System.Windows.Forms.TableLayoutPanel();
			tableLayoutPanel2 = new System.Windows.Forms.TableLayoutPanel();
			label1 = new System.Windows.Forms.Label();
			label2 = new System.Windows.Forms.Label();
			label3 = new System.Windows.Forms.Label();
			label4 = new System.Windows.Forms.Label();
			label5 = new System.Windows.Forms.Label();
			label6 = new System.Windows.Forms.Label();
			lblType = new System.Windows.Forms.Label();
			lblSource = new System.Windows.Forms.Label();
			lblDestination = new System.Windows.Forms.Label();
			lblSchedule = new System.Windows.Forms.Label();
			lblNextRun = new System.Windows.Forms.Label();
			lblStatus = new System.Windows.Forms.Label();
			flowLayoutPanel2 = new System.Windows.Forms.FlowLayoutPanel();
			btnRunNow = new System.Windows.Forms.Button();
			btnEdit = new System.Windows.Forms.Button();
			btnDelete = new System.Windows.Forms.Button();
			btnClearRunningStatus = new System.Windows.Forms.Button();
			tableLayoutPanelRoot.SuspendLayout();
			tableLayoutPanel1.SuspendLayout();
			tableLayoutPanel2.SuspendLayout();
			flowLayoutPanel2.SuspendLayout();
			SuspendLayout();
			// 
			// tableLayoutPanelRoot
			// 
			tableLayoutPanelRoot.BackColor = System.Drawing.Color.FromArgb(224, 247, 247);
			tableLayoutPanelRoot.ColumnCount = 1;
			tableLayoutPanelRoot.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
			tableLayoutPanelRoot.Controls.Add(lblJobName, 0, 0);
			tableLayoutPanelRoot.Controls.Add(tableLayoutPanel1, 0, 1);
			tableLayoutPanelRoot.Dock = System.Windows.Forms.DockStyle.Fill;
			tableLayoutPanelRoot.Location = new System.Drawing.Point(0, 0);
			tableLayoutPanelRoot.Name = "tableLayoutPanelRoot";
			tableLayoutPanelRoot.RowCount = 2;
			tableLayoutPanelRoot.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 26F));
			tableLayoutPanelRoot.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
			tableLayoutPanelRoot.Size = new System.Drawing.Size(671, 164);
			tableLayoutPanelRoot.TabIndex = 0;
			// 
			// lblJobName
			// 
			lblJobName.Dock = System.Windows.Forms.DockStyle.Fill;
			lblJobName.Font = new System.Drawing.Font("Segoe UI", 8.830189F, System.Drawing.FontStyle.Bold);
			lblJobName.Location = new System.Drawing.Point(3, 3);
			lblJobName.Margin = new System.Windows.Forms.Padding(3, 3, 3, 0);
			lblJobName.Name = "lblJobName";
			lblJobName.Size = new System.Drawing.Size(665, 23);
			lblJobName.TabIndex = 0;
			lblJobName.Text = "Job Name:";
			lblJobName.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			// 
			// tableLayoutPanel1
			// 
			tableLayoutPanel1.ColumnCount = 2;
			tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
			tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 194F));
			tableLayoutPanel1.Controls.Add(tableLayoutPanel2, 0, 0);
			tableLayoutPanel1.Controls.Add(flowLayoutPanel2, 1, 0);
			tableLayoutPanel1.Dock = System.Windows.Forms.DockStyle.Fill;
			tableLayoutPanel1.Location = new System.Drawing.Point(3, 26);
			tableLayoutPanel1.Margin = new System.Windows.Forms.Padding(3, 0, 3, 3);
			tableLayoutPanel1.Name = "tableLayoutPanel1";
			tableLayoutPanel1.RowCount = 1;
			tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
			tableLayoutPanel1.Size = new System.Drawing.Size(665, 129);
			tableLayoutPanel1.TabIndex = 1;
			// 
			// tableLayoutPanel2
			// 
			tableLayoutPanel2.ColumnCount = 2;
			tableLayoutPanel2.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle());
			tableLayoutPanel2.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
			tableLayoutPanel2.Controls.Add(label1, 0, 0);
			tableLayoutPanel2.Controls.Add(label2, 0, 1);
			tableLayoutPanel2.Controls.Add(label3, 0, 2);
			tableLayoutPanel2.Controls.Add(label4, 0, 3);
			tableLayoutPanel2.Controls.Add(label5, 0, 4);
			tableLayoutPanel2.Controls.Add(label6, 0, 5);
			tableLayoutPanel2.Controls.Add(lblType, 1, 0);
			tableLayoutPanel2.Controls.Add(lblSource, 1, 1);
			tableLayoutPanel2.Controls.Add(lblDestination, 1, 2);
			tableLayoutPanel2.Controls.Add(lblSchedule, 1, 3);
			tableLayoutPanel2.Controls.Add(lblNextRun, 1, 4);
			tableLayoutPanel2.Controls.Add(lblStatus, 1, 5);
			tableLayoutPanel2.Dock = System.Windows.Forms.DockStyle.Fill;
			tableLayoutPanel2.Location = new System.Drawing.Point(3, 3);
			tableLayoutPanel2.Name = "tableLayoutPanel2";
			tableLayoutPanel2.RowCount = 6;
			tableLayoutPanel2.RowStyles.Add(new System.Windows.Forms.RowStyle());
			tableLayoutPanel2.RowStyles.Add(new System.Windows.Forms.RowStyle());
			tableLayoutPanel2.RowStyles.Add(new System.Windows.Forms.RowStyle());
			tableLayoutPanel2.RowStyles.Add(new System.Windows.Forms.RowStyle());
			tableLayoutPanel2.RowStyles.Add(new System.Windows.Forms.RowStyle());
			tableLayoutPanel2.RowStyles.Add(new System.Windows.Forms.RowStyle());
			tableLayoutPanel2.Size = new System.Drawing.Size(465, 123);
			tableLayoutPanel2.TabIndex = 0;
			// 
			// label1
			// 
			label1.AutoSize = true;
			label1.Location = new System.Drawing.Point(2, 2);
			label1.Margin = new System.Windows.Forms.Padding(2);
			label1.Name = "label1";
			label1.Size = new System.Drawing.Size(38, 17);
			label1.TabIndex = 0;
			label1.Text = "Type:";
			// 
			// label2
			// 
			label2.AutoSize = true;
			label2.Location = new System.Drawing.Point(2, 23);
			label2.Margin = new System.Windows.Forms.Padding(2);
			label2.Name = "label2";
			label2.Size = new System.Drawing.Size(51, 17);
			label2.TabIndex = 1;
			label2.Text = "Source:";
			// 
			// label3
			// 
			label3.AutoSize = true;
			label3.Location = new System.Drawing.Point(2, 44);
			label3.Margin = new System.Windows.Forms.Padding(2);
			label3.Name = "label3";
			label3.Size = new System.Drawing.Size(76, 17);
			label3.TabIndex = 2;
			label3.Text = "Destination:";
			// 
			// label4
			// 
			label4.AutoSize = true;
			label4.Location = new System.Drawing.Point(2, 65);
			label4.Margin = new System.Windows.Forms.Padding(2);
			label4.Name = "label4";
			label4.Size = new System.Drawing.Size(63, 17);
			label4.TabIndex = 3;
			label4.Text = "Schedule:";
			// 
			// label5
			// 
			label5.AutoSize = true;
			label5.Location = new System.Drawing.Point(2, 86);
			label5.Margin = new System.Windows.Forms.Padding(2);
			label5.Name = "label5";
			label5.Size = new System.Drawing.Size(64, 17);
			label5.TabIndex = 4;
			label5.Text = "Next Run:";
			// 
			// label6
			// 
			label6.AutoSize = true;
			label6.Location = new System.Drawing.Point(2, 107);
			label6.Margin = new System.Windows.Forms.Padding(2);
			label6.Name = "label6";
			label6.Size = new System.Drawing.Size(46, 17);
			label6.TabIndex = 5;
			label6.Text = "Status:";
			// 
			// lblType
			// 
			lblType.AutoEllipsis = true;
			lblType.Dock = System.Windows.Forms.DockStyle.Fill;
			lblType.Location = new System.Drawing.Point(82, 2);
			lblType.Margin = new System.Windows.Forms.Padding(2);
			lblType.Name = "lblType";
			lblType.Size = new System.Drawing.Size(381, 17);
			lblType.TabIndex = 6;
			lblType.Text = "lblType";
			// 
			// lblSource
			// 
			lblSource.AutoEllipsis = true;
			lblSource.Dock = System.Windows.Forms.DockStyle.Fill;
			lblSource.Location = new System.Drawing.Point(82, 23);
			lblSource.Margin = new System.Windows.Forms.Padding(2);
			lblSource.Name = "lblSource";
			lblSource.Size = new System.Drawing.Size(381, 17);
			lblSource.TabIndex = 7;
			lblSource.Text = "lblSource";
			// 
			// lblDestination
			// 
			lblDestination.AutoEllipsis = true;
			lblDestination.Dock = System.Windows.Forms.DockStyle.Fill;
			lblDestination.Location = new System.Drawing.Point(82, 44);
			lblDestination.Margin = new System.Windows.Forms.Padding(2);
			lblDestination.Name = "lblDestination";
			lblDestination.Size = new System.Drawing.Size(381, 17);
			lblDestination.TabIndex = 8;
			lblDestination.Text = "lblDestination";
			// 
			// lblSchedule
			// 
			lblSchedule.AutoEllipsis = true;
			lblSchedule.Dock = System.Windows.Forms.DockStyle.Fill;
			lblSchedule.Location = new System.Drawing.Point(82, 65);
			lblSchedule.Margin = new System.Windows.Forms.Padding(2);
			lblSchedule.Name = "lblSchedule";
			lblSchedule.Size = new System.Drawing.Size(381, 17);
			lblSchedule.TabIndex = 9;
			lblSchedule.Text = "lblSchedule";
			// 
			// lblNextRun
			// 
			lblNextRun.AutoEllipsis = true;
			lblNextRun.Dock = System.Windows.Forms.DockStyle.Fill;
			lblNextRun.Location = new System.Drawing.Point(82, 86);
			lblNextRun.Margin = new System.Windows.Forms.Padding(2);
			lblNextRun.Name = "lblNextRun";
			lblNextRun.Size = new System.Drawing.Size(381, 17);
			lblNextRun.TabIndex = 10;
			lblNextRun.Text = "lblNextRun";
			// 
			// lblStatus
			// 
			lblStatus.AutoEllipsis = true;
			lblStatus.Dock = System.Windows.Forms.DockStyle.Fill;
			lblStatus.Location = new System.Drawing.Point(82, 107);
			lblStatus.Margin = new System.Windows.Forms.Padding(2);
			lblStatus.Name = "lblStatus";
			lblStatus.Size = new System.Drawing.Size(381, 17);
			lblStatus.TabIndex = 11;
			lblStatus.Text = "lblStatus";
			// 
			// flowLayoutPanel2
			// 
			flowLayoutPanel2.Controls.Add(btnRunNow);
			flowLayoutPanel2.Controls.Add(btnEdit);
			flowLayoutPanel2.Controls.Add(btnDelete);
			flowLayoutPanel2.Controls.Add(btnClearRunningStatus);
			flowLayoutPanel2.Dock = System.Windows.Forms.DockStyle.Fill;
			flowLayoutPanel2.FlowDirection = System.Windows.Forms.FlowDirection.TopDown;
			flowLayoutPanel2.Location = new System.Drawing.Point(474, 3);
			flowLayoutPanel2.Name = "flowLayoutPanel2";
			flowLayoutPanel2.Size = new System.Drawing.Size(188, 123);
			flowLayoutPanel2.TabIndex = 1;
			flowLayoutPanel2.WrapContents = false;
			// 
			// btnRunNow
			// 
			btnRunNow.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
			btnRunNow.Location = new System.Drawing.Point(15, 7);
			btnRunNow.Margin = new System.Windows.Forms.Padding(15, 7, 15, 7);
			btnRunNow.Name = "btnRunNow";
			btnRunNow.Size = new System.Drawing.Size(144, 25);
			btnRunNow.TabIndex = 0;
			btnRunNow.Text = "Run Now";
			btnRunNow.UseVisualStyleBackColor = true;
			// 
			// btnEdit
			// 
			btnEdit.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
			btnEdit.Location = new System.Drawing.Point(15, 46);
			btnEdit.Margin = new System.Windows.Forms.Padding(15, 7, 15, 7);
			btnEdit.Name = "btnEdit";
			btnEdit.Size = new System.Drawing.Size(144, 25);
			btnEdit.TabIndex = 1;
			btnEdit.Text = "Edit";
			btnEdit.UseVisualStyleBackColor = true;
			// 
			// btnDelete
			// 
			btnDelete.BackColor = System.Drawing.Color.DarkRed;
			btnDelete.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
			btnDelete.Location = new System.Drawing.Point(15, 85);
			btnDelete.Margin = new System.Windows.Forms.Padding(15, 7, 15, 7);
			btnDelete.Name = "btnDelete";
			btnDelete.Size = new System.Drawing.Size(144, 25);
			btnDelete.TabIndex = 2;
			btnDelete.Text = "Delete";
			btnDelete.UseVisualStyleBackColor = false;
			// 
			// btnClearRunningStatus
			// 
			btnClearRunningStatus.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
			btnClearRunningStatus.Location = new System.Drawing.Point(15, 124);
			btnClearRunningStatus.Margin = new System.Windows.Forms.Padding(15, 7, 15, 7);
			btnClearRunningStatus.Name = "btnClearRunningStatus";
			btnClearRunningStatus.Size = new System.Drawing.Size(144, 25);
			btnClearRunningStatus.TabIndex = 3;
			btnClearRunningStatus.Text = "Clear Running Status";
			btnClearRunningStatus.UseVisualStyleBackColor = true;
			btnClearRunningStatus.Visible = false;
			// 
			// JobsControl
			// 
			AutoScaleDimensions = new System.Drawing.SizeF(7F, 17F);
			AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
			Controls.Add(tableLayoutPanelRoot);
			Name = "JobsControl";
			Size = new System.Drawing.Size(671, 164);
			tableLayoutPanelRoot.ResumeLayout(false);
			tableLayoutPanel1.ResumeLayout(false);
			tableLayoutPanel1.PerformLayout();
			tableLayoutPanel2.ResumeLayout(false);
			tableLayoutPanel2.PerformLayout();
			flowLayoutPanel2.ResumeLayout(false);
			ResumeLayout(false);
			PerformLayout();
		}

		#endregion

		private System.Windows.Forms.TableLayoutPanel tableLayoutPanelRoot;
		private System.Windows.Forms.Label lblJobName;
		private System.Windows.Forms.TableLayoutPanel tableLayoutPanel1;
		private System.Windows.Forms.TableLayoutPanel tableLayoutPanel2;
		private System.Windows.Forms.Label label1;
		private System.Windows.Forms.Label label2;
		private System.Windows.Forms.Label label3;
		private System.Windows.Forms.Label label4;
		private System.Windows.Forms.Label label5;
		private System.Windows.Forms.Label label6;
		private System.Windows.Forms.Label lblType;
		private System.Windows.Forms.Label lblSource;
		private System.Windows.Forms.Label lblDestination;
		private System.Windows.Forms.Label lblSchedule;
		private System.Windows.Forms.Label lblNextRun;
		private System.Windows.Forms.Label lblStatus;
		private System.Windows.Forms.FlowLayoutPanel flowLayoutPanel2;
		private System.Windows.Forms.Button btnRunNow;
		private System.Windows.Forms.Button btnEdit;
		private System.Windows.Forms.Button btnDelete;
		private System.Windows.Forms.Button btnClearRunningStatus;
	}
}
