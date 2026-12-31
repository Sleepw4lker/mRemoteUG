using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.Config.Connections;
using mRemoteUG.Connection;
using mRemoteUG.Security;
using mRemoteUG.Security.KeyDerivation;
using mRemoteUG.Tree;

namespace mRemoteUG.UI.Forms.OptionsPages;

/// <summary>
/// Options &gt; Security: the connections file's format for new files, the upgrade policy for 2.9
/// files, the 3.0 strength and encryption scope, and the 2.9 settings (ADR-0051).
/// </summary>
public sealed partial class SecurityPage : OptionsPage
{
    /// <summary>The format setting of each entry of the format list, in its order.</summary>
    private static readonly string[] s_formats = [EncryptionProfile.ConfVersion30, EncryptionProfile.ConfVersion29];

    /// <summary>The policy of each entry of the upgrade policy list, in its order.</summary>
    private static readonly ConnectionsFileUpgradePolicy[] s_policies =
    [
        ConnectionsFileUpgradePolicy.Ask,
        ConnectionsFileUpgradePolicy.Automatically,
        ConnectionsFileUpgradePolicy.Never,
    ];

    private readonly ConnectionsService _connectionsService;

    // What LoadSettings showed, so SaveSettings applies only a change to the open file.
    private int _loadedIterations30;
    private bool _loadedPerValue30;

    public SecurityPage()
        : this(Runtime.ConnectionsService)
    {
    }

    /// <param name="connectionsService">The service whose open file a change of the 3.0 settings applies to.</param>
    internal SecurityPage(ConnectionsService connectionsService)
    {
        ArgumentNullException.ThrowIfNull(connectionsService);

        InitializeComponent();
        _connectionsService = connectionsService;

        // The bounds come from the same constants the connection file reader checks against.
        numberBoxKdfIterations.Minimum = KeyDerivationIterationLimits.Minimum;
        numberBoxKdfIterations.Maximum = KeyDerivationIterationLimits.OptionsMaximum;
        numberBoxKdfIterations30.Minimum = ConfVersion30Iterations.Minimum;
        numberBoxKdfIterations30.Maximum = ConfVersion30Iterations.OptionsMaximum;

        FillLists();
        chkPerValue30.CheckedChanged += (_, _) => UpdateWarnings();
        UpdateWarnings();
    }

    [System.ComponentModel.Browsable(false)]
    public override string PageName
    {
        get => Language.strTabSecurity;
        set { }
    }

    public override void ApplyLanguage()
    {
        base.ApplyLanguage();
        groupConnectionsFile.Text = Language.strConnectionsFileGroup;
        labelFormat.Text = Language.strConnectionFileFormatLabel;
        labelUpgradePolicy.Text = Language.strConnectionFileUpgradePolicyLabel;
        labelKdfIterations30.Text = Language.strConnectionFileKdfIterationsLabel;
        chkPerValue30.Text = Language.strConnectionFilePerValueEncryption;
        labelPerValueWarning.Text = Language.strConnectionFilePerValueWarning;
        labelObfuscatedWarning.Text = Language.strConnectionFileObfuscatedWarning;
        buttonKeySlots.Text = Language.strKeySlotsButton;
        FillLists();

        chkEncryptCompleteFile.Text = Language.strEncryptCompleteConnectionFile;
        labelKdfIterations.Text = Language.strEncryptionKeyDerivationIterations;
        groupAdvancedSecurityOptions.Text = Language.strFormat29Options;
    }

    public override void LoadSettings()
    {
        base.LoadSettings();
        Settings settings = Settings.Default;

        // Only "2.9" is 2.9; anything else is what a new file is written in anyway, 3.0.
        comboFormat.SelectedIndex = settings.ConnectionFileFormat == EncryptionProfile.ConfVersion29 ? 1 : 0;
        comboUpgradePolicy.SelectedIndex =
            Array.IndexOf(s_policies, ConnectionsFileUpgrade.ParsePolicy(settings.ConnectionFileUpgradePolicy));
        _loadedIterations30 = ConfVersion30Iterations.ForWriting(settings.ConnectionFileKdfIterations);
        numberBoxKdfIterations30.Value = _loadedIterations30;
        _loadedPerValue30 = settings.ConnectionFilePerValueEncryption;
        chkPerValue30.Checked = _loadedPerValue30;

        chkEncryptCompleteFile.Checked = settings.EncryptCompleteConnectionsFile;
        numberBoxKdfIterations.Value = settings.EncryptionKeyDerivationIterations;
        UpdateWarnings();
    }

