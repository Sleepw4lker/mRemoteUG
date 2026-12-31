using mRemoteUG.App;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Tools;
using mRemoteUG.UI.Forms;


namespace mRemoteUG.Config.Settings;

public class SettingsLoader
{
    private readonly MessageCollector _messageCollector;

    private FrmMain MainForm { get; }


    public SettingsLoader(
        FrmMain mainForm,
        MessageCollector messageCollector)
    {
        ArgumentNullException.ThrowIfNull(mainForm);

        ArgumentNullException.ThrowIfNull(messageCollector);

        MainForm = mainForm;
        _messageCollector = messageCollector;
    }

    #region Public Methods
    public void LoadSettings()
    {
        try
        {
            EnsureSettingsAreSavedInNewestVersion();
            RemoveStoredDefaultPasswords();
            ProtectDefaultCredentialsPassword();

            SetPuttyPath();
            SetApplicationWindowPositionAndSize();

            SetShowSystemTrayIcon();
            SetAutoSave();
        }
        catch (Exception ex)
        {
            _messageCollector.AddExceptionMessage("Loading settings failed", ex);
        }
    }

    /// <summary>
    /// Maximizes the main window, or makes it full screen, if that is how it was left.
    /// </summary>
    /// <remarks>
    /// Kept apart from <see cref="LoadSettings"/> because it is what shows the window. A form
    /// in Normal state stays hidden until its Load handler returns, but assigning
    /// <see cref="Form.WindowState"/> once the handle exists calls ShowWindow at once. Done
    /// early in Load, that put the window on screen at its restored size while the rest of Load
    /// was still building it. FrmMain calls this last, once the window is fully laid out, so the
    /// window appears once and already at its final size.
    /// <para>
    /// Setting the state before the handle exists does not help: a form created maximized is
    /// already visible when Load starts. Measured in both cases; see the platform findings.
    /// </para>
    /// <para>
    /// Full screen comes after the maximize because it records the state it returns to.
    /// </para>
    /// </remarks>
    public void ApplyWindowState()
    {
        try
        {
            if (mRemoteUG.Settings.Default.MainFormState == FormWindowState.Maximized)
            {
                MainForm.WindowState = FormWindowState.Maximized;
            }

            SetKioskMode();
        }
        catch (Exception ex)
        {
            _messageCollector.AddExceptionMessage("Restoring the window state failed", ex);
        }
    }

    private static void SetPuttyPath()
    {
        // mRemoteUG no longer ships PuTTY; PuttyPathProvider resolves the user's copy.
        PuttyBase.PuttyPath = PuttyPathProvider.ResolvedPath;
    }

    /// <summary>
    /// Puts the window back at the position and size it had in Normal state.
    /// </summary>
    /// <remarks>
    /// Position and size only. Maximized is applied later, by <see cref="ApplyWindowState"/>.
    /// </remarks>
    private void SetApplicationWindowPositionAndSize()
    {
        if (mRemoteUG.Settings.Default.MainFormState == FormWindowState.Normal)
        {
            if (!mRemoteUG.Settings.Default.MainFormLocation.IsEmpty)
            {
                MainForm.Location = mRemoteUG.Settings.Default.MainFormLocation;
            }

            if (!mRemoteUG.Settings.Default.MainFormSize.IsEmpty)
            {
                MainForm.Size = MainFormPlacement.RescaleSavedSize(
                    mRemoteUG.Settings.Default.MainFormSize,
                    mRemoteUG.Settings.Default.MainFormLocation,
                    mRemoteUG.Settings.Default.MainFormDpi,
                    MainFormPlacement.DpiForPoint);
            }
        }
        else
        {
            if (!mRemoteUG.Settings.Default.MainFormRestoreLocation.IsEmpty)
            {
                MainForm.Location = mRemoteUG.Settings.Default.MainFormRestoreLocation;
            }

            if (!mRemoteUG.Settings.Default.MainFormRestoreSize.IsEmpty)
            {
                MainForm.Size = MainFormPlacement.RescaleSavedSize(
                    mRemoteUG.Settings.Default.MainFormRestoreSize,
                    mRemoteUG.Settings.Default.MainFormRestoreLocation,
                    mRemoteUG.Settings.Default.MainFormDpi,
                    MainFormPlacement.DpiForPoint);
            }
        }

        // Make sure the form is visible on the screen. The screen is read first, as it always was:
        // reading Handle can create the window, and with it a DPI rescale that changes Bounds.
        Rectangle screenBounds = Screen.FromHandle(MainForm.Handle).Bounds;
        MainForm.Location = MainFormPlacement.KeepOnScreen(MainForm.Bounds, screenBounds);
    }

