using System.Globalization;

using mRemoteUG.Config.DataProviders;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config.DataProviders;

/// <summary>
/// The backup options and the clock are handed in, not read from the user's settings and the
/// time of day: each backup gets a name of its own without waiting between saves, and the
/// machine's own backup options cannot change the outcome (#384).
/// </summary>
public class FileDataProviderWithRollingBackupTests
{
    private static readonly FileBackupSettings s_backupSettings =
        new(Enabled: true, KeepCount: 10, NameFormat: "{0}.{1:yyyyMMdd-HHmmssffff}.backup");

    // Rebuilt for every test in Setup: each test gets a file in a directory of its own.
    private FileDataProviderWithRollingBackup _dataProvider = null!;
    private string _testFilePath = null!;
    private string _testFileDirectory = null!;
    private string _testFileRollingBackup = null!;
    private DateTime _now;

    [SetUp]
    public void Setup()
    {
        _testFilePath = FileTestHelpers.NewTempFilePath();
        // NewTempFilePath returns a file inside a directory it has just created.
        _testFileDirectory = Path.GetDirectoryName(_testFilePath)!;
        _testFileRollingBackup = Path.GetFileName(_testFilePath) + ".*-*.backup";
        _now = new DateTime(2026, 12, 10, 15, 0, 0, DateTimeKind.Local);
        _dataProvider = new FileDataProviderWithRollingBackup(_testFilePath, () => s_backupSettings, NextSecond);
    }

    // Every backup is taken a second after the one before.
    private DateTime NextSecond()
    {
        _now = _now.AddSeconds(1);
        return _now;
    }

    [TearDown]
    public void Teardown()
    {
        if (Directory.Exists(_testFileDirectory))
        {
            Directory.Delete(_testFileDirectory, true);
        }
    }

    [Test]
    public void RollingBackupCreatedIfRegularBackupExists()
    {
        for (int i = 0; i < 3; i++)
        {
            _dataProvider.Save("");
        }

        string[] rollingBackupFiles = Directory.GetFiles(_testFileDirectory, _testFileRollingBackup);
        Assert.That(rollingBackupFiles.Length, Is.EqualTo(2));
    }

    [Test]
    public void NoRollingBackupCreatedIfRegularFileDoesntExists()
    {
        _dataProvider.Save("");
        string[] rollingBackupFiles = Directory.GetFiles(_testFileDirectory, _testFileRollingBackup);
        Assert.That(rollingBackupFiles.Length, Is.EqualTo(0));
    }

    [Test]
    public void SaveLeavesExactlyOneBackupHoldingTheOldContentAndNoTemporaryFile()
    {
        File.WriteAllText(_testFilePath, "old content");

        _dataProvider.Save("new content");

        string[] rollingBackupFiles = Directory.GetFiles(_testFileDirectory, _testFileRollingBackup);
        Assert.That(rollingBackupFiles, Has.Length.EqualTo(1));
        Assert.That(File.ReadAllText(rollingBackupFiles[0]), Is.EqualTo("old content"));
        Assert.That(File.ReadAllText(_testFilePath), Is.EqualTo("new content"));
        Assert.That(Directory.GetFiles(_testFileDirectory), Has.Length.EqualTo(2));
    }

    [Test]
    public void TheBackupIsNamedByTheFormatAndTheClockItWasGiven()
    {
        File.WriteAllText(_testFilePath, "old content");
        var provider = new FileDataProviderWithRollingBackup(
            _testFilePath,
            () => s_backupSettings with { NameFormat = "{0}.{1:yyyy-MM-dd_HHmmss}.bak" },
            () => new DateTime(2026, 12, 10, 15, 4, 5, DateTimeKind.Local));

        provider.Save("new content");

        Assert.That(File.ReadAllText(_testFilePath + ".2026-12-10_150405.bak"), Is.EqualTo("old content"));
        Assert.That(Directory.GetFiles(_testFileDirectory), Has.Length.EqualTo(2));
    }

    /// <summary>
    /// A save whose backup cannot be made - here the name is taken, as by a save in the same
    /// clock tick - stops before it writes. Saving anyway would overwrite the only copy with no
    /// backup behind it, and the backup already under that name is not overwritten either.
    /// </summary>
    [Test]
    public void ASaveWhoseBackupFailsLeavesTheFileAndTheEarlierBackupAlone()
    {
        File.WriteAllText(_testFilePath, "old content");
        var at = new DateTime(2026, 12, 10, 15, 0, 0, DateTimeKind.Local);
        string backup = string.Format(CultureInfo.InvariantCulture, s_backupSettings.NameFormat, _testFilePath, at);
        File.WriteAllText(backup, "earlier backup");
        var provider = new FileDataProviderWithRollingBackup(_testFilePath, () => s_backupSettings, () => at);
        using var recorder = new MessageRecorder();

        Assert.Multiple(() =>
        {
            Assert.That(() => provider.Save("new content"), Throws.InstanceOf<IOException>());
            Assert.That(File.ReadAllText(_testFilePath), Is.EqualTo("old content"));
            Assert.That(File.ReadAllText(backup), Is.EqualTo("earlier backup"));
            Assert.That(recorder.Matching(MessageClass.WarningMsg, Language.strConnectionsFileBackupFailed),
                        Is.Not.Empty);
        });
    }

    // Either way the options can switch backups off: unticked, or a keep count of 0.
    [TestCase(false, 10)]
    [TestCase(true, 0)]
    public void NoBackupIsTakenWhenTheOptionsSwitchThemOff(bool enabled, int keepCount)
    {
        File.WriteAllText(_testFilePath, "old content");
        var provider = new FileDataProviderWithRollingBackup(
            _testFilePath,
            () => s_backupSettings with { Enabled = enabled, KeepCount = keepCount },
            NextSecond);

        provider.Save("new content");

        Assert.That(Directory.GetFiles(_testFileDirectory), Is.EqualTo(new[] { _testFilePath }));
        Assert.That(File.ReadAllText(_testFilePath), Is.EqualTo("new content"));
    }
}
