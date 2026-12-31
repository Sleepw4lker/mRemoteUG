namespace mRemoteUG.Tools
{
    public partial class ReconnectGroup : System.Windows.Forms.UserControl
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
		[System.Diagnostics.DebuggerStepThrough()]
        private void InitializeComponent()
		{
			this.components = new System.ComponentModel.Container();
			this.grpDisconnected = new System.Windows.Forms.GroupBox();
			this.pnlContent = new System.Windows.Forms.TableLayoutPanel();
			this.lblReason = new System.Windows.Forms.Label();
			this.lblHint = new System.Windows.Forms.Label();
			this.pnlServerStatus = new System.Windows.Forms.FlowLayoutPanel();
			this.lblServerStatus = new System.Windows.Forms.Label();
			this.pbServerStatus = new System.Windows.Forms.PictureBox();
			this.lblAnimation = new System.Windows.Forms.Label();
			this.chkReconnectWhenReady = new System.Windows.Forms.CheckBox();
			this.btnClose = new System.Windows.Forms.Button();
			this.btnClose.Click += new System.EventHandler(this.btnClose_Click);
			this.chkReconnectWhenReady.CheckedChanged += new System.EventHandler(this.chkReconnectWhenReady_CheckedChanged);
			this.tmrAnimation = new System.Windows.Forms.Timer(this.components);
			this.tmrAnimation.Tick += new System.EventHandler(this.tmrAnimation_Tick);
			this.grpDisconnected.SuspendLayout();
			this.pnlContent.SuspendLayout();
			this.pnlServerStatus.SuspendLayout();
			((System.ComponentModel.ISupportInitialize) this.pbServerStatus).BeginInit();
			this.SuspendLayout();
			//
			//grpDisconnected
			//
			this.grpDisconnected.Controls.Add(this.pnlContent);
			this.grpDisconnected.AutoSize = true;
			this.grpDisconnected.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
			this.grpDisconnected.Dock = System.Windows.Forms.DockStyle.Fill;
			this.grpDisconnected.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
			this.grpDisconnected.Name = "grpDisconnected";
			this.grpDisconnected.TabIndex = 0;
			this.grpDisconnected.TabStop = false;
			//
			//pnlContent
			//
			this.pnlContent.AutoSize = true;
			this.pnlContent.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
			this.pnlContent.ColumnCount = 1;
			this.pnlContent.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle());
			this.pnlContent.Controls.Add(this.lblReason, 0, 0);
			this.pnlContent.Controls.Add(this.lblHint, 0, 1);
			this.pnlContent.Controls.Add(this.pnlServerStatus, 0, 2);
			this.pnlContent.Controls.Add(this.chkReconnectWhenReady, 0, 3);
			this.pnlContent.Controls.Add(this.btnClose, 0, 4);
			this.pnlContent.Dock = System.Windows.Forms.DockStyle.Fill;
			this.pnlContent.Name = "pnlContent";
			this.pnlContent.Padding = new System.Windows.Forms.Padding(6);
			this.pnlContent.RowCount = 5;
			this.pnlContent.RowStyles.Add(new System.Windows.Forms.RowStyle());
			this.pnlContent.RowStyles.Add(new System.Windows.Forms.RowStyle());
			this.pnlContent.RowStyles.Add(new System.Windows.Forms.RowStyle());
			this.pnlContent.RowStyles.Add(new System.Windows.Forms.RowStyle());
			this.pnlContent.RowStyles.Add(new System.Windows.Forms.RowStyle());
			this.pnlContent.TabIndex = 0;
			//
			//lblReason
			//
			this.lblReason.AutoEllipsis = true;
			this.lblReason.AutoSize = true;
			this.lblReason.Margin = new System.Windows.Forms.Padding(3, 3, 3, 9);
			this.lblReason.Name = "lblReason";
			this.lblReason.TabIndex = 0;
			this.lblReason.UseMnemonic = false;
			//
			//lblHint
			//
			this.lblHint.AutoSize = true;
			this.lblHint.Margin = new System.Windows.Forms.Padding(3, 3, 3, 9);
			this.lblHint.Name = "lblHint";
			this.lblHint.TabIndex = 1;
			this.lblHint.UseMnemonic = false;
			this.lblHint.Visible = false;
			//
			//pnlServerStatus
			//
			this.pnlServerStatus.AutoSize = true;
			this.pnlServerStatus.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
			this.pnlServerStatus.Controls.Add(this.lblServerStatus);
			this.pnlServerStatus.Controls.Add(this.pbServerStatus);
			this.pnlServerStatus.Controls.Add(this.lblAnimation);
			this.pnlServerStatus.Margin = new System.Windows.Forms.Padding(0);
			this.pnlServerStatus.Name = "pnlServerStatus";
			this.pnlServerStatus.TabIndex = 2;
			this.pnlServerStatus.WrapContents = false;
			//
			//lblServerStatus
			//
			this.lblServerStatus.Anchor = System.Windows.Forms.AnchorStyles.Left;
			this.lblServerStatus.AutoSize = true;
			this.lblServerStatus.Name = "lblServerStatus";
			this.lblServerStatus.TabIndex = 0;
			//
			//pbServerStatus
			//
			this.pbServerStatus.Anchor = System.Windows.Forms.AnchorStyles.Left;
			this.pbServerStatus.Image = Resources.HostStatus_Check;
			this.pbServerStatus.Name = "pbServerStatus";
			this.pbServerStatus.Size = new System.Drawing.Size(16, 16);
			this.pbServerStatus.SizeMode = System.Windows.Forms.PictureBoxSizeMode.AutoSize;
			this.pbServerStatus.TabIndex = 1;
			this.pbServerStatus.TabStop = false;
			//
			//lblAnimation
			//
			this.lblAnimation.Anchor = System.Windows.Forms.AnchorStyles.Left;
			this.lblAnimation.Name = "lblAnimation";
			this.lblAnimation.Size = new System.Drawing.Size(32, 17);
			this.lblAnimation.TabIndex = 2;
			//
			//chkReconnectWhenReady
			//
			this.chkReconnectWhenReady.AutoSize = true;
			this.chkReconnectWhenReady.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
			this.chkReconnectWhenReady.Name = "chkReconnectWhenReady";
			this.chkReconnectWhenReady.TabIndex = 3;
			this.chkReconnectWhenReady.UseVisualStyleBackColor = true;
			//
			//btnClose
			//
			this.btnClose.Anchor = System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
			this.btnClose.AutoSize = true;
			this.btnClose.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
			this.btnClose.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
			this.btnClose.MinimumSize = new System.Drawing.Size(159, 23);
			this.btnClose.Name = "btnClose";
			this.btnClose.TabIndex = 4;
			this.btnClose.UseVisualStyleBackColor = true;
			//
			//tmrAnimation
			//
			this.tmrAnimation.Enabled = true;
			this.tmrAnimation.Interval = 200;
			//
			//ReconnectGroup
			//
			this.AutoScaleDimensions = new System.Drawing.SizeF((float) (6.0F), (float) (13.0F));
			this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
			this.BackColor = System.Drawing.SystemColors.Control;
			this.ForeColor = System.Drawing.SystemColors.ControlText;
			this.Controls.Add(this.grpDisconnected);
			this.Name = "ReconnectGroup";
			this.Padding = new System.Windows.Forms.Padding(6);
			this.Size = new System.Drawing.Size(228, 138);
			((System.ComponentModel.ISupportInitialize) this.pbServerStatus).EndInit();
			this.pnlServerStatus.ResumeLayout(false);
			this.pnlServerStatus.PerformLayout();
			this.pnlContent.ResumeLayout(false);
			this.pnlContent.PerformLayout();
			this.grpDisconnected.ResumeLayout(false);
			this.grpDisconnected.PerformLayout();
			this.ResumeLayout(false);
			this.PerformLayout();
		}
		internal System.Windows.Forms.GroupBox grpDisconnected;
		internal System.Windows.Forms.TableLayoutPanel pnlContent;
		internal System.Windows.Forms.Label lblReason;
		internal System.Windows.Forms.Label lblHint;
		internal System.Windows.Forms.FlowLayoutPanel pnlServerStatus;
		internal System.Windows.Forms.Button btnClose;
		internal System.Windows.Forms.Label lblServerStatus;
		internal System.Windows.Forms.CheckBox chkReconnectWhenReady;
		internal System.Windows.Forms.PictureBox pbServerStatus;
		internal System.Windows.Forms.Timer tmrAnimation;
		internal System.Windows.Forms.Label lblAnimation;
	}
}
