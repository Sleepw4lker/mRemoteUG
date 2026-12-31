using System.Collections.Concurrent;
using System.Diagnostics;

using mRemoteUG.App;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Tests.TestHelpers;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// The watchdog is the only thing that will say anything at all when a teardown stage stops
/// returning, so it has to be known to fire. An untested watchdog that silently does nothing
/// is worse than none: it would be trusted.
/// </summary>
[TestFixture]
public class TeardownWatchdogTests
{
    // Rebuilt or snapshotted by [SetUp] before each test, so null! rather than an initializer
    // here; see ADR-0022 on when that is the right answer.
    private ConcurrentQueue<string> _reports = null!;
    private Action<string> _originalReport = null!;
    private Func<TimeSpan> _originalClock = null!;
    private Func<string> _originalDump = null!;
    private TimeSpan _originalFirst, _originalEvery, _originalPoll, _originalDumpAfter;
    private int _dumps;

    /// <summary>The watchdog's time in these tests: it moves only when a test moves it.</summary>
    private TimeSpan _now;

    [SetUp]
    public void Setup()
    {
        _originalReport = TeardownWatchdog.Report;
        _originalFirst = TeardownWatchdog.FirstReportAfter;
        _originalEvery = TeardownWatchdog.ReportEvery;
        _originalPoll = TeardownWatchdog.PollEvery;
        _originalClock = TeardownWatchdog.Clock;
        _originalDump = TeardownWatchdog.Dump;
        _originalDumpAfter = TeardownWatchdog.DumpAfter;

        _reports = new ConcurrentQueue<string>();
        TeardownWatchdog.ResetForTests();
        TeardownWatchdog.Report = message => _reports.Enqueue(message);
        TeardownWatchdog.FirstReportAfter = TimeSpan.FromMilliseconds(100);
        TeardownWatchdog.ReportEvery = TimeSpan.FromMilliseconds(100);
        _dumps = 0;
        TeardownWatchdog.Dump = () =>
        {
            _dumps++;
            return "the.dmp";
        };
        // Out of the way of the tests that are about the reports.
        TeardownWatchdog.DumpAfter = TimeSpan.FromHours(1);
        // The timer is still created and stopped as in production, but never fires: each test
        // looks with TickForTests at a time it chose, so nothing depends on when a thread-pool
        // thread gets scheduled.
        TeardownWatchdog.PollEvery = Timeout.InfiniteTimeSpan;
        _now = TimeSpan.FromHours(1);
        TeardownWatchdog.Clock = () => _now;
    }

    [TearDown]
    public void TearDown()
    {
        TeardownWatchdog.ResetForTests();
        TeardownWatchdog.Report = _originalReport;
        TeardownWatchdog.FirstReportAfter = _originalFirst;
        TeardownWatchdog.ReportEvery = _originalEvery;
        TeardownWatchdog.PollEvery = _originalPoll;
        TeardownWatchdog.Clock = _originalClock;
        TeardownWatchdog.Dump = _originalDump;
        TeardownWatchdog.DumpAfter = _originalDumpAfter;
    }

