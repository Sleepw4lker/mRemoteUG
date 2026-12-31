using mRemoteUG.App;
using mRemoteUG.Messages;

namespace mRemoteUG.Config.DataProviders;

public class FileBackupPruner
{
    /// <summary>
    /// Deletes all but the <paramref name="maxBackupsToKeep"/> newest backups of
    /// <paramref name="filePath"/>, aged as <see cref="FileBackupLookup.NewestFirst"/> ages them.
    /// </summary>
    /// <remarks>
    /// Runs from the ConnectionsSaved handler, inside the save's try, after the file has been
    /// written: anything thrown here would be reported as a failed save. So a backup that cannot
    /// be deleted is logged and left, and the rest are still pruned.
    /// </remarks>
    public static void PruneBackupFiles(string filePath, int maxBackupsToKeep)
    {
        foreach (FileBackup backup in FileBackupLookup.NewestFirst(filePath).Skip(maxBackupsToKeep))
        {
            try
            {
                Delete(backup.Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Log only: autosave runs after every edit, and a backup held open by antivirus or
                // a sync client would otherwise put a message up after each one.
                Runtime.MessageCollector.AddMessage(
                    MessageClass.WarningMsg,
                    $"Could not delete the old backup '{backup.Path}': {ex.Message}");
            }
        }
    }

    /// <summary>
    /// A save attempted while the connections file was read-only still takes a backup first,
    /// and File.Copy keeps the attribute; File.Delete refuses a read-only file.
    /// </summary>
    private static void Delete(string path)
    {
        FileAttributes attributes = File.GetAttributes(path);
        if (attributes.HasFlag(FileAttributes.ReadOnly))
        {
            File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
        }

        File.Delete(path);
    }
}
