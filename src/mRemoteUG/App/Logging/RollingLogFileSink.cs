using System.Globalization;
using System.Text;

using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Parsing;

namespace mRemoteUG.App.Logging;

/// <summary>
/// Writes log events to a file, rolling it by size and keeping a fixed number of backups.
/// </summary>
/// <remarks>
/// Hand-written rather than Serilog.Sinks.File because the two disagree about which file is the
/// current one. log4net's StaticLogFileName layout - which this reproduces - keeps
/// mRemoteUG.log as the live file and trails the backups behind it as .1 ... .5, oldest
/// highest. Serilog.Sinks.File does the reverse: the live file becomes mRemoteUG_001.log and
/// the base name ends up holding the oldest content. That would quietly invalidate
/// <see cref="Logger.LogPath"/>, the Open File button on the options page, the marker SelfTest
/// reads back, and README's instruction to attach %LOCALAPPDATA%\mRemoteUG\mRemoteUG.log when
/// reporting a problem. The file the user is told to send has to be the file being written.
/// <para>
/// Writing the sink here also keeps the runtime dependency set at one package (ADR-0015):
/// ILogEventSink and ITextFormatter are both in Serilog itself.
/// </para>
/// </remarks>
internal sealed class RollingLogFileSink : ILogEventSink, IDisposable
{
    // No BOM, and UTF-8 rather than log4net's system ANSI codepage, so that a connection name
    // with non-ASCII characters in it survives into the log.
    private static readonly Encoding s_logEncoding = new UTF8Encoding(false);

    private readonly object _gate = new object();
    private readonly string _path;
    private readonly long _maximumFileSizeBytes;
    private readonly int _maximumBackups;
    private readonly ITextFormatter _formatter;

    private const string RollingSuffix = ".rolling";

    private FileStream? _stream;
    private StreamWriter? _writer;
    private bool _disposed;

    // The size at which the next roll is tried: the limit, or after a failed roll one limit more.
    private long _nextRollAt;
    private bool _rollFailureLogged;

    /// <remarks>
    /// Opens the file. Constructing this is therefore the moment a log file comes into
    /// existence, which is why <see cref="Logger"/> defers constructing it until something is
    /// actually logged.
    /// </remarks>
    internal RollingLogFileSink(string path, long maximumFileSizeBytes, int maximumBackups,
                                ITextFormatter formatter)
    {
        _path = path;
        _maximumFileSizeBytes = maximumFileSizeBytes;
        _maximumBackups = maximumBackups;
        _formatter = formatter;
        _nextRollAt = maximumFileSizeBytes;

        Open();
    }

    public void Emit(LogEvent logEvent)
    {
        if (logEvent == null)
        {
            return;
        }

        lock (_gate)
        {
            if (_disposed || _writer == null)
            {
                return;
            }

            try
            {
                _formatter.Format(logEvent, _writer);

                // Flushed on every event, not buffered: --selftest writes a marker and then
                // reads the file back within the same run, and five test fixtures do the same.
                _writer.Flush();

                RollIfNeeded();
            }
            catch (Exception)
            {
                // Logging must not be the thing that brings the application down. log4net
                // swallowed appender failures internally and TextLogMessageWriter has no
                // try/catch of its own, so a log path that has gone read-only or been locked
                // by something else has to cost lines, not the process.
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Close();
        }
    }

    private void RollIfNeeded()
    {
        if (_stream == null || _stream.Length < _nextRollAt)
        {
            return;
        }

        Close();

        // The live file is moved aside before any backup is touched. Another process holding it
        // without delete sharing makes the move fail, and the roll used to find that out only
        // after dropping the oldest backup and walking the rest down: one backup lost per event
        // from then on (#382).
        string rolling = _path + RollingSuffix;
        Exception? failure = TryMove(_path, rolling);
        if (failure == null)
        {
            ShiftBackups();
            Move(rolling, BackupPath(1));
        }

        Open();

        if (failure == null)
        {
            _nextRollAt = _maximumFileSizeBytes;
            _rollFailureLogged = false;
            return;
        }

        // Keep writing to the live file, and try again at the next size threshold rather than on
        // every event.
        _nextRollAt = (_stream?.Length ?? 0) + _maximumFileSizeBytes;
        if (!_rollFailureLogged && _writer != null)
        {
            _rollFailureLogged = true;
            _formatter.Format(RollFailureEvent(failure), _writer);
            _writer.Flush();
        }
    }

    private LogEvent RollFailureEvent(Exception failure)
    {
        string text = $"The log file {_path} could not be rolled, so it keeps growing: {failure.Message}";
        var property = new LogEventProperty(SerilogLogSink.MessageProperty, new ScalarValue(text));
        MessageTemplate template = new MessageTemplateParser().Parse("{" + SerilogLogSink.MessageProperty + "}");
        return new LogEvent(DateTimeOffset.Now, LogEventLevel.Warning, null, template, [property]);
    }

    /// <remarks>
    /// Oldest first, so nothing is overwritten while it is still wanted: drop the last backup,
    /// then walk the rest down one. The live file has already been moved aside.
    /// </remarks>
    private void ShiftBackups()
    {
        Delete(BackupPath(_maximumBackups));

        for (int index = _maximumBackups - 1; index >= 1; index--)
        {
            Move(BackupPath(index), BackupPath(index + 1));
        }
    }

    private string BackupPath(int index)
    {
        return _path + "." + index.ToString(CultureInfo.InvariantCulture);
    }

    private void Open()
    {
        try
        {
            string? directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // FileShare.ReadWrite: the file stays open for writing for the life of the
            // process, and --selftest and the test fixtures read it while it is held.
            _stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            _writer = new StreamWriter(_stream, s_logEncoding);
        }
        catch (Exception)
        {
            // Same reasoning as Emit. A log that cannot be opened is a log that stays empty,
            // not a start-up crash.
            _stream = null;
            _writer = null;
        }
    }

    private void Close()
    {
        try
        {
            _writer?.Flush();
            _writer?.Dispose();
        }
        catch (Exception)
        {
        }

        _writer = null;
        _stream = null;
    }

    private static void Delete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception)
        {
        }
    }

    /// <returns>Why the move failed, or <see langword="null"/> when it was made.</returns>
    private static Exception? TryMove(string from, string to)
    {
        try
        {
            File.Move(from, to, true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex;
        }
    }

    private static void Move(string from, string to)
    {
        try
        {
            if (!File.Exists(from))
            {
                return;
            }

            if (File.Exists(to))
            {
                File.Delete(to);
            }

            File.Move(from, to);
        }
        catch (Exception)
        {
        }
    }
}
