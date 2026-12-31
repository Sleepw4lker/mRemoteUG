using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Config.Putty;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tools;
using mRemoteUG.UI.Forms.OptionsPages;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Forms.OptionsPages;

/// <summary>
/// The PuTTY executable of Options -> Advanced: OK points new SSH sessions at it, and the page
/// offers to launch it only when it is there.
/// </summary>
/// <remarks>
/// SaveSettings is what the Options form's OK calls on the page. Every setting is put back
/// afterwards, and so is the PuTTY path sessions launch. A changed path makes OK reload the
/// PuTTY saved sessions; the application's registry provider reads an empty scratch key for
/// that, so the user's real PuTTY sessions are never read.
/// <para>
/// What the page shows for an empty path depends on whether a PuTTY is installed on the
/// machine, so no test here leaves the path empty.
/// </para>
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _page, _scratch and _settings after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class AdvancedPageTests
{
    // Rebuilt by [SetUp] before each test, so null! rather than an initializer here;
    // see ADR-0022 on when that is the right answer.
    private SettingsSnapshot _settings = null!;
    private PuttyRegistryScratch _scratch = null!;
    private PuttySessionsRegistryProvider _registryProvider = null!;
    private string _originalSessionsKeyPath = null!;
    private string? _originalPuttyPath;
    private AdvancedPage _page = null!;

    // An executable that exists on every machine the tests run on: the test host itself.
    private static string ExistingFile => Environment.ProcessPath!;

    private static readonly string s_missingFile =
        Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}", "putty.exe");

    private static string MissingFile => s_missingFile;

    [SetUp]
    public void Setup()
    {
        _settings = new SettingsSnapshot();
        _originalPuttyPath = PuttyBase.PuttyPath;

        _scratch = new PuttyRegistryScratch();
        _scratch.CreateSessionsKey();
        _registryProvider = PuttySessionsManager.Instance.Providers.OfType<PuttySessionsRegistryProvider>().Single();
        _originalSessionsKeyPath = _registryProvider.SessionsKeyPath;
        _registryProvider.SessionsKeyPath = _scratch.SessionsKeyPath;

        _page = new AdvancedPage();
    }

    [TearDown]
    public void TearDown()
    {
        _page.Dispose();
        _registryProvider.SessionsKeyPath = _originalSessionsKeyPath;
        _scratch.Dispose();
        _settings.Dispose();
        PuttyBase.PuttyPath = _originalPuttyPath;
        PuttyPathProvider.InvalidateDiscoveryCache();
    }

    private TextBox PuttyPathBox => (TextBox)_page.Controls.Find("txtPuttyPath", true).Single();

    private Button LaunchButton => (Button)_page.Controls.Find("btnLaunchPutty", true).Single();

    [Test]
    public void OkWithAChangedPuttyPathPointsNewSessionsAtIt()
    {
        Settings.Default.CustomPuttyPath = MissingFile;
        PuttyBase.PuttyPath = MissingFile;
        _page.LoadSettings();

        PuttyPathBox.Text = ExistingFile;
        _page.SaveSettings();

        Assert.Multiple(() =>
        {
            Assert.That(Settings.Default.CustomPuttyPath, Is.EqualTo(ExistingFile));
            Assert.That(PuttyBase.PuttyPath, Is.EqualTo(ExistingFile));
        });
    }

    /// <summary>
    /// A different PuTTY can mean a different set of saved sessions, so OK reads them again
    /// and the PuTTY Sessions folder of the tree shows the new set.
    /// </summary>
    [Test]
    public void OkWithAChangedPuttyPathReadsTheSavedSessionsAgain()
    {
        Settings.Default.CustomPuttyPath = MissingFile;
        _page.LoadSettings();
        _scratch.AddSession("Added%20Since", ("HostName", "example.invalid"));

        PuttyPathBox.Text = ExistingFile;
        _page.SaveSettings();

        try
        {
            Assert.That(_registryProvider.RootInfo.Children.Select(session => session.Name),
                        Does.Contain("Added Since"));
        }
        finally
        {
            // Out of the application's session tree again, so no later test finds it there.
            _scratch.DeleteSession("Added%20Since");
            PuttySessionsManager.Instance.AddSessions();
        }
    }

    [Test]
    public void TypingAPathThatIsNotThereDisablesLaunch()
    {
        Settings.Default.CustomPuttyPath = ExistingFile;
        _page.LoadSettings();
        Assert.That(LaunchButton.Enabled, Is.True, "Launch is disabled for a PuTTY that is there.");

        PuttyPathBox.Text = MissingFile;

        Assert.That(LaunchButton.Enabled, Is.False);
    }

    [Test]
    public void TypingAPathThatIsThereEnablesLaunch()
    {
        Settings.Default.CustomPuttyPath = MissingFile;
        _page.LoadSettings();
        Assert.That(LaunchButton.Enabled, Is.False, "Launch is enabled for a PuTTY that is not there.");

        PuttyPathBox.Text = ExistingFile;

        Assert.That(LaunchButton.Enabled, Is.True);
    }
}
