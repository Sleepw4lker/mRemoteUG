using System.Globalization;

using mRemoteUG.Config.DataProviders;
using mRemoteUG.Tests.TestHelpers;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config.DataProviders;

/// <summary>
/// The backup options and the clock are handed in, so the machine's own backup options cannot
/// change the outcome and no test touches <c>Settings.Default</c> (#384).
/// </summary>
public class FileBackupCreatorTests
{
    private static readonly FileBackupSettings s_backupSettings =
        new(Enabled: true, KeepCount: 10, NameFormat: "{0}.{1:yyyyMMdd-HHmmssffff}.backup");

    private static readonly DateTime s_takenAt = new(2026, 12, 10, 15, 4, 5, 678, DateTimeKind.Local);

    // Rebuilt for every test in Setup: each test gets a file in a directory of its own.
    private string _testFilePath = null!;
    private string _testFilePathBackup = null!;
    private string _testFileDirectory = null!;
    private string _testFileRollingBackup = null!;

    [SetUp]
    public void Setup()
    {
        _testFilePath = FileTestHelpers.NewTempFilePath();
        // NewTempFilePath returns a file inside a directory it has just created.
        _testFileDirectory = Path.GetDirectoryName(_testFilePath)!;
        _testFileRollingBackup = Path.GetFileName(_testFilePath) + ".*-*.backup";
        _testFilePathBackup = _testFilePath + ".backup";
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
    public void BackupCreatedWhenFileAlreadyExists()
    {
        File.WriteAllText(_testFilePath, "");
        CreateBackupFile(s_backupSettings);
        string[] rollingBackupFiles = Directory.GetFiles(_testFileDirectory, _testFileRollingBackup);
        Assert.That(rollingBackupFiles.Length, Is.EqualTo(1));
    }

    [Test]
    public void BackupNotCreatedIfFileDidntAlreadyExist()
    {
        CreateBackupFile(s_backupSettings);
        bool backupFileExists = File.Exists(_testFilePathBackup);
        Assert.That(backupFileExists, Is.False);
        Assert.That(Directory.GetFiles(_testFileDirectory), Is.Empty);
    }

    [Test]
    public void BackupNotCreatedWhenFeatureDisabled()
    {
        File.WriteAllText(_testFilePath, "");
        CreateBackupFile(s_backupSettings with { Enabled = false });
        string[] rollingBackupFiles = Directory.GetFiles(_testFileDirectory, _testFileRollingBackup);
        Assert.That(rollingBackupFiles.Length, Is.EqualTo(0));
    }

    [Test]
    public void BackupNotCreatedWhenNoneAreKept()
    {
        File.WriteAllText(_testFilePath, "");
        CreateBackupFile(s_backupSettings with { KeepCount = 0 });
        Assert.That(Directory.GetFiles(_testFileDirectory), Is.EqualTo(new[] { _testFilePath }));
    }

    // Under these cultures the current calendar is not Gregorian: Thai Buddhist, Um Al-Qura and
    // Persian. The name must still carry the Gregorian date the backup was taken (#99).
    [TestCase("th-TH")]
    [TestCase("ar-SA")]
    [TestCase("fa-IR")]
    public void BackupNameUsesTheGregorianCalendarWhateverTheCurrentCulture(string cultureName)
    {
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(cultureName);
            Assert.That(CultureInfo.CurrentCulture.Calendar, Is.Not.InstanceOf<GregorianCalendar>());
            File.WriteAllText(_testFilePath, "");
            CreateBackupFile(s_backupSettings);

            string backup = Path.GetFileName(Directory.GetFiles(_testFileDirectory, _testFileRollingBackup).Single());
            Assert.That(backup, Is.EqualTo(Path.GetFileName(_testFilePath) + ".20261210-1504056780.backup"));
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    private void CreateBackupFile(FileBackupSettings settings)
    {
        FileBackupCreator.CreateBackupFile(_testFilePath, () => settings, () => s_takenAt);
    }
}
