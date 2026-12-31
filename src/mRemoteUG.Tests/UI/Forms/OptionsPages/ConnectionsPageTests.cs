using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Config;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.Forms.OptionsPages;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Forms.OptionsPages;

/// <summary>
/// Options -> Connections: when closing a connection asks first, and the auto-save timer, which
/// OK applies to the main window at once.
/// </summary>
/// <remarks>
/// SaveSettings is what the Options form's OK calls on the page. Every setting is put back
/// afterwards, and the main window's timer as well, which these tests switch on.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _page and _settings after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ConnectionsPageTests
{
    // Rebuilt by [SetUp] before each test, so null! rather than an initializer here;
    // see ADR-0022 on when that is the right answer.
    private SettingsSnapshot _settings = null!;
    private ConnectionsPage _page = null!;
    private int _autoSaveInterval;
    private bool _autoSaveEnabled;

    private static System.Windows.Forms.Timer AutoSaveTimer => FrmMain.Default.tmrAutoSave;

    [SetUp]
    public void Setup()
    {
        _settings = new SettingsSnapshot();
        _autoSaveInterval = AutoSaveTimer.Interval;
        _autoSaveEnabled = AutoSaveTimer.Enabled;
        _page = new ConnectionsPage();
    }

    [TearDown]
    public void TearDown()
    {
        _page.Dispose();
        AutoSaveTimer.Enabled = false;
        AutoSaveTimer.Interval = _autoSaveInterval;
        AutoSaveTimer.Enabled = _autoSaveEnabled;
        _settings.Dispose();
    }

    private RadioButton Radio(string name)
    {
        return (RadioButton)_page.Controls.Find(name, true).Single();
    }

    [TestCase("radCloseWarnAll", ConfirmCloseMode.All)]
    [TestCase("radCloseWarnMultiple", ConfirmCloseMode.Multiple)]
    [TestCase("radCloseWarnExit", ConfirmCloseMode.Exit)]
    [TestCase("radCloseWarnNever", ConfirmCloseMode.Never)]
    public void TheStoredCloseWarningIsTheOneSelected(string radio, ConfirmCloseMode mode)
    {
        Settings.Default.ConfirmCloseConnection = (int)mode;

        _page.LoadSettings();

        Assert.That(Radio(radio).Checked, Is.True);
    }

    [TestCase("radCloseWarnAll", ConfirmCloseMode.All, ConfirmCloseMode.Never)]
    [TestCase("radCloseWarnMultiple", ConfirmCloseMode.Multiple, ConfirmCloseMode.All)]
    [TestCase("radCloseWarnExit", ConfirmCloseMode.Exit, ConfirmCloseMode.All)]
    [TestCase("radCloseWarnNever", ConfirmCloseMode.Never, ConfirmCloseMode.All)]
    public void OkSavesTheCloseWarningSelected(string radio, ConfirmCloseMode mode, ConfirmCloseMode before)
    {
        Settings.Default.ConfirmCloseConnection = (int)before;
        _page.LoadSettings();

        Radio(radio).Checked = true;
        _page.SaveSettings();

        Assert.That((ConfirmCloseMode)Settings.Default.ConfirmCloseConnection, Is.EqualTo(mode));
    }

    /// <summary>
    /// A value no version wrote - a hand-edited or damaged <c>user.config</c> - falls back to
    /// the safest choice, asking every time, and OK then saves that.
    /// </summary>
    [TestCase(0)]
    [TestCase(99)]
    public void AnUnknownStoredCloseWarningSelectsAskEveryTime(int stored)
    {
        Settings.Default.ConfirmCloseConnection = stored;

        _page.LoadSettings();
        _page.SaveSettings();

        Assert.Multiple(() =>
        {
            Assert.That(Radio("radCloseWarnAll").Checked, Is.True);
            Assert.That((ConfirmCloseMode)Settings.Default.ConfirmCloseConnection, Is.EqualTo(ConfirmCloseMode.All));
        });
    }

    /// <summary>The setting is in minutes; the timer counts milliseconds.</summary>
    [TestCase(1, 60_000)]
    [TestCase(10, 600_000)]
    public void OkWithAnAutoSaveIntervalStartsTheMainWindowsTimer(int minutes, int milliseconds)
    {
        Settings.Default.AutoSaveEveryMinutes = 0;
        AutoSaveTimer.Enabled = false;
        _page.LoadSettings();

        ((NumericUpDown)_page.Controls.Find("numAutoSave", true).Single()).Value = minutes;
        _page.SaveSettings();

        Assert.Multiple(() =>
        {
            Assert.That(Settings.Default.AutoSaveEveryMinutes, Is.EqualTo(minutes));
            Assert.That(AutoSaveTimer.Enabled, Is.True);
            Assert.That(AutoSaveTimer.Interval, Is.EqualTo(milliseconds));
        });
    }

    [Test]
    public void OkWithAutoSaveOffStopsTheMainWindowsTimer()
    {
        Settings.Default.AutoSaveEveryMinutes = 5;
        AutoSaveTimer.Interval = 300_000;
        AutoSaveTimer.Enabled = true;
        _page.LoadSettings();

        ((NumericUpDown)_page.Controls.Find("numAutoSave", true).Single()).Value = 0;
        _page.SaveSettings();

        Assert.Multiple(() =>
        {
            Assert.That(Settings.Default.AutoSaveEveryMinutes, Is.Zero);
            Assert.That(AutoSaveTimer.Enabled, Is.False);
        });
    }
}
