using mRemoteUG.Config.Putty;
using mRemoteUG.Connection;
using mRemoteUG.UI.Forms;
// ReSharper disable ArrangeAccessorOwnerBody

namespace mRemoteUG.App;

public static class Shutdown
{
    public static void Quit()
    {
        Quit(FrmMain.Default);
    }

    /// <remarks>
    /// Only closes. The single-instance lock is released by the form's own close, which a
    /// "No" to the exit confirmation cancels; releasing it here, after <c>Close()</c> returned,
    /// let a second instance start while this one stayed open. See
    /// <see cref="SingleInstanceLock.ReleaseWhenClosed"/>.
    /// </remarks>
    internal static void Quit(Form mainForm)
    {
        mainForm.Close();
    }

    /// <summary>
    /// The save at exit, made while the exit can still be called off: says whether the exit may
    /// go ahead.
    /// </summary>
    /// <param name="connectionsService">The service that saves the connections file.</param>
    /// <param name="saveOnExit">Options' "save connections on exit".</param>
    /// <param name="closeReason">Why the main window is closing.</param>
    /// <param name="exitAnyway">Asks the user whether to exit although the save failed.</param>
    internal static bool SaveConnectionsBeforeExit(
        ConnectionsService connectionsService,
        bool saveOnExit,
        CloseReason closeReason,
        Func<bool> exitAnyway)
    {
        ArgumentNullException.ThrowIfNull(connectionsService);
        ArgumentNullException.ThrowIfNull(exitAnyway);

        // Running without a connections file (#463) there is no file to save to, whatever
        // saveOnExit says: unsaved edits are asked about, as Open Connection File asks about a loaded file.
        // Windows logging off or shutting down is not held up by a question, as below.
        if (connectionsService.IsRunningWithoutFile)
        {
            return closeReason == CloseReason.WindowsShutDown
                || Runtime.SaveFirstWithoutFile(connectionsService, "exit");
        }

        if (!saveOnExit)
        {
            return true;
        }

        // The box about a failed save waits for the question below: it is shown when the user stays,
        // and not at all when the application goes
        using IDisposable afterTheQuestion = Runtime.MessageCollector.HoldMessageBoxes();
        if (connectionsService.SaveConnections() != ConnectionsSaveResult.Failed)
        {
            return true;
        }

        // Windows is logging off or shutting down: a question would hold that up, and Windows
        // ends the process soon anyway. The save has reported the failure.
        if (closeReason == CloseReason.WindowsShutDown)
        {
            return true;
        }

        return exitAnyway();
    }

    /// <remarks>
    /// The connections are saved before this, by <see cref="SaveConnectionsBeforeExit"/>, while
    /// the exit can still be called off.
    /// </remarks>
    public static void Cleanup(FrmMain frmMain)
    {
        try
        {
            StopPuttySessionWatcher();
            DisposeNotificationAreaIcon();
            SaveSettings(frmMain);
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(Language.strSettingsCouldNotBeSavedOrTrayDispose, ex);
        }
    }

    private static void StopPuttySessionWatcher()
    {
        PuttySessionsManager.Instance.StopWatcher();
    }

    private static void DisposeNotificationAreaIcon()
    {
        if (Runtime.NotificationAreaIcon != null && Runtime.NotificationAreaIcon.Disposed == false)
        {
            Runtime.NotificationAreaIcon.Dispose();
        }
    }

    private static void SaveSettings(FrmMain frmMain)
    {
        Config.Settings.SettingsSaver.SaveSettings(frmMain);
    }

}
