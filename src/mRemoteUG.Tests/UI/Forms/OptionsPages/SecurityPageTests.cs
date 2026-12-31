using System.Diagnostics.CodeAnalysis;
using System.Xml.Linq;

using mRemoteUG.Config.Putty;
using mRemoteUG.Connection;
using mRemoteUG.Security;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Forms.OptionsPages;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Forms.OptionsPages;

/// <summary>
/// Options &gt; Security: the connections file settings of ADR-0051. SecurityPage.SaveSettings does
/// not call Settings.Default.Save() (the Options form does), so the settings below are changed in
/// memory only and put back afterwards; the real user.config is untouched.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _host after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class SecurityPageTests
{
    private static readonly string[] s_settingsTouched =
    [
        nameof(Settings.ConnectionFileFormat),
        nameof(Settings.ConnectionFileUpgradePolicy),
        nameof(Settings.ConnectionFileKdfIterations),
        nameof(Settings.ConnectionFilePerValueEncryption),
        nameof(Settings.EncryptCompleteConnectionsFile),
        nameof(Settings.EncryptionKeyDerivationIterations),
    ];

    private Dictionary<string, object?> _saved = null!;
    private Form _host = null!;
    private SecurityPage _page = null!;
    private ConnectionsService _service = null!;
    private string _file = null!;

    [SetUp]
    public void Setup()
    {
        _saved = s_settingsTouched.ToDictionary(name => name, name => (object?)Settings.Default[name]);
        Settings.Default.ConnectionFileFormat = EncryptionProfile.ConfVersion30;
        Settings.Default.ConnectionFileUpgradePolicy = "Ask";
        Settings.Default.ConnectionFileKdfIterations = ConfVersion30Iterations.Minimum;
        Settings.Default.ConnectionFilePerValueEncryption = false;
        _file = FileTestHelpers.NewTempFilePath(".xml");
        _service = new ConnectionsService(new PuttySessionsManager());
        _host = new Form();
    }

    [TearDown]
    public void Teardown()
    {
        _host.Dispose();
        foreach (KeyValuePair<string, object?> setting in _saved)
        {
            Settings.Default[setting.Key] = setting.Value;
        }

        FileTestHelpers.DeleteDirectory(Path.GetDirectoryName(_file));
    }

    [TestCase("3.0", 0)]
    [TestCase("2.9", 1)]
    [TestCase("whatever", 0)]
    public void TheFormatListShowsTheSetting(string format, int expectedIndex)
    {
        Settings.Default.ConnectionFileFormat = format;

        ShowPage();

        Assert.That(Control<ComboBox>("comboFormat").SelectedIndex, Is.EqualTo(expectedIndex));
    }

    [Test]
    public void SavingWritesTheFormatThePolicyTheStrengthAndTheScope()
    {
        ShowPage();
        Control<ComboBox>("comboFormat").SelectedIndex = 1;
        Control<ComboBox>("comboUpgradePolicy").SelectedIndex = 2;
        Control<NumericUpDown>("numberBoxKdfIterations30").Value = 500_000;
        Control<CheckBox>("chkPerValue30").Checked = true;

        _page.SaveSettings();

        Assert.Multiple(() =>
        {
            Assert.That(Settings.Default.ConnectionFileFormat, Is.EqualTo("2.9"));
            Assert.That(Settings.Default.ConnectionFileUpgradePolicy, Is.EqualTo("Never"));
            Assert.That(Settings.Default.ConnectionFileKdfIterations, Is.EqualTo(500_000));
            Assert.That(Settings.Default.ConnectionFilePerValueEncryption, Is.True);
        });
    }

    [Test]
    public void TheStrengthIsOfferedInTheOptionsRange()
    {
        ShowPage();
        NumericUpDown strength = Control<NumericUpDown>("numberBoxKdfIterations30");

        Assert.Multiple(() =>
        {
            Assert.That(strength.Minimum, Is.EqualTo(100_000));
            Assert.That(strength.Maximum, Is.EqualTo(2_000_000));
        });
    }

    [Test]
    public void PerValueEncryptionShowsItsWarning()
    {
        ShowPage();
        Assume.That(_page.ShowsPerValueWarning, Is.False);

        Control<CheckBox>("chkPerValue30").Checked = true;

        Assert.That(_page.ShowsPerValueWarning, Is.True);
    }

    [TestCase("", true)]
    [TestCase("a file password", false)]
    public void AnOpenFileWithoutAPasswordShowsTheObfuscationWarning(string password, bool warned)
    {
        OpenFile(password);

        ShowPage();

        Assert.That(_page.ShowsObfuscatedWarning, Is.EqualTo(warned));
    }

    /// <summary>A new strength re-wraps the open 3.0 file's key at once (ADR-0051).</summary>
    [Test]
    public void ANewStrengthIsAppliedToTheOpenFile()
    {
        OpenFile("a file password");
        ShowPage();

        Control<NumericUpDown>("numberBoxKdfIterations30").Value = 120_000;
        _page.SaveSettings();

        Assert.That(XDocument.Load(_file).Root?.Element("KeySlot")?.Attribute("Iterations")?.Value,
                    Is.EqualTo("120000"));
    }

    /// <summary>A change of the scope alone applies to the open 3.0 file at once (ADR-0051).</summary>
    [Test]
    public void PerValueEncryptionAloneIsAppliedToTheOpenFile()
    {
        OpenFile("a file password");
        Assume.That(XDocument.Load(_file).Root?.Attribute("FullFileEncryption")?.Value, Is.EqualTo("true"));
        ShowPage();

        Control<CheckBox>("chkPerValue30").Checked = true;
        _page.SaveSettings();

        Assert.That(XDocument.Load(_file).Root?.Attribute("FullFileEncryption")?.Value, Is.EqualTo("false"));
    }

    /// <summary>
    /// A change of the scope alone leaves the open file at its own strength, though the strength
    /// setting differs from it: only a change of the strength here re-wraps the key.
    /// </summary>
    [Test]
    public void AScopeChangeKeepsTheOpenFilesOwnStrength()
    {
        Settings.Default.ConnectionFileKdfIterations = 150_000;
        OpenFile("a file password");
        Assume.That(XDocument.Load(_file).Root?.Element("KeySlot")?.Attribute("Iterations")?.Value,
                    Is.EqualTo("150000"));
        Settings.Default.ConnectionFileKdfIterations = ConfVersion30Iterations.Minimum;
        ShowPage();

        Control<CheckBox>("chkPerValue30").Checked = true;
        _page.SaveSettings();

        Assert.Multiple(() =>
        {
            Assert.That(XDocument.Load(_file).Root?.Attribute("FullFileEncryption")?.Value, Is.EqualTo("false"));
            Assert.That(XDocument.Load(_file).Root?.Element("KeySlot")?.Attribute("Iterations")?.Value,
                        Is.EqualTo("150000"));
        });
    }

    /// <summary>A tree whose file is no longer loaded is not an open file to warn about.</summary>
    [Test]
    public void NoObfuscationWarningWithoutALoadedFile()
    {
        OpenFile("");
        _service.IsConnectionsFileLoaded = false;

        ShowPage();

        Assert.That(_page.ShowsObfuscatedWarning, Is.False);
    }

    private void OpenFile(string password)
    {
        var model = new ConnectionTreeModel();
        model.AddRootNode(new RootNodeInfo(RootNodeType.Connection) { PasswordString = password });
        _service.SaveConnections(model, new SaveFilter(), _file, forceSave: true);
        _service.ConnectionTreeModel = model;
        _service.IsConnectionsFileLoaded = true;
    }

    private void ShowPage()
    {
        _page = new SecurityPage(_service);
        _host.Controls.Add(_page);
        _host.Show();
        _page.ApplyLanguage();
        _page.LoadSettings();
    }

    private T Control<T>(string name)
        where T : Control
    {
        Control[] matches = _page.Controls.Find(name, true);
        Assert.That(matches, Is.Not.Empty, $"No control named '{name}' on {nameof(SecurityPage)}.");
        return (T)matches[0];
    }
}
