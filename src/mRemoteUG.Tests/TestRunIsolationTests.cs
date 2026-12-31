using mRemoteUG.App;
using mRemoteUG.Tests.TestHelpers;

using NUnit.Framework;

namespace mRemoteUG.Tests;

/// <summary>
/// The test run keeps its log out of <c>%LOCALAPPDATA%\mRemoteUG.Tests</c> and
/// <c>%APPDATA%\mRemoteUG.Tests</c>, which every test run on the machine shares (#397).
/// </summary>
/// <remarks>
/// <see cref="KeepTheLogOutOfTheProfileAttribute"/> checks the same thing after every test;
/// this fixture says it once, by name, whatever order the fixtures run in.
/// </remarks>
[TestFixture]
public class TestRunIsolationTests
{
    [Test]
    public void TheLoggerWritesOutsideTheSharedPerUserFolders()
    {
        string logPath = Logger.Instance.LogPath;

        Assert.Multiple(() =>
        {
            Assert.That(logPath, Is.Not.EqualTo(Logger.DefaultLogPath).IgnoreCase);
            Assert.That(KeepTheLogOutOfTheProfileAttribute.WhyThisPathIsShared(logPath), Is.Null);
        });
    }
}
