using System.ComponentModel;
using System.Configuration;
using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.Config.Settings;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Security.SymmetricEncryption;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tools;
using mRemoteUG.UI.Forms;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config;

/// <summary>
/// What startup reads from <c>user.config</c>, and what closing writes back: the default
/// password migrations, the one-shot reset flags and the auto-save timer.
/// </summary>
/// <remarks>
/// Every save is counted and then cancelled through
/// <see cref="ApplicationSettingsBase.SettingsSaving"/>, so the real <c>user.config</c> is never
/// written, and every setting is put back afterwards, as in <c>OptionsFormSaveTests</c>.
/// <para>
/// <see cref="SettingsLoader.LoadSettings"/> and <see cref="SettingsSaver.SaveSettings"/> catch
/// every exception and only log it, so each test also asserts that nothing was logged as a
/// warning or an error. Without that, a test expecting no save would pass when the load threw
/// before reaching it.
/// </para>
/// <para>
/// Both work on the shared <see cref="FrmMain.Default"/>, which is never shown here:
/// <see cref="SettingsLoader.ApplyWindowState"/> is not called. Its position, size and
/// auto-save timer are put back afterwards.
/// </para>
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes the recorder after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class SettingsLoaderTests
{
    // The key every build before #315 encrypted the default credentials password with.
    private const string LegacyKey = "mR3m";

    // Rebuilt by [SetUp] before each test, so null! rather than an initializer here;
    // see ADR-0022 on when that is the right answer.
    private Dictionary<string, object?> _snapshot = null!;
    private MessageRecorder _messages = null!;
    private int _saves;

    private string? _puttyPath;
    private Point _location;
    private Size _size;
    private int _autoSaveInterval;
    private bool _autoSaveEnabled;

    private static FrmMain Main => FrmMain.Default;

    [SetUp]
    public void Setup()
    {
        _snapshot = Settings.Default.Properties.Cast<SettingsProperty>()
            .ToDictionary(property => property.Name, property => (object?)Settings.Default[property.Name]);
        _saves = 0;
        Settings.Default.SettingsSaving += CountAndCancel;

        // Upgrade() writes through the settings provider and bypasses SettingsSaving.
        Settings.Default.DoUpgrade = false;
        // A tray icon would outlast the test.
        Settings.Default.ShowSystemTrayIcon = false;
        Settings.Default.AutoSaveEveryMinutes = 0;
        Settings.Default.ConDefaultPassword = "";
        Settings.Default.ConDefaultRDGatewayPassword = "";
        Settings.Default.DefaultPassword = "";

        _puttyPath = PuttyBase.PuttyPath;
        _location = Main.Location;
        _size = Main.Size;
        _autoSaveInterval = Main.tmrAutoSave.Interval;
        _autoSaveEnabled = Main.tmrAutoSave.Enabled;
        Main.tmrAutoSave.Enabled = false;

        _messages = new MessageRecorder();
    }

    [TearDown]
    public void TearDown()
    {
        // At once: its Tick saves the connections file.
        Main.tmrAutoSave.Enabled = false;
        Main.tmrAutoSave.Interval = _autoSaveInterval;
        Main.tmrAutoSave.Enabled = _autoSaveEnabled;

        _messages.Dispose();

        Settings.Default.SettingsSaving -= CountAndCancel;
        foreach (KeyValuePair<string, object?> setting in _snapshot)
        {
            if (!Equals(Settings.Default[setting.Key], setting.Value))
            {
                Settings.Default[setting.Key] = setting.Value;
            }
        }

        PuttyBase.PuttyPath = _puttyPath;
        Main.Location = _location;
        Main.Size = _size;
    }

    private void CountAndCancel(object? sender, CancelEventArgs e)
    {
        _saves++;
        e.Cancel = true;
    }

    /// <summary>
    /// #316: a default password an earlier version stored in plain text is cleared at startup
    /// and written over on disk at once, not left there until the next save.
    /// </summary>
    [TestCase("left-over", "")]
    [TestCase("", "left-over")]
    public void StartupClearsAPlaintextDefaultPasswordAndSavesOnce(string password, string gatewayPassword)
    {
        Settings.Default.ConDefaultPassword = password;
        Settings.Default.ConDefaultRDGatewayPassword = gatewayPassword;

        LoadSettings();

        Assert.Multiple(() =>
        {
            Assert.That(Settings.Default.ConDefaultPassword, Is.Empty);
            Assert.That(Settings.Default.ConDefaultRDGatewayPassword, Is.Empty);
            Assert.That(_saves, Is.EqualTo(1), "The cleared value has to reach user.config, once.");
            Assert.That(_messages.Matching(MessageClass.InformationMsg, "stored unencrypted"), Has.Count.EqualTo(1));
            AssertNothingWentWrong();
        });
    }

    /// <summary>
    /// #315: a default credentials password stored under the public <c>"mR3m"</c> key is stored
    /// again with DPAPI at startup, and saved at once.
    /// </summary>
    [Test]
    public void StartupProtectsALegacyDefaultCredentialsPasswordAndSavesOnce()
    {
        Settings.Default.DefaultPassword = new AeadCryptographyProvider().Encrypt("secret", LegacyKey);

        LoadSettings();

        Assert.Multiple(() =>
        {
            Assert.That(Settings.Default.DefaultPassword, Does.StartWith(DefaultCredentials.ProtectedPrefix));
            Assert.That(DefaultCredentials.Read(Settings.Default), Is.EqualTo("secret"));
            Assert.That(_saves, Is.EqualTo(1), "The protected value has to reach user.config, once.");
            Assert.That(_messages.Matching(MessageClass.InformationMsg, "Protected the default credentials password"),
                        Has.Count.EqualTo(1));
            AssertNothingWentWrong();
        });
    }

    /// <summary>An old value that does not decrypt is removed from disk, and the log says so.</summary>
    [Test]
    public void StartupClearsAnUnreadableLegacyDefaultCredentialsPasswordAndSavesOnce()
    {
        Settings.Default.DefaultPassword = "not base64 at all!";

        LoadSettings();

        Assert.Multiple(() =>
        {
            Assert.That(Settings.Default.DefaultPassword, Is.Empty);
            Assert.That(_saves, Is.EqualTo(1));
            Assert.That(_messages.Matching(MessageClass.InformationMsg, "Cleared the default credentials password"),
                        Has.Count.EqualTo(1));
            AssertNothingWentWrong();
        });
    }

    /// <summary>
    /// With nothing to migrate, startup does not rewrite user.config on every start - also when
    /// the default credentials password is already protected.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void StartupWithNothingToMigrateSavesNothing(bool protectedPasswordStored)
    {
        if (protectedPasswordStored)
        {
            DefaultCredentials.Write(Settings.Default, "secret");
        }

        string stored = Settings.Default.DefaultPassword;

        LoadSettings();

        Assert.Multiple(() =>
        {
            Assert.That(_saves, Is.Zero, "Startup wrote user.config with nothing to migrate.");
            Assert.That(Settings.Default.DefaultPassword, Is.EqualTo(stored));
            AssertNothingWentWrong();
        });
    }

    /// <summary>
    /// Saving clears the one-shot flags, so a <c>--reset</c> start resets once rather than on
    /// every start.
    /// </summary>
    [Test]
    public void SavingClearsTheOneShotFlags()
    {
        Settings.Default.ResetPanels = true;
        Settings.Default.NoReconnect = true;
        Settings.Default.FirstStart = true;

        SettingsSaver.SaveSettings(Main);

        Assert.Multiple(() =>
        {
            Assert.That(Settings.Default.ResetPanels, Is.False, nameof(Settings.Default.ResetPanels));
            Assert.That(Settings.Default.NoReconnect, Is.False, nameof(Settings.Default.NoReconnect));
            Assert.That(Settings.Default.FirstStart, Is.False, nameof(Settings.Default.FirstStart));
            Assert.That(_saves, Is.EqualTo(1), "Closing writes user.config once.");
            AssertNothingWentWrong();
        });
    }

    /// <summary>Startup tells the PuTTY sessions which executable to launch.</summary>
    [Test]
    public void StartupPointsPuttySessionsAtTheResolvedExecutable()
    {
        PuttyBase.PuttyPath = "set by the test";

        LoadSettings();

        Assert.Multiple(() =>
        {
            Assert.That(PuttyBase.PuttyPath, Is.EqualTo(PuttyPathProvider.ResolvedPath));
            AssertNothingWentWrong();
        });
    }

    /// <summary>The auto-save setting is in minutes; the timer counts milliseconds.</summary>
    [TestCase(1, 60_000)]
    [TestCase(5, 300_000)]
    public void AutoSaveArmsTheTimerInMinutes(int minutes, int expectedInterval)
    {
        Settings.Default.AutoSaveEveryMinutes = minutes;

        LoadSettings();

        Assert.Multiple(() =>
        {
            Assert.That(Main.tmrAutoSave.Interval, Is.EqualTo(expectedInterval));
            Assert.That(Main.tmrAutoSave.Enabled, Is.True);
            AssertNothingWentWrong();
        });
    }

    [Test]
    public void AutoSaveOfZeroMinutesLeavesTheTimerOff()
    {
        const int untouched = 12_345;
        Main.tmrAutoSave.Interval = untouched;
        Settings.Default.AutoSaveEveryMinutes = 0;

        LoadSettings();

        Assert.Multiple(() =>
        {
            Assert.That(Main.tmrAutoSave.Enabled, Is.False);
            Assert.That(Main.tmrAutoSave.Interval, Is.EqualTo(untouched));
            AssertNothingWentWrong();
        });
    }

    private static void LoadSettings()
    {
        new SettingsLoader(Main, Runtime.MessageCollector).LoadSettings();
    }

    private void AssertNothingWentWrong()
    {
        string[] problems = _messages.Messages
            .Where(message => message.Class >= MessageClass.WarningMsg)
            .Select(message => message.Text)
            .ToArray();
        Assert.That(problems, Is.Empty, "A warning or an error was logged.");
    }
}
