using System.Globalization;

using mRemoteUG.App;
using mRemoteUG.Messages;

namespace mRemoteUG.Config.DataProviders;

public class FileBackupCreator
{
    public static void CreateBackupFile(string fileName)
    {
        CreateBackupFile(fileName, FileBackupSettings.FromUserSettings, () => DateTime.Now);
    }

    /// <summary>
    /// The seam behind <see cref="CreateBackupFile(string)"/>: the options and the clock come
    /// from the caller, so a test needs neither the user's settings nor a pause between saves.
    /// Both are read inside the try, when the backup is taken, as they always were.
    /// </summary>
    internal static void CreateBackupFile(
        string fileName,
        Func<FileBackupSettings> backupSettings,
        Func<DateTime> now)
    {
        try
        {
            FileBackupSettings settings = backupSettings();
            if (settings.AreSwitchedOff || FileDoesntExist(fileName))
            {
                return;
            }

            // Invariant, so the name carries the Gregorian year in every culture. Backups named
            // under another calendar before #99 are aged by FileBackupPruner, not by their names.
            string backupFileName = string.Format(
                CultureInfo.InvariantCulture,
                settings.NameFormat,
                fileName,
                now());
            File.Copy(fileName, backupFileName);
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(
                Language.strConnectionsFileBackupFailed,
                ex,
                MessageClass.WarningMsg);
            throw;
        }
    }

    private static bool FileDoesntExist(string filePath)
    {
        return !File.Exists(filePath);
    }
}
