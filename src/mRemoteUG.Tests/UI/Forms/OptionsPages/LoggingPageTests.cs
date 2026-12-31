using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Forms.OptionsPages;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Forms.OptionsPages;

/// <summary>
/// Options -> Logging, which decides both what is logged and where.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _page and _settings after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class LoggingPageTests
{
    // Rebuilt by [SetUp] before each test, so null! rather than an initializer here;
    // see ADR-0022 on when that is the right answer.
    private LoggingPage _page = null!;
    private CheckBox _useDefaultLocation = null!;
    private TextBox _logPath = null!;

    private SettingsSnapshot _settings = null!;

    [SetUp]
    public void Setup()
    {
        _settings = new SettingsSnapshot();

        // Saving with the default location ticked points the logger at the default path, and
        // with a log open that would open %LOCALAPPDATA%\mRemoteUG.Tests\mRemoteUG.log, the
        // file every test run on the machine shares (#397). Closed, it only records the path.
        TestLog.CloseFile();

        _page = new LoggingPage();
        _useDefaultLocation = (CheckBox)_page.Controls.Find("chkLogToCurrentDir", true)[0];
        _logPath = (TextBox)_page.Controls.Find("textBoxLogPath", true)[0];
    }

    [TearDown]
    public void TearDown()
    {
        _page.Dispose();
        _settings.Dispose();
        TestLog.Restore();
    }

    private static string CustomPath => Path.Combine(Path.GetTempPath(), "mRemoteUG-custom.log");

    [Test]
    public void LoadingShowsTheCustomPathWhenTheDefaultLocationIsNotInUse()
    {
        Settings.Default.LogToApplicationDirectory = false;
        Settings.Default.LogFilePath = CustomPath;

        _page.LoadSettings();

        Assert.That(_useDefaultLocation.Checked, Is.False);
        Assert.That(_logPath.Text, Is.EqualTo(CustomPath));
    }

    [Test]
    public void LoadingShowsTheDefaultPathWhenTheDefaultLocationIsInUse()
    {
        Settings.Default.LogToApplicationDirectory = true;
        Settings.Default.LogFilePath = CustomPath;

        _page.LoadSettings();

        Assert.That(_useDefaultLocation.Checked, Is.True);
        Assert.That(_logPath.Text, Is.EqualTo(Logger.DefaultLogPath));
    }

    /// <summary>
    /// Both transitions used to overwrite the box with the default path, so unticking silently
    /// threw away the path the user had chosen.
    /// </summary>
    [Test]
    public void TickingTheDefaultLocationAndUntickingItAgainRestoresTheCustomPath()
    {
        Settings.Default.LogToApplicationDirectory = false;
        Settings.Default.LogFilePath = CustomPath;
        _page.LoadSettings();

        _useDefaultLocation.Checked = true;
        Assert.That(_logPath.Text, Is.EqualTo(Logger.DefaultLogPath));

        _useDefaultLocation.Checked = false;
        Assert.That(_logPath.Text, Is.EqualTo(CustomPath));
    }

    [Test]
    public void SavingWhileTheDefaultLocationIsInUseKeepsTheCustomPath()
    {
        Settings.Default.LogToApplicationDirectory = false;
        Settings.Default.LogFilePath = CustomPath;
        _page.LoadSettings();

        _useDefaultLocation.Checked = true;
        _page.SaveSettings();

        Assert.That(Settings.Default.LogToApplicationDirectory, Is.True);
        Assert.That(Settings.Default.LogFilePath, Is.EqualTo(CustomPath),
                    "The custom path must survive, or unticking the box later leaves nothing to go back to.");
    }

    /// <summary>
    /// Saving used to apply the path box unconditionally, which pointed the running log
    /// somewhere the next startup would not have chosen.
    /// </summary>
    [Test]
    public void SavingAppliesTheSamePathTheNextStartupWouldChoose()
    {
        Settings.Default.LogToApplicationDirectory = false;
        Settings.Default.LogFilePath = CustomPath;
        _page.LoadSettings();

        _useDefaultLocation.Checked = true;
        _page.SaveSettings();

        Assert.That(Logger.Instance.LogPath, Is.EqualTo(Logger.DefaultLogPath));
        Assert.That(Logger.Instance.LogPath, Is.EqualTo(Logger.EffectiveLogPath));
    }

    [Test]
    public void SavingACustomPathAppliesIt()
    {
        Settings.Default.LogToApplicationDirectory = true;
        Settings.Default.LogFilePath = string.Empty;
        _page.LoadSettings();

        _useDefaultLocation.Checked = false;
        _logPath.Text = CustomPath;
        _page.SaveSettings();

        Assert.That(Settings.Default.LogToApplicationDirectory, Is.False);
        Assert.That(Settings.Default.LogFilePath, Is.EqualTo(CustomPath));
        Assert.That(Logger.Instance.LogPath, Is.EqualTo(CustomPath));
    }

    [Test]
    public void LoadingDoesNotOverwriteTheStoredPath()
    {
        Settings.Default.LogToApplicationDirectory = true;
        Settings.Default.LogFilePath = CustomPath;

        _page.LoadSettings();

        Assert.That(Settings.Default.LogFilePath, Is.EqualTo(CustomPath));
    }

    /// <summary>
    /// The case every other test here skips: the default location is already in use when the
    /// page opens, and the user clicks OK without touching anything.
    /// </summary>
    [Test]
    public void OpeningThePageAndClickingOkWithTheDefaultLocationInUseKeepsTheCustomPath()
    {
        Settings.Default.LogToApplicationDirectory = true;
        Settings.Default.LogFilePath = CustomPath;

        _page.LoadSettings();
        _page.SaveSettings();

        Assert.Multiple(() =>
        {
            Assert.That(Settings.Default.LogToApplicationDirectory, Is.True);
            Assert.That(Settings.Default.LogFilePath, Is.EqualTo(CustomPath),
                        "Opening the page with the default location in use lost the custom path.");
        });
    }

    [Test]
    public void UntickingTheDefaultLocationThePageOpenedWithBringsBackTheCustomPath()
    {
        Settings.Default.LogToApplicationDirectory = true;
        Settings.Default.LogFilePath = CustomPath;
        _page.LoadSettings();

        _useDefaultLocation.Checked = false;

        Assert.That(_logPath.Text, Is.EqualTo(CustomPath));
    }

    /// <summary>
    /// Each message-type box shows its setting, and OK saves what it
    /// shows: SaveSettings is what OK calls on the page.
    /// </summary>
    [TestCase("chkLogDebugMsgs", nameof(Settings.TextLogMessageWriterWriteDebugMsgs))]
    [TestCase("chkLogInfoMsgs", nameof(Settings.TextLogMessageWriterWriteInfoMsgs))]
    [TestCase("chkLogWarningMsgs", nameof(Settings.TextLogMessageWriterWriteWarningMsgs))]
    [TestCase("chkLogErrorMsgs", nameof(Settings.TextLogMessageWriterWriteErrorMsgs))]
    public void EachMessageTypeBoxShowsItsSettingAndOkSavesTheChange(string checkBoxName, string setting)
    {
        var checkBox = (CheckBox)_page.Controls.Find(checkBoxName, true).Single();

        foreach (bool stored in new[] { false, true })
        {
            // The box starts out showing the other value, so only loading can make it match.
            checkBox.Checked = !stored;
            Settings.Default[setting] = stored;
            _page.LoadSettings();
            Assert.That(checkBox.Checked, Is.EqualTo(stored), $"{checkBoxName} does not show {setting}.");

            checkBox.Checked = !stored;
            _page.SaveSettings();
            Assert.That(Settings.Default[setting], Is.EqualTo(!stored), $"OK did not save {checkBoxName}.");
        }
    }

    [Test]
    public void OpenFileOpensTheCurrentLogFile()
    {
        var opened = new List<string>();
        _page.LogFile = new LogFileOpener { StartFile = opened.Add, ShowMessage = opened.Add };
        TestLog.Restore();
        Logger.Instance.Log.Info("Something, so that there is a log file.", DateTime.Now);
        using var host = new Form { ShowInTaskbar = false };
        host.Controls.Add(_page);
        host.Show();

        ((Button)_page.Controls.Find("buttonOpenLogFile", true).Single()).PerformClick();

        Assert.That(opened, Is.EqualTo(new[] { Logger.Instance.LogPath }));
    }

    /// <summary>
    /// Every text in full, nothing on top of anything else, and nothing outside its panel. A second
    /// monitor's DPI reaches the page as a larger font, so 18pt stands in for 9pt at 200%.
    /// </summary>
    [Test]
    public void NothingOverlapsOrIsCutOff([Values(8.25f, 9f, 13.5f, 18f, 27f)] float points)
    {
        using var font = new Font("Segoe UI", points);
        using var host = new Form { ShowInTaskbar = false, Font = font, ClientSize = new Size(2400, 1800) };
        _page.Dock = DockStyle.Fill;
        host.Controls.Add(_page);
        host.Show();
        _page.ApplyLanguage();
        Application.DoEvents();
        Control[] all = Descendants(_page).ToArray();

        Assert.Multiple(() =>
        {
            foreach (Control control in all)
            {
                Rectangle room = control.Parent!.ClientRectangle;
                Assert.That(room.Contains(control.Bounds), Is.True,
                            $"{control.Name} {control.Bounds} is outside {room}.");
                Assert.That(all.Where(other => other != control && other.Parent == control.Parent
                                               && other.Bounds.IntersectsWith(control.Bounds))
                               .Select(other => other.Name),
                            Is.Empty, $"{control.Name} {control.Bounds} is covered.");
            }

            foreach (Control control in all.Where(c => c is ButtonBase or Label))
            {
                Assert.That(control.Size.Width, Is.GreaterThanOrEqualTo(control.PreferredSize.Width),
                            $"{control.Name} is cut off.");
                Assert.That(control.Size.Height, Is.GreaterThanOrEqualTo(control.PreferredSize.Height),
                            $"{control.Name} is cut off.");
            }
        });
    }

    private static IEnumerable<Control> Descendants(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    [Test]
    public void UseDefaultPutsTheDefaultPathInTheBox()
    {
        Settings.Default.LogToApplicationDirectory = false;
        Settings.Default.LogFilePath = CustomPath;
        _page.LoadSettings();
        // A button only takes a click while it is shown.
        using var host = new Form { ShowInTaskbar = false };
        host.Controls.Add(_page);
        host.Show();

        ((Button)_page.Controls.Find("buttonRestoreDefaultLogPath", true).Single()).PerformClick();

        Assert.That(_logPath.Text, Is.EqualTo(Logger.DefaultLogPath));
    }

    /// <summary>
    /// Choosing or restoring a path means nothing while the default location is in use, so
    /// both buttons follow the box.
    /// </summary>
    [Test]
    public void BrowseAndRestoreAreDisabledOnlyWhileTheDefaultLocationIsTicked()
    {
        var browse = (Button)_page.Controls.Find("buttonSelectLogPath", true).Single();
        var restore = (Button)_page.Controls.Find("buttonRestoreDefaultLogPath", true).Single();
        Settings.Default.LogToApplicationDirectory = true;
        Settings.Default.LogFilePath = CustomPath;
        _page.LoadSettings();

        Assert.Multiple(() =>
        {
            Assert.That(browse.Enabled, Is.False, "Browse is enabled while the default location is in use.");
            Assert.That(restore.Enabled, Is.False, "Use default is enabled while the default location is in use.");
        });

        _useDefaultLocation.Checked = false;

        Assert.Multiple(() =>
        {
            Assert.That(browse.Enabled, Is.True, "Browse stays disabled after unticking the default location.");
            Assert.That(restore.Enabled, Is.True, "Use default stays disabled after unticking the default location.");
        });

        _useDefaultLocation.Checked = true;

        Assert.Multiple(() =>
        {
            Assert.That(browse.Enabled, Is.False, "Browse stays enabled after ticking the default location.");
            Assert.That(restore.Enabled, Is.False, "Use default stays enabled after ticking the default location.");
        });
    }
}
