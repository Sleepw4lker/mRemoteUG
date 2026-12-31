namespace mRemoteUG.Config.DataProviders;

public class FileDataProviderWithRollingBackup : FileDataProvider
{
    private readonly Func<FileBackupSettings> _backupSettings;
    private readonly Func<DateTime> _now;

    public FileDataProviderWithRollingBackup(string filePath)
        : this(filePath, FileBackupSettings.FromUserSettings, () => DateTime.Now)
    {
    }

    /// <summary>
    /// For tests: the backup options and the clock the backup is named by, in place of the
    /// user's settings and the time of day.
    /// </summary>
    internal FileDataProviderWithRollingBackup(
        string filePath,
        Func<FileBackupSettings> backupSettings,
        Func<DateTime> now)
        : base(filePath)
    {
        _backupSettings = backupSettings;
        _now = now;
    }

    public override void Save(string content)
    {
        FileBackupCreator.CreateBackupFile(FilePath, _backupSettings, _now);
        base.Save(content);
    }
}
