using System.ComponentModel;
using System.Configuration;
using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Forms;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Forms;

/// <summary>
/// How often the Options dialog writes <c>user.config</c>: once, when OK is clicked.
/// </summary>
/// <remarks>
/// Every page used to call <c>Settings.Default.Save()</c> from its own SaveSettings, and the
/// form then saved once more, so OK wrote the file eight times on the UI thread (#383).
/// <para>
/// Every save in these tests is counted and then cancelled through
/// <see cref="ApplicationSettingsBase.SettingsSaving"/>, so the real <c>user.config</c> is never
/// written. What OK changes in memory is put back afterwards.
/// </para>
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _options after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class OptionsFormSaveTests
{
    // Rebuilt by [SetUp] before each test, so null! rather than an initializer here;
    // see ADR-0022 on when that is the right answer.
    private Dictionary<string, object?> _snapshot = null!;
    private OptionsForm? _options;
    private int _saves;

    [SetUp]
    public void Setup()
    {
        _snapshot = Settings.Default.Properties.Cast<SettingsProperty>()
            .ToDictionary(property => property.Name, property => (object?)Settings.Default[property.Name]);
        _saves = 0;
        Settings.Default.SettingsSaving += CountAndCancel;

        // OK applies these two live, and neither should outlast the test: a tray icon, and an
        // auto-save timer on the main form.
        Settings.Default.ShowSystemTrayIcon = false;
        Settings.Default.AutoSaveEveryMinutes = 0;

        // The Logging page points the logger at the default path, and with a log open
        // that would open %LOCALAPPDATA%\mRemoteUG.Tests\mRemoteUG.log, the file every test
        // run on the machine shares (#397). Closed, it only records the path.
        TestLog.CloseFile();
    }

    [TearDown]
    public void TearDown()
    {
        _options?.Dispose();
        Settings.Default.SettingsSaving -= CountAndCancel;

        foreach (KeyValuePair<string, object?> setting in _snapshot)
        {
            if (!Equals(Settings.Default[setting.Key], setting.Value))
            {
                Settings.Default[setting.Key] = setting.Value;
            }
        }

        TestLog.Restore();
    }

    private void CountAndCancel(object? sender, CancelEventArgs e)
    {
        _saves++;
        e.Cancel = true;
    }

    private OptionsForm ShowOptions()
    {
        _options = new OptionsForm();
        _options.Show();
        return _options;
    }

    [Test]
    public void LoadingThePagesWritesNothing()
    {
        ShowOptions();

        Assert.That(_saves, Is.Zero, "Opening the Options dialog wrote user.config.");
    }

    [Test]
    public void ClickingOkWritesTheSettingsExactlyOnce()
    {
        OptionsForm options = ShowOptions();
        _saves = 0;

        var ok = (Button)options.Controls.Find("btnOK", true).Single();
        ok.PerformClick();

        Assert.That(_saves, Is.EqualTo(1), "OK should write user.config once, after every page has saved.");
    }

    [Test]
    public void ClickingOkStillAppliesAPageSettingInMemory()
    {
        OptionsForm options = ShowOptions();
        var singleInstance = (CheckBox)options.Controls.Find("chkSingleInstance", true).Single();
        singleInstance.Checked = !Settings.Default.SingleInstance;
        bool expected = singleInstance.Checked;

        ((Button)options.Controls.Find("btnOK", true).Single()).PerformClick();

        Assert.That(Settings.Default.SingleInstance, Is.EqualTo(expected),
                    "A page no longer puts its value into Settings.Default before the one save.");
    }
}
