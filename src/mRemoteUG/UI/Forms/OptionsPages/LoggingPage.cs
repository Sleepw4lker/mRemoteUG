using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;

namespace mRemoteUG.UI.Forms.OptionsPages;

public sealed partial class LoggingPage
{
    /// <summary>
    /// The path the user last chose for themselves, kept while the default location is in use
    /// so that turning the default back off restores it.
    /// </summary>
    private string _customLogPath = string.Empty;

    /// <summary>
    /// Set while LoadSettings is populating the controls, so that the handlers those setters
    /// fire do not treat them as edits made by the user.
    /// </summary>
    private bool _loadingSettings;

    public LoggingPage()
    {
        InitializeComponent();
    }

    /// <summary>What Open File runs. Replaced by tests, which open no program.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal LogFileOpener LogFile { get; set; } = new LogFileOpener();

    public override string PageName
    {
        get => Language.strLogging;
        set { }
    }

    public override void ApplyLanguage()
    {
        base.ApplyLanguage();

        chkLogDebugMsgs.Text = Language.strDebug;
        chkLogInfoMsgs.Text = Language.strInformations;
        chkLogWarningMsgs.Text = Language.strWarnings;
        chkLogErrorMsgs.Text = Language.strErrors;
        chkLogToCurrentDir.Text = Language.strLogToAppDir;
        labelLogFilePath.Text = Language.strLogFilePath;
        labelLogTheseMsgTypes.Text = Language.strLogTheseMessageTypes;
        buttonOpenLogFile.Text = Language.strOpenFile;
        buttonSelectLogPath.Text = Language.strChoosePath;
        buttonRestoreDefaultLogPath.Text = Language.strUseDefault;
    }

    public override void LoadSettings()
    {
        base.LoadSettings();

        // The checkbox is set last, and the whole block is guarded, because its CheckedChanged
        // handler rewrites the path box. Setting it first - as this used to - meant the handler
        // overwrote the stored path and the following line quietly put it back: the ordering
        // was load bearing without saying so.
        _loadingSettings = true;
        try
        {
            _customLogPath = Settings.Default.LogFilePath ?? string.Empty;
            textBoxLogPath.Text = Logger.EffectiveLogPath;
            chkLogToCurrentDir.Checked = Settings.Default.LogToApplicationDirectory;
        }
        finally
        {
            _loadingSettings = false;
        }

        // CheckedChanged does not fire when the stored value already matches the control default,
        // so the enabled state cannot be left to the handler alone.
        UpdateLogPathControlsEnabledState();

        chkLogDebugMsgs.Checked = Settings.Default.TextLogMessageWriterWriteDebugMsgs;
        chkLogInfoMsgs.Checked = Settings.Default.TextLogMessageWriterWriteInfoMsgs;
        chkLogWarningMsgs.Checked = Settings.Default.TextLogMessageWriterWriteWarningMsgs;
        chkLogErrorMsgs.Checked = Settings.Default.TextLogMessageWriterWriteErrorMsgs;
    }

    public override void SaveSettings()
    {
        Settings.Default.LogToApplicationDirectory = chkLogToCurrentDir.Checked;
        // The custom path is kept even while the default location is in use, so that turning
        // the default off later gives the user their path back instead of nothing.
        Settings.Default.LogFilePath = chkLogToCurrentDir.Checked
            ? _customLogPath
            : textBoxLogPath.Text;
        // EffectiveLogPath rather than LogFilePath: applying the path box unconditionally
        // pointed the running log at somewhere the next startup would not have chosen.
        Logger.Instance.SetLogPath(Logger.EffectiveLogPath);
        Settings.Default.TextLogMessageWriterWriteDebugMsgs = chkLogDebugMsgs.Checked;
        Settings.Default.TextLogMessageWriterWriteInfoMsgs = chkLogInfoMsgs.Checked;
        Settings.Default.TextLogMessageWriterWriteWarningMsgs = chkLogWarningMsgs.Checked;
        Settings.Default.TextLogMessageWriterWriteErrorMsgs = chkLogErrorMsgs.Checked;
    }

    [SuppressMessage("Style", "IDE1006", Justification = "The name is wired in LoggingPage.Designer.cs.")]
    private void buttonSelectLogPath_Click(object sender, System.EventArgs e)
    {
        string currentFile = textBoxLogPath.Text;
        string? currentDirectory = Path.GetDirectoryName(currentFile);
        saveFileDialogLogging.Title = Language.strChooseLogPath;
        saveFileDialogLogging.Filter = @"Log file|*.log";
        saveFileDialogLogging.InitialDirectory = currentDirectory;
        saveFileDialogLogging.FileName = currentFile;
        DialogResult dialogResult = saveFileDialogLogging.ShowDialog();
        if (dialogResult != DialogResult.OK)
        {
            return;
        }

        textBoxLogPath.Text = saveFileDialogLogging.FileName;
    }

    [SuppressMessage("Style", "IDE1006", Justification = "The name is wired in LoggingPage.Designer.cs.")]
    private void buttonRestoreDefaultLogPath_Click(object sender, System.EventArgs e)
    {
        textBoxLogPath.Text = Logger.DefaultLogPath;
    }

    [SuppressMessage("Style", "IDE1006", Justification = "The name is wired in LoggingPage.Designer.cs.")]
    private void buttonOpenLogFile_Click(object sender, System.EventArgs e)
    {
        LogFile.Open();
    }

    [SuppressMessage("Style", "IDE1006", Justification = "The name is wired in LoggingPage.Designer.cs.")]
    private void chkLogToCurrentDir_CheckedChanged(object sender, System.EventArgs e)
    {
        UpdateLogPathControlsEnabledState();
        if (_loadingSettings)
        {
            return;
        }

        if (chkLogToCurrentDir.Checked)
        {
            // Remember what the user had. Both transitions used to overwrite the box with the
            // default path, so unticking silently discarded the path they had chosen.
            _customLogPath = textBoxLogPath.Text;
            textBoxLogPath.Text = Logger.DefaultLogPath;
        }
        else if (!string.IsNullOrWhiteSpace(_customLogPath))
        {
            textBoxLogPath.Text = _customLogPath;
        }
    }

    private void UpdateLogPathControlsEnabledState()
    {
        buttonSelectLogPath.Enabled = !chkLogToCurrentDir.Checked;
        buttonRestoreDefaultLogPath.Enabled = !chkLogToCurrentDir.Checked;
    }
}
