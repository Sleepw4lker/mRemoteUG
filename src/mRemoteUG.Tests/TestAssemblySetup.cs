using mRemoteUG.App;
using mRemoteUG.Config.Connections;
using mRemoteUG.Tests.TestHelpers;

using NUnit.Framework;

namespace mRemoteUG.Tests;

/// <summary>
/// Assembly-wide setup. A SetUpFixture covers its own namespace and everything below it, and
/// every fixture in the assembly is in mRemoteUG.Tests or below, so NUnit runs this once before
/// every one of them, whatever order they execute in.
/// </summary>
/// <remarks>
/// Several fixtures create real WinForms controls. Visual styles have to be enabled before the
/// process creates its first window, otherwise controls fall back to the comctl32 v5 window
/// classes, which differ from v6 in both metrics and behaviour -- so the DPI and font fixtures
/// measure the wrong control, and TaskDialog.ShowDialog throws outright.
///
/// It is assembly-wide rather than per-fixture because the first window wins: a fixture that
/// enabled visual styles itself would pass alone and fail in a full run, once some earlier
/// fixture had already created one.
/// ProgramRoot.Main does the same thing for the real app.
/// </remarks>
[SetUpFixture]
public class TestAssemblySetup
{
    // Set by LogToAFolderOfTheRunsOwn before any fixture runs, so null! rather than an
    // initializer (ADR-0022).
    private static string s_runLogDirectory = null!;
    private static string s_logPathBeforeTheRun = null!;

    /// <summary>
    /// This run's log file. Fixtures that point the logger elsewhere put it back here, through
    /// <see cref="TestLog.Restore"/>.
    /// </summary>
    internal static string RunLogPath { get; private set; } = null!;

    /// <summary>
    /// Gives the run a log file of its own, in a temporary folder.
    /// </summary>
    /// <remarks>
    /// Under the test host the product name is mRemoteUG.Tests, so the logger's default is
    /// %LOCALAPPDATA%\mRemoteUG.Tests\mRemoteUG.log, and every test run on the machine used to
    /// append to that one file - any code under test that logs a warning, and the crash logger,
    /// which writes through the same logger (#397).
    /// </remarks>
    [OneTimeSetUp]
    public void LogToAFolderOfTheRunsOwn()
    {
        s_logPathBeforeTheRun = Logger.Instance.LogPath;
        s_runLogDirectory = FileTestHelpers.GetTestSpecificTempDirectory();
        Directory.CreateDirectory(s_runLogDirectory);
        RunLogPath = Path.Combine(s_runLogDirectory, "mRemoteUG.log");
        Logger.Instance.SetLogPath(RunLogPath);
    }

    /// <summary>
    /// Closes the run's log, hands the logger back its original path, and deletes the folder.
    /// </summary>
    /// <remarks>
    /// The log is closed first, for two reasons: the file is held open otherwise and the folder
    /// cannot be deleted, and with the log closed, putting the original path back only records
    /// it rather than opening the shared file.
    /// </remarks>
    [OneTimeTearDown]
    public void RemoveTheRunsLogFolder()
    {
        TestLog.CloseFile();
        Logger.Instance.SetLogPath(s_logPathBeforeTheRun);
        FileTestHelpers.DeleteDirectory(s_runLogDirectory);
    }

    /// <summary>
    /// Fails the run if an exception reached a UI thread's exception handler after the last test
    /// was checked, in a fixture's <c>OneTimeTearDown</c> say (#423).
    /// </summary>
    /// <remarks>
    /// Each test is checked by <see cref="FailTheTestOnAUiThreadExceptionAttribute"/>, which also
    /// puts the handler on the test's thread. No unhandled-exception mode is set here: WinForms
    /// applies it to the calling thread only, see that attribute.
    /// </remarks>
    [OneTimeTearDown]
    public void LeaveNoUiThreadExceptionUnreported()
    {
        string? report = UiThreadExceptions.TakeReport();
        if (report != null)
        {
            Assert.Fail("An exception reached a UI thread's exception handler after the last test.\n" + report);
        }
    }

    [OneTimeSetUp]
    public void EnableVisualStyles()
    {
        Application.EnableVisualStyles();
    }

    /// <summary>
    /// Opening a 2.9 file asks whether to upgrade it, in a modal task dialog that would wait for a
    /// click no test run gives. Every test that opens a 2.9 file gets "Later", which changes
    /// nothing on disk; a test about the upgrade replaces it with an answer of its own.
    /// </summary>
    [OneTimeSetUp]
    public void AnswerTheUpgradePromptWithLater()
    {
        ConnectionsFileUpgrade.AskToUpgrade = _ => ConnectionsFileUpgradeAnswer.Later;
    }
}
