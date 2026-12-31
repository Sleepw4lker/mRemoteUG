using System.Reflection;

using mRemoteUG.App;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// The application's logger as the test run needs it: on the run's own log file, and closed
/// when a test has to point it at the default path (#397).
/// </summary>
internal static class TestLog
{
    /// <summary>
    /// Points the logger back at this run's log file. Every fixture that moves the logger
    /// calls this when it is done, rather than putting back whatever path it found: a path
    /// some earlier test failed to restore would otherwise be carried on.
    /// </summary>
    internal static void Restore()
    {
        Logger.Instance.SetLogPath(TestAssemblySetup.RunLogPath);
    }

    /// <summary>
    /// Closes the log file, leaving the logger as it is before anything has been logged.
    /// </summary>
    /// <remarks>
    /// <see cref="Logger.SetLogPath"/> opens the new file at once when a log is already open.
    /// A test that checks the logger can be pointed at <see cref="Logger.DefaultLogPath"/> would
    /// therefore create, or hold open, <c>%LOCALAPPDATA%\mRemoteUG.Tests\mRemoteUG.log</c>, the
    /// file every test run on the machine shares. With the log closed, SetLogPath only records
    /// the path. The next write opens the file again, wherever the logger points by then.
    /// <para>
    /// Reflection rather than a new member on <see cref="Logger"/>: this is test setup only,
    /// and the logger has no reason of its own to close its file before the process ends
    /// (ADR-0021). The field names are checked, so a rename fails here, by name.
    /// </para>
    /// </remarks>
    internal static void CloseFile()
    {
        Logger logger = Logger.Instance;
        object gate = Field("_gate").GetValue(logger)
                      ?? throw new InvalidOperationException("Logger._gate is null - update this helper.");
        lock (gate)
        {
            (Field("_serilog").GetValue(logger) as IDisposable)?.Dispose();
            (Field("_sink").GetValue(logger) as IDisposable)?.Dispose();
            Field("_serilog").SetValue(logger, null);
            Field("_sink").SetValue(logger, null);
            Field("_log").SetValue(logger, null);
        }
    }

    private static FieldInfo Field(string name)
    {
        return typeof(Logger).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
               ?? throw new InvalidOperationException($"Logger.{name} is gone - update this helper.");
    }
}
