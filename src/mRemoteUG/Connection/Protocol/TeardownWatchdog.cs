using System.Diagnostics;

using mRemoteUG.App;
using mRemoteUG.Messages;
using mRemoteUG.Messages.MessageWriters;

namespace mRemoteUG.Connection.Protocol;

/// <summary>
/// Reports, from a background thread, a session teardown stage that has stopped returning.
/// </summary>
/// <remarks>
/// Every stage of <see cref="ProtocolBase"/>'s teardown is logged only once it has completed,
/// so a stage that never completes leaves nothing behind at all - the log simply stops
/// mid-teardown. That is what "closing several tabs at once freezes the application" looks like
/// from the outside, and it gives no way to tell a hang from a crash, or to know which stage is
/// responsible.
/// <para>
/// Reports go to <see cref="Messages.MessageWriters.FilteredLogWriter"/> rather than through
/// <see cref="Messages.MessageCollector"/>: the collector invokes its writers on the calling
/// thread, one of them exists to show message boxes, and the UI thread is precisely the one that
/// is stuck. Going to the log writer rather than to the sink directly keeps the report
/// subject to Options -> Logging, which reads the setting per message, so a
/// user who has switched warnings off stays switched off even mid-hang.
/// </para>
/// </remarks>
internal static class TeardownWatchdog
{
    private static readonly object s_gate = new object();

    /// <summary>How long a stage may run before the first report. Shortened by tests.</summary>
    internal static TimeSpan FirstReportAfter = TimeSpan.FromSeconds(5);

    /// <summary>How often to repeat the report while the stage is still outstanding.</summary>
    internal static TimeSpan ReportEvery = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long a stage may run before the process is dumped. Past the first report, because a
    /// stage that is only slow still returns; not much past it, because a frozen application gets
    /// ended by its user within seconds.
    /// </summary>
    internal static TimeSpan DumpAfter = TimeSpan.FromSeconds(10);

    /// <summary>How often the watchdog looks. Shortened by tests.</summary>
    internal static TimeSpan PollEvery = TimeSpan.FromSeconds(1);

    /// <summary>Where reports go. Replaced by tests.</summary>
    internal static Action<string> Report = message =>
    {
        try { FilteredLogWriter.Write(MessageClass.WarningMsg, message); }
        catch { /* the watchdog must never be the thing that throws */ }
    };

    /// <summary>
    /// Writes the dump and returns its path. Runs on the watchdog's thread. Replaced by tests.
    /// </summary>
    internal static Func<string> Dump = () =>
    {
        string path = HangDump.WriteForThisProcess();
        HangDump.DeleteOldDumps(HangDump.Directory);
        return path;
    };

    private static readonly Stopwatch s_monotonic = Stopwatch.StartNew();

    /// <summary>The watchdog's monotonic time. Replaced by tests, which advance it by hand.</summary>
    internal static Func<TimeSpan> Clock = () => s_monotonic.Elapsed;

    private static System.Threading.Timer? s_timer;
    private static string? s_stage;
    private static TimeSpan s_stageStarted;
    private static TimeSpan s_nextReport;
    private static bool s_dumpTaken;

    /// <summary>Records the stage now starting, replacing any previous one.</summary>
    internal static void Enter(string stage)
    {
        lock (s_gate)
        {
            s_stage = stage;
            s_stageStarted = Clock();
            s_nextReport = FirstReportAfter;
            if (s_timer == null)
            {
                s_timer = new System.Threading.Timer(Tick, null, PollEvery, PollEvery);
            }
        }
    }

    /// <summary>
    /// Runs <paramref name="work"/> as a stage of its own, then puts back whatever stage was
    /// outstanding before it, with the time that one had already been running.
    /// </summary>
    /// <remarks>
    /// For work that is not part of <see cref="ProtocolBase"/>'s teardown and so cannot rely on
    /// its <c>finally</c>, and must not end the watch on a teardown it may be running inside.
    /// </remarks>
    internal static void During(string stage, Action work)
    {
        string? outerStage;
        TimeSpan outerStarted, outerNextReport;
        lock (s_gate)
        {
            outerStage = s_stage;
            outerStarted = s_stageStarted;
            outerNextReport = s_nextReport;
        }

        Enter(stage);
        try
        {
            work();
        }
        finally
        {
            if (outerStage == null)
            {
                Leave();
            }
            else
            {
                // Through Enter, because a teardown that ran inside the work stopped the timer.
                lock (s_gate)
                {
                    Enter(outerStage);
                    s_stageStarted = outerStarted;
                    s_nextReport = outerNextReport;
                }
            }
        }
    }

    /// <summary>Records that no teardown stage is outstanding, and stops polling.</summary>
    /// <remarks>
    /// The timer used to outlive the first close and wake a thread-pool thread every second
    /// for the rest of the process (#383). Stopping it here changes nothing while a stage is
    /// outstanding: <see cref="ProtocolBase"/> and <see cref="During"/> call it only after the
    /// last stage has returned, and the next <see cref="Enter"/> starts a fresh timer. Disposing
    /// a timer does not wait for a callback already running, so this cannot block the UI thread;
    /// a callback that runs late finds no stage and reports nothing.
    /// </remarks>
    internal static void Leave()
    {
        lock (s_gate)
        {
            s_stage = null;
            s_timer?.Dispose();
            s_timer = null;
        }
    }

    /// <summary>Drops the timer and any outstanding stage. Tests only.</summary>
    internal static void ResetForTests()
    {
        lock (s_gate)
        {
            s_timer?.Dispose();
            s_timer = null;
            s_stage = null;
            s_dumpTaken = false;
        }
    }

    /// <summary>Whether the poll timer is armed. Tests only.</summary>
    internal static bool IsTimerRunningForTests
    {
        get
        {
            lock (s_gate)
            {
                return s_timer != null;
            }
        }
    }

    /// <summary>Looks once, as the timer would, on the calling thread. Tests only.</summary>
    internal static void TickForTests() => Tick(null);

    private static void Tick(object? state)
    {
        string? message = null;
        string? stageToDump = null;
        lock (s_gate)
        {
            TimeSpan elapsed = Clock() - s_stageStarted;
            if (s_stage != null && elapsed >= s_nextReport)
            {
                message = $"Close: still {s_stage} after {(int)elapsed.TotalSeconds} s - " +
                          "the UI thread has not come back from this stage.";
                s_nextReport = elapsed + ReportEvery;
            }

            // One per run: the first hang is the evidence, and a dump suspends the process.
            if (s_stage != null && elapsed >= DumpAfter && !s_dumpTaken)
            {
                s_dumpTaken = true;
                stageToDump = s_stage;
            }
        }

        if (message != null)
        {
            Report(message);
        }

        // Outside the lock: this takes a while, and a stage that does return has to be able to
        // leave. The timer keeps reporting on other pool threads meanwhile.
        if (stageToDump != null)
        {
            DumpTheProcess(stageToDump);
        }
    }

    private static void DumpTheProcess(string stage)
    {
        string outcome;
        try
        {
            outcome = $"Close: a dump taken while stuck {stage} is at {Dump()}. It shows what the UI thread "
                      + "was waiting for. It can contain sensitive data, so do not post it publicly.";
        }
        catch (Exception ex)
        {
            outcome = $"Close: could not write a dump while stuck {stage}: {ex.GetType().Name}: {ex.Message}";
        }

        Report(outcome);
    }
}
