

namespace mRemoteUG.UI.Forms.OptionsPages
{
	
    public sealed partial class LoggingPage : OptionsPage
	{
			
		//UserControl overrides dispose to clean up the component list.
		[System.Diagnostics.DebuggerNonUserCode()]protected override void Dispose(bool disposing)
		{
			try
			{
				if (disposing && components != null)
				{
					components.Dispose();
				}
			}
			finally
			{
				base.Dispose(disposing);
			}
		}
			
		//Required by the Windows Form Designer
		private System.ComponentModel.Container components = null;
			
		//NOTE: The following procedure is required by the Windows Form Designer
		//It can be modified using the Windows Form Designer.
		//Do not modify it using the code editor.
		[System.Diagnostics.DebuggerStepThrough()]private void InitializeComponent()
		{
            this.pnlContent = new System.Windows.Forms.TableLayoutPanel();
            this.pnlLogFileButtons = new System.Windows.Forms.FlowLayoutPanel();
            this.tblLogging = new System.Windows.Forms.TableLayoutPanel();
            this.chkLogDebugMsgs = new System.Windows.Forms.CheckBox();
            this.chkLogInfoMsgs = new System.Windows.Forms.CheckBox();
            this.chkLogWarningMsgs = new System.Windows.Forms.CheckBox();
            this.chkLogErrorMsgs = new System.Windows.Forms.CheckBox();
            this.chkLogToCurrentDir = new System.Windows.Forms.CheckBox();
            this.buttonRestoreDefaultLogPath = new System.Windows.Forms.Button();
            this.buttonOpenLogFile = new System.Windows.Forms.Button();
            this.buttonSelectLogPath = new System.Windows.Forms.Button();
            this.labelLogTheseMsgTypes = new System.Windows.Forms.Label();
            this.labelLogFilePath = new System.Windows.Forms.Label();
            this.textBoxLogPath = new System.Windows.Forms.TextBox();
            this.saveFileDialogLogging = new System.Windows.Forms.SaveFileDialog();
            this.pnlContent.SuspendLayout();
            this.pnlLogFileButtons.SuspendLayout();
            this.tblLogging.SuspendLayout();
            this.SuspendLayout();
            // 
            // pnlContent
            // 
            this.pnlContent.AutoSize = true;
            this.pnlContent.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
            this.pnlContent.ColumnCount = 1;
            this.pnlContent.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.pnlContent.Controls.Add(this.chkLogToCurrentDir, 0, 0);
            this.pnlContent.Controls.Add(this.labelLogFilePath, 0, 1);
            this.pnlContent.Controls.Add(this.textBoxLogPath, 0, 2);
            this.pnlContent.Controls.Add(this.pnlLogFileButtons, 0, 3);
            this.pnlContent.Controls.Add(this.labelLogTheseMsgTypes, 0, 4);
            this.pnlContent.Controls.Add(this.tblLogging, 0, 5);
            this.pnlContent.Location = new System.Drawing.Point(3, 3);
            this.pnlContent.MinimumSize = new System.Drawing.Size(601, 0);
            this.pnlContent.Name = "pnlContent";
            this.pnlContent.RowCount = 6;
            this.pnlContent.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.pnlContent.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.pnlContent.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.pnlContent.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.pnlContent.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.pnlContent.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.pnlContent.Size = new System.Drawing.Size(601, 150);
            this.pnlContent.TabIndex = 0;
            // 
            // pnlLogFileButtons
            // 
            this.pnlLogFileButtons.Anchor = System.Windows.Forms.AnchorStyles.Right;
            this.pnlLogFileButtons.AutoSize = true;
            this.pnlLogFileButtons.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
            this.pnlLogFileButtons.Controls.Add(this.buttonOpenLogFile);
            this.pnlLogFileButtons.Controls.Add(this.buttonSelectLogPath);
            this.pnlLogFileButtons.Controls.Add(this.buttonRestoreDefaultLogPath);
            this.pnlLogFileButtons.Margin = new System.Windows.Forms.Padding(0);
            this.pnlLogFileButtons.Name = "pnlLogFileButtons";
            this.pnlLogFileButtons.TabIndex = 3;
            this.pnlLogFileButtons.WrapContents = false;
            // 
            // tblLogging
            // 
            this.tblLogging.Anchor = System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
            this.tblLogging.AutoSize = true;
            this.tblLogging.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
            this.tblLogging.ColumnCount = 4;
            this.tblLogging.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 25F));
            this.tblLogging.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 25F));
            this.tblLogging.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 25F));
            this.tblLogging.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 25F));
            this.tblLogging.Controls.Add(this.chkLogDebugMsgs, 0, 0);
            this.tblLogging.Controls.Add(this.chkLogInfoMsgs, 1, 0);
            this.tblLogging.Controls.Add(this.chkLogWarningMsgs, 2, 0);
            this.tblLogging.Controls.Add(this.chkLogErrorMsgs, 3, 0);
            this.tblLogging.Name = "tblLogging";
            this.tblLogging.RowCount = 1;
            this.tblLogging.Margin = new System.Windows.Forms.Padding(0);
            this.tblLogging.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tblLogging.TabIndex = 5;
            // 
            // chkLogDebugMsgs
            // 
            this.chkLogDebugMsgs.AutoSize = true;
            this.chkLogDebugMsgs.Name = "chkLogDebugMsgs";
            this.chkLogDebugMsgs.Size = new System.Drawing.Size(58, 17);
            this.chkLogDebugMsgs.TabIndex = 0;
            this.chkLogDebugMsgs.Text = "Debug";
            this.chkLogDebugMsgs.UseVisualStyleBackColor = true;
            // 
            // chkLogInfoMsgs
            // 
            this.chkLogInfoMsgs.AutoSize = true;
            this.chkLogInfoMsgs.Name = "chkLogInfoMsgs";
            this.chkLogInfoMsgs.Size = new System.Drawing.Size(78, 17);
            this.chkLogInfoMsgs.TabIndex = 1;
            this.chkLogInfoMsgs.Text = "Information";
            this.chkLogInfoMsgs.UseVisualStyleBackColor = true;
            // 
            // chkLogWarningMsgs
            // 
            this.chkLogWarningMsgs.AutoSize = true;
            this.chkLogWarningMsgs.Name = "chkLogWarningMsgs";
            this.chkLogWarningMsgs.Size = new System.Drawing.Size(66, 17);
            this.chkLogWarningMsgs.TabIndex = 2;
            this.chkLogWarningMsgs.Text = "Warning";
            this.chkLogWarningMsgs.UseVisualStyleBackColor = true;
            // 
            // chkLogErrorMsgs
            // 
            this.chkLogErrorMsgs.AutoSize = true;
            this.chkLogErrorMsgs.Name = "chkLogErrorMsgs";
            this.chkLogErrorMsgs.Size = new System.Drawing.Size(48, 17);
            this.chkLogErrorMsgs.TabIndex = 3;
            this.chkLogErrorMsgs.Text = "Error";
            this.chkLogErrorMsgs.UseVisualStyleBackColor = true;
            // 
            // chkLogToCurrentDir
            // 
            this.chkLogToCurrentDir.AutoSize = true;
            this.chkLogToCurrentDir.Name = "chkLogToCurrentDir";
            this.chkLogToCurrentDir.Size = new System.Drawing.Size(153, 17);
            this.chkLogToCurrentDir.TabIndex = 0;
            this.chkLogToCurrentDir.Text = "Log to application directory";
            this.chkLogToCurrentDir.UseVisualStyleBackColor = true;
            this.chkLogToCurrentDir.CheckedChanged += new System.EventHandler(this.chkLogToCurrentDir_CheckedChanged);
            // 
            // buttonRestoreDefaultLogPath
            // 
            this.buttonRestoreDefaultLogPath.AutoSize = true;
            this.buttonRestoreDefaultLogPath.Name = "buttonRestoreDefaultLogPath";
            this.buttonRestoreDefaultLogPath.Size = new System.Drawing.Size(99, 23);
            this.buttonRestoreDefaultLogPath.TabIndex = 2;
            this.buttonRestoreDefaultLogPath.Text = "Use Default";
            this.buttonRestoreDefaultLogPath.UseVisualStyleBackColor = true;
            this.buttonRestoreDefaultLogPath.Click += new System.EventHandler(this.buttonRestoreDefaultLogPath_Click);
            // 
            // buttonOpenLogFile
            // 
            this.buttonOpenLogFile.AutoSize = true;
            this.buttonOpenLogFile.Name = "buttonOpenLogFile";
            this.buttonOpenLogFile.Size = new System.Drawing.Size(105, 23);
            this.buttonOpenLogFile.TabIndex = 0;
            this.buttonOpenLogFile.Text = "Open File";
            this.buttonOpenLogFile.UseVisualStyleBackColor = true;
            this.buttonOpenLogFile.Click += new System.EventHandler(this.buttonOpenLogFile_Click);
            // 
            // buttonSelectLogPath
            // 
            this.buttonSelectLogPath.AutoSize = true;
            this.buttonSelectLogPath.Name = "buttonSelectLogPath";
            this.buttonSelectLogPath.Size = new System.Drawing.Size(105, 23);
            this.buttonSelectLogPath.TabIndex = 1;
            this.buttonSelectLogPath.Text = "Choose Path";
            this.buttonSelectLogPath.UseVisualStyleBackColor = true;
            this.buttonSelectLogPath.Click += new System.EventHandler(this.buttonSelectLogPath_Click);
            // 
            // labelLogTheseMsgTypes
            // 
            this.labelLogTheseMsgTypes.AutoSize = true;
            this.labelLogTheseMsgTypes.Margin = new System.Windows.Forms.Padding(3, 6, 3, 0);
            this.labelLogTheseMsgTypes.Name = "labelLogTheseMsgTypes";
            this.labelLogTheseMsgTypes.Size = new System.Drawing.Size(130, 13);
            this.labelLogTheseMsgTypes.TabIndex = 4;
            this.labelLogTheseMsgTypes.Text = "Log these message types:";
            // 
            // labelLogFilePath
            // 
            this.labelLogFilePath.AutoSize = true;
            this.labelLogFilePath.Margin = new System.Windows.Forms.Padding(3, 6, 3, 0);
            this.labelLogFilePath.Name = "labelLogFilePath";
            this.labelLogFilePath.Size = new System.Drawing.Size(68, 13);
            this.labelLogFilePath.TabIndex = 1;
            this.labelLogFilePath.Text = "Log file path:";
            // 
            // textBoxLogPath
            // 
            this.textBoxLogPath.Anchor = System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
            this.textBoxLogPath.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this.textBoxLogPath.Name = "textBoxLogPath";
            this.textBoxLogPath.ReadOnly = true;
            this.textBoxLogPath.Size = new System.Drawing.Size(601, 20);
            this.textBoxLogPath.TabIndex = 2;
            // 
            // LoggingPage
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.pnlContent);
            this.Name = "LoggingPage";
            this.Size = new System.Drawing.Size(610, 489);
            this.tblLogging.ResumeLayout(false);
            this.tblLogging.PerformLayout();
            this.pnlLogFileButtons.ResumeLayout(false);
            this.pnlLogFileButtons.PerformLayout();
            this.pnlContent.ResumeLayout(false);
            this.pnlContent.PerformLayout();
            this.ResumeLayout(false);
            this.PerformLayout();

		}

        private System.Windows.Forms.SaveFileDialog saveFileDialogLogging;
        private System.Windows.Forms.Label labelLogFilePath;
        private System.Windows.Forms.TextBox textBoxLogPath;
        private System.Windows.Forms.Button buttonSelectLogPath;
        private System.Windows.Forms.Label labelLogTheseMsgTypes;
        private System.Windows.Forms.CheckBox chkLogErrorMsgs;
        private System.Windows.Forms.CheckBox chkLogWarningMsgs;
        private System.Windows.Forms.CheckBox chkLogInfoMsgs;
        private System.Windows.Forms.CheckBox chkLogDebugMsgs;
        private System.Windows.Forms.Button buttonOpenLogFile;
        private System.Windows.Forms.Button buttonRestoreDefaultLogPath;
        private System.Windows.Forms.CheckBox chkLogToCurrentDir;
        private System.Windows.Forms.TableLayoutPanel tblLogging;
        private System.Windows.Forms.TableLayoutPanel pnlContent;
        private System.Windows.Forms.FlowLayoutPanel pnlLogFileButtons;
    }
}
