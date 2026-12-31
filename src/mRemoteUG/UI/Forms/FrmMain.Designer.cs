namespace mRemoteUG.UI.Forms
{
	public partial class FrmMain : System.Windows.Forms.Form
	{
		
		//Form overrides dispose to clean up the component list.
		[System.Diagnostics.DebuggerNonUserCode()]
        protected override void Dispose(bool disposing)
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
		
		//NOTE: The following procedure is required by the Windows Form Designer
		//It can be modified using the Windows Form Designer.
		//Do not modify it using the code editor.
		[System.Diagnostics.DebuggerStepThrough()]
        private void InitializeComponent()
		{
            this.components = new System.ComponentModel.Container();
            this.msMain = new mRemoteUG.UI.TitleBar.TitleBarMenu();
            this.titleBar = new mRemoteUG.UI.TitleBar.TitleBarStrip();
            this.mainMenu = new mRemoteUG.UI.Menu.AppMenu();
            this.pnlContent = new System.Windows.Forms.Panel();
            this.tmrAutoSave = new System.Windows.Forms.Timer(this.components);
            this.msMain.SuspendLayout();
            this.SuspendLayout();
            //
            // msMain
            // 
            this.msMain.Anchor = System.Windows.Forms.AnchorStyles.None;
            this.msMain.Dock = System.Windows.Forms.DockStyle.None;
            this.msMain.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.mainMenu});
            this.msMain.Location = new System.Drawing.Point(0, 0);
            this.msMain.Name = "msMain";
            this.msMain.Padding = new System.Windows.Forms.Padding(2, 2, 0, 2);
            this.msMain.Size = new System.Drawing.Size(1129, 24);
            this.msMain.TabIndex = 0;
            this.msMain.Text = "Main Toolbar";
            // 
            // mainMenu
            // 
            this.mainMenu.AccessibleName = Language.strMainMenu;
            this.mainMenu.Name = "mMenMain";
            this.mainMenu.Size = new System.Drawing.Size(28, 20);
            this.mainMenu.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
            this.mainMenu.Image = Resources.More;
            this.mainMenu.Text = Language.strMainMenu;
            // 
            // titleBar
            //
            this.titleBar.Controls.Add(this.msMain);
            this.titleBar.Dock = System.Windows.Forms.DockStyle.Top;
            this.titleBar.Location = new System.Drawing.Point(0, 0);
            this.titleBar.Name = "titleBar";
            this.titleBar.Size = new System.Drawing.Size(1129, 40);
            this.titleBar.TabIndex = 0;
            //
            // pnlContent
            //
            // Holds everything below the title bar: the window with the pages of the Tabs.
            this.pnlContent.Dock = System.Windows.Forms.DockStyle.Fill;
            this.pnlContent.Location = new System.Drawing.Point(0, 24);
            this.pnlContent.Name = "pnlContent";
            this.pnlContent.Size = new System.Drawing.Size(1129, 547);
            this.pnlContent.TabIndex = 17;
            //
            // tmrAutoSave
            // 
            this.tmrAutoSave.Interval = 10000;
            this.tmrAutoSave.Tick += new System.EventHandler(this.tmrAutoSave_Tick);
            // 
            // FrmMain
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(1129, 571);
            // Docking runs from the last control added to the first: the title bar takes the top,
            // the content panel what is left.
            this.Controls.Add(this.pnlContent);
            this.Controls.Add(this.titleBar);
            this.MainMenuStrip = this.msMain;
            this.MinimumSize = new System.Drawing.Size(400, 400);
            this.Name = "FrmMain";
            this.Text = "mRemoteUG";
            this.FormClosing += new System.Windows.Forms.FormClosingEventHandler(this.frmMain_FormClosing);
            this.Load += new System.EventHandler(this.frmMain_Load);
            this.ResizeBegin += new System.EventHandler(this.frmMain_ResizeBegin);
            this.ResizeEnd += new System.EventHandler(this.frmMain_ResizeEnd);
            this.Resize += new System.EventHandler(this.frmMain_Resize);
            this.msMain.ResumeLayout(false);
            this.msMain.PerformLayout();
            this.ResumeLayout(false);
            this.PerformLayout();

		}
		internal TitleBar.TitleBarMenu msMain;
		internal System.Windows.Forms.Panel pnlContent;
		internal System.Windows.Forms.Timer tmrAutoSave;
        private System.ComponentModel.IContainer components;
        internal mRemoteUG.UI.TitleBar.TitleBarStrip titleBar;
        internal Menu.AppMenu mainMenu;
        //theming support
    }
}