    /// <summary>
    /// The watchdog cannot use the message collector - the collector runs its writers on the
    /// calling thread, and the calling thread is the one that is stuck - so it used to write to
    /// the log sink directly and ignore Options -> Logging entirely.
    /// </summary>
    [Test]
    public void TheDefaultReportHonoursTheWarningLoggingSetting()
    {
        bool originalWarnings = Settings.Default.TextLogMessageWriterWriteWarningMsgs;
        string directory = Path.Combine(Path.GetTempPath(), "mRemoteUG.Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string logFile = Path.Combine(directory, "watchdog.log");

        try
        {
            Logger.Instance.SetLogPath(logFile);

            Settings.Default.TextLogMessageWriterWriteWarningMsgs = false;
            string suppressed = "watchdog off " + Guid.NewGuid().ToString("N");
            _originalReport(suppressed);
            Assert.That(Contents(logFile), Does.Not.Contain(suppressed));

            Settings.Default.TextLogMessageWriterWriteWarningMsgs = true;
            string written = "watchdog on " + Guid.NewGuid().ToString("N");
            _originalReport(written);
            Assert.That(Contents(logFile), Does.Contain(written));
        }
        finally
        {
            Settings.Default.TextLogMessageWriterWriteWarningMsgs = originalWarnings;
            TestLog.Restore();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    private static string Contents(string path)
    {
        if (!File.Exists(path))
        {
            return string.Empty;
        }

        // The sink holds the file open, so read it sharing write access.
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var reader = new StreamReader(stream))
        {
            return reader.ReadToEnd();
        }
    }

    [Test]
    public void AStageThatDoesNotReturnIsReportedWithItsNameAndHowLongItHasBeenRunning()
    {
        TeardownWatchdog.Enter("[#7/server1] disposing the hosted control");
        _now += TimeSpan.FromSeconds(3);
        TeardownWatchdog.TickForTests();

        Assert.That(_reports, Has.Count.EqualTo(1), "The watchdog never reported a stalled stage.");

        string report = _reports.First();
        Assert.Multiple(() =>
        {
            Assert.That(report, Does.Contain("disposing the hosted control"),
                        "The report has to name the stage, or it cannot be acted on.");
            Assert.That(report, Does.Contain("#7/server1"),
                        "The report has to name the session.");
            Assert.That(report, Does.Contain("after 3 s"),
                        "The report has to say how long the stage has been running.");
        });
    }

    [Test]
    public void AStageIsNotReportedBeforeItsFirstReportIsDue()
    {
        TeardownWatchdog.Enter("[#1/server1] disposing the hosted control");
        _now += TimeSpan.FromMilliseconds(99);
        TeardownWatchdog.TickForTests();

        Assert.That(_reports, Is.Empty, "A stage that is merely slow was reported as stuck.");
    }

    [Test]
    public void AStageThatIsStillStuckIsReportedAgain()
    {
        TeardownWatchdog.Enter("[#1/server1] disposing the hosted control");

        for (int look = 0; look < 3; look++)
        {
            _now += TimeSpan.FromMilliseconds(100);
            TeardownWatchdog.TickForTests();
        }

        Assert.That(_reports, Has.Count.EqualTo(3),
                    "The watchdog reported once and then went quiet, so a long hang would look " +
                    "the same as a brief stall.");
    }

    [Test]
    public void AStageThatCompletesIsNotReported()
    {
        TeardownWatchdog.Enter("[#1/server1] disposing the hosted control");
        TeardownWatchdog.Leave();

        _now += TimeSpan.FromSeconds(30);
        TeardownWatchdog.TickForTests();

        Assert.That(_reports, Is.Empty,
                    "A teardown that finished normally must not put anything in the log.");
    }

    [Test]
    public void AStageThatStaysStuckIsDumpedOnceAndTheLogNamesTheFile()
    {
        TeardownWatchdog.DumpAfter = TimeSpan.FromSeconds(10);
        TeardownWatchdog.Enter("[#1/server1] disposing the hosted control");

        _now += TimeSpan.FromSeconds(9);
        TeardownWatchdog.TickForTests();
        Assert.That(_dumps, Is.Zero, "A stage that is merely slow was dumped.");

        _now += TimeSpan.FromSeconds(1);
        TeardownWatchdog.TickForTests();
        Assert.That(_dumps, Is.EqualTo(1));
        Assert.That(_reports.Last(), Does.Contain("the.dmp").And.Contain("#1/server1"));

        _now += TimeSpan.FromSeconds(10);
        TeardownWatchdog.TickForTests();
        TeardownWatchdog.Leave();
        TeardownWatchdog.Enter("[#2/server2] disposing the hosted control");
        _now += TimeSpan.FromSeconds(10);
        TeardownWatchdog.TickForTests();
        Assert.That(_dumps, Is.EqualTo(1), "One run wrote more than one dump.");
    }

    [Test]
    public void ADumpThatFailsIsReportedAndTheWatchdogCarriesOn()
    {
        TeardownWatchdog.DumpAfter = TimeSpan.FromSeconds(10);
        TeardownWatchdog.Dump = () => throw new InvalidOperationException("no room");
        TeardownWatchdog.Enter("[#1/server1] disposing the hosted control");

        _now += TimeSpan.FromSeconds(10);
        TeardownWatchdog.TickForTests();
        Assert.That(_reports.Last(), Does.Contain("no room"));

        _now += TimeSpan.FromSeconds(10);
        TeardownWatchdog.TickForTests();
        Assert.That(_reports.Last(), Does.Contain("still [#1/server1]").And.Contain("after 20 s"));
    }

    [Test]
    public void WorkOutsideATeardownIsWatchedOnlyWhileItRuns()
    {
        TeardownWatchdog.During("[#1/server1] disposing the parked control", () =>
        {
            _now += TimeSpan.FromSeconds(3);
            TeardownWatchdog.TickForTests();
        });

        Assert.That(_reports.Single(), Does.Contain("disposing the parked control").And.Contain("after 3 s"));
        Assert.That(TeardownWatchdog.IsTimerRunningForTests, Is.False,
                    "The watchdog kept polling after the work ended.");
    }

    [Test]
    public void WorkThatThrowsIsNoLongerWatched()
    {
        Assert.Throws<InvalidOperationException>(
            () => TeardownWatchdog.During("[#1/server1] work", () => throw new InvalidOperationException()));

        Assert.That(TeardownWatchdog.IsTimerRunningForTests, Is.False);
    }

    [Test]
    public void WorkInsideATeardownHandsTheWatchBackToItsStage()
    {
        TeardownWatchdog.Enter("[#1/server1] raising the Closed event");
        _now += TimeSpan.FromSeconds(3);

        // Leave() is what a whole teardown running inside the work would end with.
        TeardownWatchdog.During("[#2/server2] disposing the parked control", TeardownWatchdog.Leave);

        Assert.That(TeardownWatchdog.IsTimerRunningForTests, Is.True,
                    "The outer teardown is no longer being watched.");
        _now += TimeSpan.FromSeconds(1);
        TeardownWatchdog.TickForTests();
        Assert.That(_reports.Single(), Does.Contain("raising the Closed event").And.Contain("after 4 s"),
                    "The outer stage has to keep the time it had already been running.");
    }

    [Test]
    public void NothingIsPolledBeforeTheFirstTeardown()
    {
        Assert.That(TeardownWatchdog.IsTimerRunningForTests, Is.False);
    }

    /// <summary>
    /// The timer used to be created by the first close and then woke a thread-pool thread every
    /// second for the rest of the process, whether anything was being torn down or not (#383).
    /// </summary>
    [Test]
    public void TheTimerStopsWhenTheWatchedTeardownEnds()
    {
        TeardownWatchdog.Enter("[#1/server1] detaching handlers");
        Assert.That(TeardownWatchdog.IsTimerRunningForTests, Is.True,
                    "A teardown is being watched but nothing is polling it.");

        TeardownWatchdog.Leave();

        Assert.That(TeardownWatchdog.IsTimerRunningForTests, Is.False,
                    "The watchdog kept polling after the last teardown ended.");
    }

    [Test]
    public void TheNextTeardownStartsTheTimerAgainAndIsStillReported()
    {
        TeardownWatchdog.Enter("[#1/server1] detaching handlers");
        TeardownWatchdog.Leave();

        TeardownWatchdog.Enter("[#2/server2] disposing the hosted control");

        Assert.That(TeardownWatchdog.IsTimerRunningForTests, Is.True,
                    "A teardown after the first one is not being watched.");

        _now += TimeSpan.FromSeconds(1);
        TeardownWatchdog.TickForTests();
        Assert.That(_reports.Single(), Does.Contain("#2/server2"));
    }

    [Test]
    public void ASecondStageKeepsTheTimerRunning()
    {
        TeardownWatchdog.Enter("[#1/server1] detaching handlers");
        TeardownWatchdog.Enter("[#1/server1] releasing protocol resources");

        Assert.That(TeardownWatchdog.IsTimerRunningForTests, Is.True,
                    "Moving to the next stage of the same teardown stopped the watchdog.");
    }

    /// <summary>
    /// The one test of the real timer and the real clock: everything above drives the watchdog
    /// by hand, so this is what shows that, left alone, it does look.
    /// </summary>
    [Test]
    public void LeftAloneTheTimerReportsAStalledStage()
    {
        TeardownWatchdog.Clock = _originalClock;
        TeardownWatchdog.PollEvery = TimeSpan.FromMilliseconds(20);

        TeardownWatchdog.Enter("[#7/server1] disposing the hosted control");

        var deadline = Stopwatch.StartNew();
        while (_reports.IsEmpty && deadline.ElapsedMilliseconds < 5000)
        {
            Thread.Sleep(10);
        }

        Assert.That(_reports, Is.Not.Empty, "The timer never reported a stalled stage.");
    }
}
