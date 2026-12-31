namespace mRemoteUG.Config.DataProviders;

/// <summary>
/// The backup options a save goes by: whether backups are taken, how many are kept, and how
/// they are named.
/// </summary>
/// <remarks>
/// The application always reads them from the user's settings, <see cref="FromUserSettings"/>.
/// The record exists so tests can hand in their own and depend on neither the machine's
/// user.config nor each other (#384).
/// </remarks>
internal sealed record FileBackupSettings(bool Enabled, int KeepCount, string NameFormat)
{
    /// <summary>True when these options say no backups are taken, either way they can say it.</summary>
    public bool AreSwitchedOff => !Enabled || KeepCount == 0;

    /// <summary>The options as the user has set them, read now.</summary>
    public static FileBackupSettings FromUserSettings()
    {
        return new FileBackupSettings(
            mRemoteUG.Settings.Default.BackupFileEnabled,
            mRemoteUG.Settings.Default.BackupFileKeepCount,
            mRemoteUG.Settings.Default.BackupFileNameFormat);
    }
}