    private void SetAutoSave()
    {
        if (mRemoteUG.Settings.Default.AutoSaveEveryMinutes <= 0)
        {
            return;
        }

        MainForm.tmrAutoSave.Interval = mRemoteUG.Settings.Default.AutoSaveEveryMinutes * 60000;
        MainForm.tmrAutoSave.Enabled = true;
    }

    private void SetKioskMode()
    {
        if (!mRemoteUG.Settings.Default.MainFormKiosk)
        {
            return;
        }

        MainForm.Fullscreen.Value = true;
    }

    private static void SetShowSystemTrayIcon()
    {
        if (mRemoteUG.Settings.Default.ShowSystemTrayIcon)
        {
            Runtime.NotificationAreaIcon = new NotificationAreaIcon();
        }
    }

    private void EnsureSettingsAreSavedInNewestVersion()
    {
        if (!mRemoteUG.Settings.Default.DoUpgrade)
        {
            return;
        }

        try
        {
            mRemoteUG.Settings.Default.Save();
            mRemoteUG.Settings.Default.Upgrade();
        }
        catch (Exception ex)
        {
            _messageCollector.AddExceptionMessage("Settings.Upgrade() failed", ex);
        }
        mRemoteUG.Settings.Default.DoUpgrade = false;
    }

    /// <summary>
    /// Overwrites a default connection password an earlier version left in user.config (#316).
    /// </summary>
    /// <remarks>
    /// After the upgrade, which copies the previous version's values into this version's file. The
    /// value itself is never logged.
    /// </remarks>
    private void RemoveStoredDefaultPasswords()
    {
        if (!StoredDefaultPasswords.Clear(mRemoteUG.Settings.Default))
        {
            return;
        }

        try
        {
            mRemoteUG.Settings.Default.Save();
            _messageCollector.AddMessage(
                MessageClass.InformationMsg,
                "Removed a default connection password that was stored unencrypted in user.config.");
        }
        catch (Exception ex)
        {
            _messageCollector.AddExceptionMessage("Removing the stored default connection passwords failed", ex);
        }
    }

    /// <summary>
    /// Stores an old <c>"mR3m"</c> default-credentials password again with DPAPI, once (#315).
    /// </summary>
    /// <remarks>
    /// After the upgrade, like <see cref="RemoveStoredDefaultPasswords"/>. The value itself is
    /// never logged.
    /// </remarks>
    private void ProtectDefaultCredentialsPassword()
    {
        DefaultCredentials.Conversion result = DefaultCredentials.ConvertLegacy(mRemoteUG.Settings.Default);
        if (result == DefaultCredentials.Conversion.None)
        {
            return;
        }

        try
        {
            mRemoteUG.Settings.Default.Save();
            _messageCollector.AddMessage(
                MessageClass.InformationMsg,
                result == DefaultCredentials.Conversion.Converted
                    ? "Protected the default credentials password with Windows data protection."
                    : "Cleared the default credentials password: "
                      + "it was stored in an old format that could not be read.");
        }
        catch (Exception ex)
        {
            _messageCollector.AddExceptionMessage("Saving the converted default credentials password failed", ex);
        }
    }
    #endregion
}
