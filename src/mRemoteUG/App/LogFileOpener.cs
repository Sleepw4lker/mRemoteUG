using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using mRemoteUG.Messages;

namespace mRemoteUG.App;

/// <summary>
/// Opens the log file in the program Windows has for it: Open Log File in the "..." menu, and
/// the button under Options &gt; Logging.
/// </summary>
internal sealed class LogFileOpener
{
    /// <summary>Starts the program for a file. Tests replace it to see the call without one.</summary>
    /// <remarks>
    /// UseShellExecute has to be explicit on .NET: the default changed from true on .NET
    /// Framework to false, and Process.Start on a data file fails without it.
    /// </remarks>
    internal Action<string> StartFile { get; init; } =
        path => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    /// <summary>Shows a text in a message box. Tests replace it to see the call without a window.</summary>
    internal Action<string> ShowMessage { get; init; } =
        text => MessageBox.Show(text, Language.strLogging, MessageBoxButtons.OK, MessageBoxIcon.Information);

    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    public void Open()
    {
        // Where the log is actually going, not what the options page shows: its box can hold an
        // edit that has not been saved, or the default path while a custom one is stored.
        string path = Logger.Instance.LogPath;

        // The file is not created until something is written to it, so with every message type
        // switched off there is legitimately nothing to open.
        if (!File.Exists(path))
        {
            ShowMessage(string.Format(CultureInfo.CurrentCulture, Language.strLogFileNotFound, path));
            return;
        }

        try
        {
            StartFile(path);
        }
        catch (Win32Exception ex)
        {
            // No program for .log files, for one. Uncaught, it would end the application (ADR-0021).
            Runtime.MessageCollector.AddExceptionMessage(
                string.Format(CultureInfo.CurrentCulture, Language.strLogFileCouldNotBeOpened, path),
                ex,
                MessageBoxKind.UserAction);
        }
    }
}
