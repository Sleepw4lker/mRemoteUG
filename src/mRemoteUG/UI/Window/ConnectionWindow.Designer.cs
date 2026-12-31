using System;
using System.Drawing;
using System.Windows.Forms;


namespace mRemoteUG.UI.Window
{
    public partial class ConnectionWindow
    {
        internal ContextMenuStrip cmenTab;
        private System.ComponentModel.Container components;
        private ToolStripMenuItem cmenTabFullscreen;
        private ToolStripSeparator cmenTabSep1;
        private ToolStripMenuItem cmenTabRenameTab;
        private ToolStripMenuItem cmenTabDuplicateTab;
        private ToolStripMenuItem cmenTabDisconnect;
        private ToolStripMenuItem cmenTabCloseOtherTabs;
        private ToolStripMenuItem cmenTabSmartSize;
        internal ToolStripMenuItem cmenTabReconnect;
        private ToolStripSeparator ToolStripSeparator1;
        private ToolStripMenuItem cmenTabPuttySettings;


        // Form overrides dispose to clean up the component list. Every other designer type in this
        // tree has this; this one did not, so cmenTab - a ContextMenuStrip with
        // image-bearing items - and everything else in the container outlived the panel. Form.Dispose
        // does not reach the container on its own.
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

        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            Pages = new mRemoteUG.UI.Layout.SessionPages();
            cmenTab = new ContextMenuStrip(components);
            cmenTabFullscreen = new ToolStripMenuItem();
            cmenTabSmartSize = new ToolStripMenuItem();
            ToolStripSeparator1 = new ToolStripSeparator();
            cmenTabSep1 = new ToolStripSeparator();
            cmenTabRenameTab = new ToolStripMenuItem();
            cmenTabDuplicateTab = new ToolStripMenuItem();
            cmenTabReconnect = new ToolStripMenuItem();
            cmenTabDisconnect = new ToolStripMenuItem();
            cmenTabCloseOtherTabs = new ToolStripMenuItem();
            cmenTabPuttySettings = new ToolStripMenuItem();
            cmenTab.SuspendLayout();
            SuspendLayout();
            //
            //Pages
            //
            // Docked, not anchored: the font-based autoscale of a DPI change scaled an anchored
            // control past the window it sits in. See ConnectionWindowFontScalingTests.
            Pages.Dock = DockStyle.Fill;
            Pages.Name = "Pages";
            Pages.TabIndex = 0;
            //
            //cmenTab
            //
            cmenTab.Items.AddRange(new ToolStripItem[]
            {
                cmenTabFullscreen,
                cmenTabSmartSize,
                ToolStripSeparator1,
                cmenTabPuttySettings,
                cmenTabSep1,
                cmenTabRenameTab,
                cmenTabDuplicateTab,
                cmenTabReconnect,
                cmenTabDisconnect,
                cmenTabCloseOtherTabs
            });
            cmenTab.Name = "cmenTab";
            cmenTab.Size = new Size(202, 346);
            //
            //cmenTabFullscreen
            //
            cmenTabFullscreen.Image = Resources.arrow_out;
            cmenTabFullscreen.Name = "cmenTabFullscreen";
            cmenTabFullscreen.Size = new Size(201, 22);
            cmenTabFullscreen.Text = @"Fullscreen (RDP)";
            //
            //cmenTabSmartSize
            //
            cmenTabSmartSize.Image = Resources.SmartSize;
            cmenTabSmartSize.Name = "cmenTabSmartSize";
            cmenTabSmartSize.Size = new Size(201, 22);
            cmenTabSmartSize.Text = @"SmartSize (RDP/VNC)";
            //
            //ToolStripSeparator1
            //
            ToolStripSeparator1.Name = "ToolStripSeparator1";
            ToolStripSeparator1.Size = new Size(198, 6);
            //
            //cmenTabSep1
            //
            cmenTabSep1.Name = "cmenTabSep1";
            cmenTabSep1.Size = new Size(198, 6);
            //
            //cmenTabRenameTab
            //
            cmenTabRenameTab.Image = Resources.Rename;
            cmenTabRenameTab.Name = "cmenTabRenameTab";
            cmenTabRenameTab.Size = new Size(201, 22);
            cmenTabRenameTab.Text = @"Rename Tab";
            //
            //cmenTabDuplicateTab
            //
            cmenTabDuplicateTab.Name = "cmenTabDuplicateTab";
            cmenTabDuplicateTab.Size = new Size(201, 22);
            cmenTabDuplicateTab.Text = @"Duplicate Tab";
            //
            //cmenTabReconnect
            //
            cmenTabReconnect.Image = Resources.Refresh;
            cmenTabReconnect.Name = "cmenTabReconnect";
            cmenTabReconnect.Size = new Size(201, 22);
            cmenTabReconnect.Text = @"Reconnect";
            //
            //cmenTabDisconnect
            //
            cmenTabDisconnect.Image = Resources.Pause;
            cmenTabDisconnect.Name = "cmenTabDisconnect";
            cmenTabDisconnect.Size = new Size(201, 22);
            cmenTabDisconnect.Text = @"Disconnect";
            //
            //cmenTabCloseOtherTabs
            //
            cmenTabCloseOtherTabs.Name = "cmenTabCloseOtherTabs";
            cmenTabCloseOtherTabs.Size = new Size(201, 22);
            cmenTabCloseOtherTabs.Text = @"Close Other Tabs";
            //
            //cmenTabPuttySettings
            //
            cmenTabPuttySettings.Name = "cmenTabPuttySettings";
            cmenTabPuttySettings.Size = new Size(201, 22);
            cmenTabPuttySettings.Text = @"PuTTY Settings";
            //
            //Connection
            //
            // Segoe UI 8.25pt measures 6x13 at 96 DPI, which is the baseline this layout was
            // authored against, so the factor is 1.0 at 100% and the DPI ratio above it.
            AutoScaleDimensions = new SizeF(6F, 13F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(632, 453);
            Controls.Add(Pages);
            Name = "Connection";
            Text = @"UI.Window.Connection";
            cmenTab.ResumeLayout(false);
            ResumeLayout(false);
        }
    }
}