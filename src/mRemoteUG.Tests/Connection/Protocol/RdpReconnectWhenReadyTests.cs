using System.Diagnostics.CodeAnalysis;
using System.Timers;

using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tools;
using mRemoteUG.UI;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// The application's own reconnect, "Reconnect when ready" on the reconnect group: checked on
/// the timer thread, connected on the UI thread, once (#244, #214, ADR-0054).
/// </summary>
/// <remarks>
/// The RDP control is real, set up by <c>Initialize</c>. What is stood in for is the server (the
/// port check), the connect itself, and the UI thread's queue: work posted to it waits in
/// <see cref="QueuedUiThreadInvoker"/> until the test runs it, which is how a busy UI thread
/// looks from the timer thread. The timer is not started by anything here: its ticks are made
/// by calling the handler, the way the timer calls it.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class RdpReconnectWhenReadyTests
{
    private const int DiscReasonNetworkLost = 2308;

    private ConnectionWindow _window = null!;
    private RdpSessionStandIn _session = null!;
    private QueuedUiThreadInvoker _uiThread = null!;

    /// <summary>Holds posted work until the test runs it, as a UI thread busy elsewhere would.</summary>
    private sealed class QueuedUiThreadInvoker : IUiThreadInvoker
    {
        private readonly int _uiThreadId = Environment.CurrentManagedThreadId;
        private readonly Queue<Action> _posted = new();

        public bool OnUiThread => Environment.CurrentManagedThreadId == _uiThreadId;

        public int Waiting => _posted.Count;

        public void Post(Action action) => _posted.Enqueue(action);

        public void Send(Action action) => action();

        /// <summary>The UI thread gets round to everything posted so far, and what that posts.</summary>
        public void RunPosted()
        {
            while (_posted.Count > 0)
            {
                _posted.Dequeue()();
            }
        }
    }

    [SetUp]
    public void Setup()
    {
        _window = new ConnectionWindow();
        _window.Show();
        var info = new ConnectionInfo { Name = "server7", Hostname = "127.0.0.8" };
        ConnectionTabPage tabPage = _window.AddConnectionTab(info)
            ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        _session = new RdpSessionStandIn();
        _session.InterfaceControl = new InterfaceControl(tabPage, _session, info);
        _uiThread = new QueuedUiThreadInvoker();
        _session.UiThreadInvoker = _uiThread;
        Assert.That(_session.Initialize(), Is.True,
                    "RdpProtocol.Initialize() failed - no RDP ActiveX control could be created.");
    }

    [TearDown]
    public void TearDown()
    {
        // Closed first, as the window's FormClosing does in the application (#423).
        ConnectionWindowSessions.CloseAll(_window);
        _window?.Dispose();
        ProtocolBase.ResetIdleQueueForTests();
    }

    [Test]
    public void TheReconnectTimerFiresOnceAndIsReArmedByHand()
    {
        Assert.That(_session.TmrReconnect.AutoReset, Is.False,
                    "A repeating timer lets a second check start while the first is still running.");
    }

    [Test]
    public void TwoChecksThatBothFindTheServerReadyConnectOnce()
    {
        WaitToReconnectWhenReady();
        _session.ServerReachable = true;

        Tick();
        Tick();
        _uiThread.RunPosted();

        Assert.Multiple(() =>
        {
            Assert.That(_session.SessionReconnects, Is.EqualTo(1),
                        "Two checks that overlapped behind a busy UI thread connected twice.");
            Assert.That(_session.ReconnectGroupUp, Is.Null,
                        "The reconnect group is still up after the session was reconnected.");
        });
    }

    [Test]
    public void TheConnectIsMadeOnTheUiThreadNotTheTimerThread()
    {
        WaitToReconnectWhenReady();
        _session.ServerReachable = true;

        Tick();

        Assert.That(_session.SessionReconnects, Is.Zero,
                    "The check connected from the timer thread instead of posting to the UI thread.");

        _uiThread.RunPosted();

        Assert.That(_session.SessionReconnects, Is.EqualTo(1));
    }

    [Test]
    public void ATabClosedWhileTheConnectWaitsForTheUiThreadDoesNotConnect()
    {
        WaitToReconnectWhenReady();
        _session.ServerReachable = true;

        Tick();
        _session.Close();
        _uiThread.RunPosted();

        Assert.That(_session.SessionReconnects, Is.Zero, "The torn-down session was connected again.");
    }

    [Test]
    public void AFailedConnectBringsTheGroupBackUntickedAndSaysSo()
    {
        WaitToReconnectWhenReady();
        _session.ServerReachable = true;
        _session.ReconnectThrows = true;

        string[] logged = Logged(() =>
        {
            Tick();
            _uiThread.RunPosted();
        });

        ReconnectGroup? group = _session.ReconnectGroupUp;
        Assert.Multiple(() =>
        {
            Assert.That(_session.SessionReconnects, Is.EqualTo(1));
            Assert.That(group, Is.Not.Null, "After a failed connect the Tab has no reconnect group.");
            Assert.That(group?.IsDisposed, Is.False);
            Assert.That(group?.Parent, Is.Not.Null, "The new reconnect group is not on the Tab.");
            Assert.That(group?.ReconnectWhenReady, Is.False,
                        "The group came back ticked, which retries the failed connect by itself.");
            Assert.That(logged, Has.Some.Contains("127.0.0.8"), "The failed connect was not reported.");
            Assert.That(_session.TmrReconnect.Enabled, Is.True,
                        "The server status stopped being checked after the failed connect.");
        });
    }

    [Test]
    public void AfterAFailedConnectTheNextReadyCheckDoesNotConnectByItself()
    {
        WaitToReconnectWhenReady();
        _session.ServerReachable = true;
        _session.ReconnectThrows = true;
        Tick();
        _uiThread.RunPosted();
        _session.ReconnectThrows = false;

        Tick();
        _uiThread.RunPosted();

        Assert.That(_session.SessionReconnects, Is.EqualTo(1), "A failed connect was retried automatically.");
    }

    [Test]
    public void ACheckThatFindsTheServerDownReArmsTheTimer()
    {
        WaitToReconnectWhenReady();
        _session.ServerReachable = false;
        _session.TmrReconnect.Stop();

        Tick();
        _uiThread.RunPosted();

        Assert.Multiple(() =>
        {
            Assert.That(_session.SessionReconnects, Is.Zero);
            Assert.That(_session.TmrReconnect.Enabled, Is.True, "The check did not re-arm the timer.");
            Assert.That(_session.ReconnectGroupUp?.ServerReady, Is.False);
        });
    }

    [Test]
    public void ACheckThatPostsTheConnectDoesNotReArmTheTimer()
    {
        WaitToReconnectWhenReady();
        _session.ServerReachable = true;
        _session.TmrReconnect.Stop();

        Tick();
        _uiThread.RunPosted();

        Assert.That(_session.TmrReconnect.Enabled, Is.False,
                    "The timer was re-armed after the connect was made, so the checks carry on.");
    }

    [Test]
    public void ACheckAfterTheTeardownDoesNotReArmTheTimer()
    {
        WaitToReconnectWhenReady();
        _session.ServerReachable = false;
        Tick();
        _session.Close();

        Assert.DoesNotThrow(() =>
        {
            _uiThread.RunPosted();
            Tick();
            _uiThread.RunPosted();
        });
        Assert.That(_session.TmrReconnect.Enabled, Is.False, "The timer was re-armed after the teardown.");
    }

    /// <summary>
    /// A dropped Tab may stay open for days, so unticked the port is checked at once and then only
    /// every 30 s, and every 2 s only while someone waits for it (#515).
    /// </summary>
    [Test]
    public void TheServerIsCheckedOftenOnlyWhileTheBoxIsTicked()
    {
        _session.Raise("RDPEvent_OnDisconnected", DiscReasonNetworkLost);
        AssertNextCheckIn(TimeSpan.FromMilliseconds(1), "the drop");

        Check();
        AssertNextCheckIn(TimeSpan.FromSeconds(30), "a check with the box unticked");

        _session.ReconnectGroupUp!.ReconnectWhenReady = true;
        AssertNextCheckIn(TimeSpan.FromMilliseconds(1), "ticking the box");

        Check();
        AssertNextCheckIn(TimeSpan.FromSeconds(2), "a check with the box ticked");

        _session.ReconnectGroupUp!.ReconnectWhenReady = false;
        AssertNextCheckIn(TimeSpan.FromSeconds(30), "unticking the box");

        void Check()
        {
            Tick();
            _uiThread.RunPosted();
        }

        void AssertNextCheckIn(TimeSpan delay, string after) =>
            Assert.That(_session.CheckDelays[^1], Is.EqualTo(delay), $"The next check after {after}.");
    }

    /// <summary>Ticking the box while a check is running starts no second one: that check reads the box.</summary>
    [Test]
    public void TickingTheBoxDuringACheckIsLeftToThatCheck()
    {
        _session.Raise("RDPEvent_OnDisconnected", DiscReasonNetworkLost);
        _session.ServerReachable = true;
        Tick();
        int started = _session.CheckDelays.Count;

        _session.ReconnectGroupUp!.ReconnectWhenReady = true;

        Assert.That(_session.CheckDelays, Has.Count.EqualTo(started), "A second check was started.");
        _uiThread.RunPosted();
        Assert.That(_session.SessionReconnects, Is.EqualTo(1), "The check under way did not see the tick.");
    }

    /// <summary>The timer can fire just as the box starts it again. The second tick checks nothing.</summary>
    [Test]
    public void ATickDuringACheckMakesNoSecondCheck()
    {
        _session.Raise("RDPEvent_OnDisconnected", DiscReasonNetworkLost);
        _session.DuringThePortCheck = () =>
        {
            _session.DuringThePortCheck = null;
            Tick();
        };

        Tick();
        Tick();

        Assert.That(_session.PortChecks, Is.EqualTo(1), "Two checks ran at once.");

        _uiThread.RunPosted();
        Tick();
        Assert.That(_session.PortChecks, Is.EqualTo(2), "No check runs after the first one has finished.");
    }

    [Test]
    public void TheBoxStartsNoCheckOnceTheTabIsClosed()
    {
        _session.Raise("RDPEvent_OnDisconnected", DiscReasonNetworkLost);
        ReconnectGroup group = _session.ReconnectGroupUp!;
        _session.Close();
        int started = _session.CheckDelays.Count;

        Assert.DoesNotThrow(() => group.ReconnectWhenReady = true);

        Assert.That(_session.CheckDelays, Has.Count.EqualTo(started));
        Assert.That(_session.TmrReconnect.Enabled, Is.False);
    }

    /// <summary>The session drops, and the user ticks "Reconnect when ready" on the group that comes up.</summary>
    private void WaitToReconnectWhenReady()
    {
        _session.Raise("RDPEvent_OnDisconnected", DiscReasonNetworkLost);
        _uiThread.RunPosted();
        ReconnectGroup group = _session.ReconnectGroupUp
            ?? throw new AssertionException("The disconnect put up no reconnect group.");
        group.ReconnectWhenReady = true;
    }

    /// <summary>One tick of the reconnect timer, made the way the timer makes it.</summary>
    private void Tick() => _session.TmrReconnectElapsed(_session.TmrReconnect, new ElapsedEventArgs(DateTime.Now));

    private static string[] Logged(Action action)
    {
        using var recorder = new MessageRecorder();
        action();
        return recorder.Messages.Select(m => m.Text).ToArray();
    }
}
