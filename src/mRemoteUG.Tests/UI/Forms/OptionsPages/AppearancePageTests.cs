using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI;
using mRemoteUG.UI.Forms.OptionsPages;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Forms.OptionsPages;

/// <summary>
/// The theme choice of Options -> Appearance, which is saved but only applied at the next start
/// (ADR-0009), so the page says when a restart is needed.
/// </summary>
/// <remarks>
/// The page is shown in a form of its own, because a label of a window that is not shown reads
/// as hidden whatever it was told. SaveSettings is what the Options form's OK calls on the page;
/// every setting is put back afterwards.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _host and _settings after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class AppearancePageTests
{
    // Rebuilt by [SetUp] before each test, so null! rather than an initializer here;
    // see ADR-0022 on when that is the right answer.
    private SettingsSnapshot _settings = null!;
    private Form _host = null!;
    private AppearancePage _page = null!;

    [SetUp]
    public void Setup()
    {
        _settings = new SettingsSnapshot();
        // OK would otherwise put a tray icon up that outlasts the test.
        Settings.Default.ShowSystemTrayIcon = false;

        _page = new AppearancePage();
        _host = new Form { ShowInTaskbar = false };
        _host.Controls.Add(_page);
        _host.Show();
    }

    [TearDown]
    public void TearDown()
    {
        _host.Dispose();
        _settings.Dispose();
    }

    private ComboBox Theme => (ComboBox)_page.Controls.Find("cboTheme", true).Single();

    private Label RestartNotice => (Label)_page.Controls.Find("lblThemeRestartRequired", true).Single();

    private static string Caption(UiTheme theme) => theme switch
    {
        UiTheme.Light => Language.strThemeLight,
        UiTheme.Dark => Language.strThemeDark,
        _ => Language.strThemeSystem
    };

    [TestCase(UiTheme.System)]
    [TestCase(UiTheme.Light)]
    [TestCase(UiTheme.Dark)]
    public void TheSavedThemeIsPreselectedAndOkWithoutAChangeKeepsIt(UiTheme saved)
    {
        Settings.Default.UiTheme = saved;

        _page.LoadSettings();
        string shown = Theme.Text;
        _page.SaveSettings();

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.EqualTo(Caption(saved)));
            Assert.That(Settings.Default.UiTheme, Is.EqualTo(saved));
        });
    }

    /// <summary>
    /// A value no version wrote - a hand-edited <c>user.config</c> - shows as following Windows,
    /// which is what an unknown theme means at startup too, rather than as an empty list.
    /// </summary>
    [Test]
    public void AnUnknownSavedThemeShowsAsFollowingWindows()
    {
        Settings.Default.UiTheme = (UiTheme)99;

        _page.LoadSettings();

        Assert.That(Theme.Text, Is.EqualTo(Caption(UiTheme.System)));
    }

    [Test]
    public void OkSavesTheThemeChosen()
    {
        Settings.Default.UiTheme = UiTheme.System;
        _page.LoadSettings();

        Theme.SelectedIndex = Theme.FindStringExact(Caption(UiTheme.Dark));
        _page.SaveSettings();

        Assert.That(Settings.Default.UiTheme, Is.EqualTo(UiTheme.Dark));
    }

    /// <summary>
    /// The theme is taken at startup only, so a choice different from the running one needs a
    /// restart, and the page says so - and stops saying so when the choice goes back.
    /// </summary>
    [Test]
    public void TheRestartNoticeShowsOnlyWhileTheChoiceDiffersFromTheRunningTheme()
    {
        Settings.Default.UiTheme = UiTheme.Dark;
        _page.LoadSettings();

        Assert.That(RestartNotice.Visible, Is.False, "The notice shows before anything was changed.");

        Theme.SelectedIndex = Theme.FindStringExact(Caption(UiTheme.Light));
        Assert.That(RestartNotice.Visible, Is.True, "Choosing another theme does not say a restart is needed.");

        Theme.SelectedIndex = Theme.FindStringExact(Caption(UiTheme.Dark));
        Assert.That(RestartNotice.Visible, Is.False, "Going back to the running theme leaves the notice up.");
    }
}