    /// <remarks>
    /// A new 3.0 strength or scope also applies to the open file, if it is 3.0, and saves it: a new
    /// strength re-wraps its key (ADR-0051). Without a change here, the file keeps its own.
    /// </remarks>
    public override void SaveSettings()
    {
        Settings settings = Settings.Default;
        settings.ConnectionFileFormat = s_formats[Math.Max(comboFormat.SelectedIndex, 0)];
        settings.ConnectionFileUpgradePolicy = s_policies[Math.Max(comboUpgradePolicy.SelectedIndex, 0)].ToString();
        int iterations30 = (int)numberBoxKdfIterations30.Value;
        settings.ConnectionFileKdfIterations = iterations30;
        settings.ConnectionFilePerValueEncryption = chkPerValue30.Checked;

        settings.EncryptCompleteConnectionsFile = chkEncryptCompleteFile.Checked;
        settings.EncryptionKeyDerivationIterations = (int)numberBoxKdfIterations.Value;

        bool strengthChanged = iterations30 != _loadedIterations30;
        if (strengthChanged || chkPerValue30.Checked != _loadedPerValue30)
        {
            _connectionsService.ApplyConfVersion30Settings(strengthChanged ? iterations30 : null);
        }

        _loadedIterations30 = iterations30;
        _loadedPerValue30 = chkPerValue30.Checked;
    }

    /// <summary>The warning that per-value encryption leaves the attributes unprotected.</summary>
    internal bool ShowsPerValueWarning => labelPerValueWarning.Visible;

    /// <summary>The warning that the open file has no password and is only obfuscated.</summary>
    internal bool ShowsObfuscatedWarning => labelObfuscatedWarning.Visible;

    private void UpdateWarnings()
    {
        labelPerValueWarning.Visible = chkPerValue30.Checked;
        labelObfuscatedWarning.Visible = OpenFileIsOnlyObfuscated();
    }

    private bool OpenFileIsOnlyObfuscated()
    {
        ConnectionTreeModel? model = _connectionsService.IsConnectionsFileLoaded
            ? _connectionsService.ConnectionTreeModel
            : null;
        return model != null && ConnectionsService.IsOnlyObfuscated(model);
    }

    /// <summary>
    /// Opens the open file's key slots (ADR-0056). A change there is saved at once, not with the
    /// rest of this page, because it changes what opens the file.
    /// </summary>
    [SuppressMessage("Style", "IDE1006", Justification = "The name is wired in SecurityPage.Designer.cs.")]
    private void buttonKeySlots_Click(object? sender, EventArgs e)
    {
        using var form = new KeySlotsForm(_connectionsService, _connectionsService.CertificateSource, null);
        form.ShowDialog(this);
        UpdateWarnings();
    }

    /// <summary>Fills both lists in the UI language, keeping what is selected.</summary>
    private void FillLists()
    {
        Refill(comboFormat, Language.strConnectionFileFormat30, Language.strConnectionFileFormat29);
        Refill(
            comboUpgradePolicy,
            Language.strConnectionFileUpgradePolicyAsk,
            Language.strConnectionFileUpgradePolicyAutomatically,
            Language.strConnectionFileUpgradePolicyNever);
    }

    private static void Refill(ComboBox comboBox, params string[] items)
    {
        int selected = comboBox.SelectedIndex;
        comboBox.Items.Clear();
        comboBox.Items.AddRange(items);
        comboBox.SelectedIndex = Math.Clamp(selected, 0, items.Length - 1);
    }

}
