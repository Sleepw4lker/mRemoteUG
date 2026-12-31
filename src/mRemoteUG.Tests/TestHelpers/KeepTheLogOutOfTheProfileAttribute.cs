using mRemoteUG.App;
using mRemoteUG.App.Info;
using mRemoteUG.Tests.TestHelpers;

using NUnit.Framework;
using NUnit.Framework.Interfaces;

[assembly: KeepTheLogOutOfTheProfile]

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Fails any test that leaves the application's logger pointing into the per-user folders the
/// test host shares with every other test run on the machine (#397).
/// </summary>
/// <remarks>
/// Under the test host the product name is <c>mRemoteUG.Tests</c>, so the logger's default is
/// <c>%LOCALAPPDATA%\mRemoteUG.Tests\mRemoteUG.log</c>. Every run on the machine appended to
/// that one file until <see cref="TestAssemblySetup"/> gave each run a log of its own. A fixture
/// that points the logger somewhere else has to put it back on the run's log, and this is
/// what notices when one does not: it runs after each test's own TearDown.
/// <para>
/// It cannot see a test that points the logger at the real folder, writes, and puts it back
/// before it ends. Those were found by reading the fixtures that call
/// <see cref="Logger.SetLogPath"/>, and the ones that need the default path close the log file
/// first (<c>TestLog.CloseFile</c>), so nothing is opened there.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class KeepTheLogOutOfTheProfileAttribute : Attribute, ITestAction
{
    public ActionTargets Targets => ActionTargets.Test;

    public void BeforeTest(ITest test)
    {
    }

    public void AfterTest(ITest test)
    {
        string? problem = WhyThisPathIsShared(Logger.Instance.LogPath);
        if (problem != null)
        {
            Assert.Fail($"{test.FullName} left the logger pointing at {problem}. "
                        + "Put it back with Logger.Instance.SetLogPath(TestAssemblySetup.RunLogPath).");
        }
    }

    /// <summary>
    /// Null if <paramref name="path"/> is outside the per-user folders every test run on this
    /// machine shares; otherwise which of them it is in.
    /// </summary>
    internal static string? WhyThisPathIsShared(string path)
    {
        string fullPath = Path.GetFullPath(path);
        foreach (string folder in new[] { SettingsFileInfo.LogsPath, SettingsFileInfo.SettingsPath })
        {
            string prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))
                            + Path.DirectorySeparatorChar;
            if (fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return $"{fullPath}, inside the shared per-user folder {folder}";
            }
        }

        return null;
    }
}
