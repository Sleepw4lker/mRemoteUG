using mRemoteUG.App;
using mRemoteUG.Tools;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.Window;

namespace mRemoteUG.Config.Settings;

public static class SettingsSaver
{
    public static void SaveSettings(FrmMain frmMain)
    {
        try
        {
            var windowPlacement = new WindowPlacement(FrmMain.Default);
            if (frmMain.WindowState == FormWindowState.Minimized & windowPlacement.RestoreToMaximized)
            {
                frmMain.Opacity = 0;
                frmMain.WindowState = FormWindowState.Maximized;
            }

            mRemoteUG.Settings.Default.MainFormLocation = frmMain.Location;
            mRemoteUG.Settings.Default.MainFormSize = frmMain.Size;

            // These are physical pixels, and under per-monitor DPI awareness that means they
            // are only meaningful alongside the DPI they were measured at. Without this, a
            // window sized on a 200% display reopens at twice the size on a 100% one.
            mRemoteUG.Settings.Default.MainFormDpi = frmMain.DeviceDpi;

            if (frmMain.WindowState != FormWindowState.Normal)
            {
                mRemoteUG.Settings.Default.MainFormRestoreLocation = frmMain.RestoreBounds.Location;
                mRemoteUG.Settings.Default.MainFormRestoreSize = frmMain.RestoreBounds.Size;
            }

            mRemoteUG.Settings.Default.MainFormState = frmMain.WindowState;

            if (frmMain.Fullscreen != null)
            {
                mRemoteUG.Settings.Default.MainFormKiosk = frmMain.Fullscreen.Value;
            }

            mRemoteUG.Settings.Default.FirstStart = false;
            mRemoteUG.Settings.Default.ResetPanels = false;
            mRemoteUG.Settings.Default.NoReconnect = false;

            if (Runtime.SessionWindow?.Pages.TreeTab is TreeTabPage treeTab)
            {
                ConnectionsTabSettings.Save(treeTab);
            }

            mRemoteUG.Settings.Default.Save();

        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("Saving settings failed", ex);
        }
    }
}
