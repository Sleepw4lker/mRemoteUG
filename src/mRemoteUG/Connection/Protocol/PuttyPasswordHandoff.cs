using System.Globalization;

using mRemoteUG.App;
using mRemoteUG.Messages;
using mRemoteUG.Tools;

namespace mRemoteUG.Connection.Protocol;

/// <summary>
/// Hands an SSH password to PuTTY in a file named by <c>-pwfile</c>, and cleans those files up.
/// </summary>
/// <remarks>
/// A command line can be read by every other process of the same user, by administrators and by
/// security tooling (<c>Win32_Process.CommandLine</c>, Process Explorer, EDR telemetry), so a
/// password on it can end up in logs nobody here controls (#291). A file is the only way the
/// password reaches PuTTY: a build that cannot read one is refused before anything is started
/// (<see cref="PuttyPathProvider.GetUnsupportedBuildReason"/>).
/// </remarks>
internal sealed class PuttyPasswordHandoff
{
    private readonly string _directory;

    internal PuttyPasswordHandoff(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        _directory = directory;
    }

    /// <summary>The folder password files are written to: <c>%LOCALAPPDATA%\Temp\mRemoteUG</c>.</summary>
    internal static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "mRemoteUG");

    /// <summary>The application's instance, writing to <see cref="DefaultDirectory"/>.</summary>
    internal static PuttyPasswordHandoff Default { get; } = new PuttyPasswordHandoff(DefaultDirectory);

    /// <summary>
    /// Writes the password to a new file and adds <c>-pwfile</c> with its path to
    /// <paramref name="arguments"/>. The caller owns the file and disposes it.
    /// </summary>
    internal PuttyPasswordFile AddPassword(ICollection<string> arguments, string password)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentException.ThrowIfNullOrEmpty(password);

        var file = PuttyPasswordFile.Create(_directory, password);
        arguments.Add("-pwfile");
        arguments.Add(file.Path);
        Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg, "PuTTY password: passed in a file (-pwfile).");
        return file;
    }

    /// <summary>
    /// Runs <paramref name="startAndWaitForWindow"/> and deletes <paramref name="file"/> as soon
    /// as it returns or throws.
    /// </summary>
    /// <remarks>
    /// PuTTY reads <c>-pwfile</c> while it processes its command line, before it creates a
    /// window: measured with PuTTY 0.85, a missing file is reported in a "PuTTY Command Line
    /// Error" box and no terminal window is ever created. So once the window handle is back, the
    /// file has served its purpose.
    /// </remarks>
    internal static IntPtr DeleteAfter(PuttyPasswordFile? file, Func<IntPtr> startAndWaitForWindow)
    {
        ArgumentNullException.ThrowIfNull(startAndWaitForWindow);
        try
        {
            return startAndWaitForWindow();
        }
        finally
        {
            file?.Dispose();
        }
    }

    /// <summary>
    /// Deletes password files last written more than <paramref name="olderThan"/> ago, and
    /// returns how many.
    /// </summary>
    /// <remarks>
    /// Only files older than a cut-off: with Single Instance off a second instance may be
    /// starting a PuTTY at this moment, and its file is still to be read.
    /// </remarks>
    internal int Sweep(TimeSpan olderThan)
    {
        return Sweep(olderThan, DateTime.UtcNow);
    }

    /// <inheritdoc cref="Sweep(TimeSpan)"/>
    /// <param name="olderThan">How long ago a file was last written for it to go.</param>
    /// <param name="utcNow">The time now; the tests pass a fixed one to reach the cut-off exactly.</param>
    internal int Sweep(TimeSpan olderThan, DateTime utcNow)
    {
        if (!Directory.Exists(_directory))
        {
            return 0;
        }

        DateTime cutOff = utcNow - olderThan;
        int removed = 0;
        foreach (string path in Directory.EnumerateFiles(_directory, "*" + PuttyPasswordFile.Extension))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(path) <= cutOff)
                {
                    File.Delete(path);
                    removed++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                    $"Could not delete the PuTTY password file {path}: {ex.Message}");
            }
        }

        return removed;
    }

    /// <summary>
    /// Removes the password files a crash left behind. A live one is at most twice the PuTTY wait
    /// time old (<c>WaitForInputIdle</c>, then the wait for the window), so a minute on top of
    /// that is past any start still in progress.
    /// </summary>
    internal static void SweepAtStartup(MessageCollector messageCollector)
    {
        ArgumentNullException.ThrowIfNull(messageCollector);
        try
        {
            TimeSpan olderThan = TimeSpan.FromSeconds(2 * Settings.Default.MaxPuttyWaitTime) + TimeSpan.FromMinutes(1);
            int removed = Default.Sweep(olderThan);
            if (removed > 0)
            {
                messageCollector.AddMessage(MessageClass.InformationMsg,
                    string.Format(CultureInfo.InvariantCulture,
                        "Removed {0} PuTTY password file(s) left behind in {1}.", removed, DefaultDirectory));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            messageCollector.AddMessage(MessageClass.WarningMsg,
                $"Could not sweep the PuTTY password folder {DefaultDirectory}: {ex.Message}");
        }
    }
}
