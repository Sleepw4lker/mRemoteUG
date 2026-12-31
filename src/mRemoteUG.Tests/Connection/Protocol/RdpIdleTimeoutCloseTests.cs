using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// A session's idle timeout closes its Tab on an idle turn of the message loop, one session per
/// turn, and its alert comes after its own close (#241).
/// </summary>
/// <remarks>
/// Until #241 the close was posted with a plain <c>BeginInvoke</c>. COM pumps messages for any
/// outgoing call from an STA, and so does a modal message box, so a posted close is dispatched
/// inside whatever happens to be pumping: a <c>Reconnect</c> from a resize, a Disconnect from the
/// tree, or the alert of an earlier idle timeout, which ran the remaining sessions' closes from
/// inside its own modal loop. <c>RDPEvent_OnDisconnected</c> already queues its close for an idle
/// turn, which no pumping call raises (ProtocolBase's remarks on <c>PostToUiThreadWhenIdle</c>,
/// ADR-0005).
/// <para>
/// The RDP control is real, set up by <c>Initialize</c>; see <see cref="RdpSessionStandIn"/> for
/// what is stood in for. Posted work waits in <see cref="QueuedUiThreadInvoker"/> until the test
/// runs it, and <see cref="Application.RaiseIdle"/> is one idle turn.
/// </para>
/// </remarks>
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class RdpIdleTimeoutCloseTests
{
    private const short Up = 1;
    private static readonly int[] s_oneClosedPerTurn = { 0, 1, 2, 3 };

    private ConnectionWindow _window = null!;
    private QueuedUiThreadInvoker _uiThread = null!;
    private TimeSpan _sessionDownTimeoutBefore;

    /// <summary>Holds posted work until the test runs it.</summary>
    private sealed class QueuedUiThreadInvoker : IUiThreadInvoker
    {
        private readonly int _uiThreadId = Environment.CurrentManagedThreadId;
        private readonly Queue<Action> _posted = new();

        public bool OnUiThread => Environment.CurrentManagedThreadId == _uiThreadId;

        public void Post(Action action) => _posted.Enqueue(action);

        public void Send(Action action) => action();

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
        // A close of a session standing in as up waits this long for it to go down. Short, so a
        // red run of these tests does not take minutes.
        _sessionDownTimeoutBefore = RdpProtocol.SessionDownTimeout;
        RdpProtocol.SessionDownTimeout = TimeSpan.FromMilliseconds(150);
        ProtocolBase.ResetIdleQueueForTests();

        _window = new ConnectionWindow();
        _window.Show();
        _window.ClientSize = new Size(900, 650);
        _uiThread = new QueuedUiThreadInvoker();
    }

    [TearDown]
    public void TearDown()
    {
        RdpProtocol.SessionDownTimeout = _sessionDownTimeoutBefore;
        // Closed first, as the window's FormClosing does in the application (#423).
        ConnectionWindowSessions.CloseAll(_window);
        // Nothing may outlive the fixture: a live RDP control still alive at process exit
        // crashes the process.
        ProtocolBase.DrainQueuedTeardownsNow();
        DeferredControlDisposal.ResetForTests();
        _window?.Dispose();
        ProtocolBase.ResetIdleQueueForTests();
    }

    [Test]
    public void TheCloseWaitsForAnIdleTurnRatherThanRunningFromAPlainPost()
    {
        RdpSessionStandIn session = OpenAndLogOn("server241", alert: false);

        session.Raise("RDPEvent_OnIdleTimeoutNotification");
        // What any pumping call - a Reconnect, a Disconnect, a modal loop - would dispatch.
        _uiThread.RunPosted();
        bool closedByThePost = session.Closing;

        Application.RaiseIdle(EventArgs.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(closedByThePost, Is.False,
                        "The idle-timeout close ran from a plain post, which a pumping mstscax call or a " +
                        "modal loop dispatches inline.");
            Assert.That(session.Closing, Is.True, "The idle turn did not close the timed-out session.");
        });
    }

    [Test]
    public void SeveralTimeoutsCloseOneSessionPerIdleTurn()
    {
        RdpSessionStandIn[] sessions =
        [
            OpenAndLogOn("server241a", alert: false),
            OpenAndLogOn("server241b", alert: false),
            OpenAndLogOn("server241c", alert: false)
        ];

        foreach (RdpSessionStandIn session in sessions)
        {
            session.Raise("RDPEvent_OnIdleTimeoutNotification");
        }

        _uiThread.RunPosted();
        var closedAfterEachTurn = new List<int> { ClosedCount(sessions) };
        for (int turn = 0; turn < sessions.Length; turn++)
        {
            Application.RaiseIdle(EventArgs.Empty);
            _uiThread.RunPosted();
            closedAfterEachTurn.Add(ClosedCount(sessions));
        }

        Assert.That(closedAfterEachTurn, Is.EqualTo(s_oneClosedPerTurn),
                    "The timed-out sessions did not close one per idle turn, each on a clean stack.");
    }

    [Test]
    public void NoOtherSessionClosesInsideTheAlertsModalLoop()
    {
        RdpSessionStandIn first = OpenAndLogOn("server241a", alert: true);
        RdpSessionStandIn second = OpenAndLogOn("server241b", alert: true);
        bool secondClosedInsideTheAlert = false;
        first.WhileTheIdleTimeoutAlertIsUp = () =>
        {
            // The second session times out while the first one's alert is up, and the alert's
            // modal loop dispatches everything posted meanwhile.
            second.Raise("RDPEvent_OnIdleTimeoutNotification");
            _uiThread.RunPosted();
            secondClosedInsideTheAlert = second.Closing;
        };

        first.Raise("RDPEvent_OnIdleTimeoutNotification");
        _uiThread.RunPosted();
        Application.RaiseIdle(EventArgs.Empty);
        _uiThread.RunPosted();

        Assert.That(first.IdleTimeoutAlerts, Has.Count.EqualTo(1),
                    "The first session's alert never came, so the test proves nothing.");
        Assert.That(secondClosedInsideTheAlert, Is.False,
                    "Another session's Tab was torn down inside the idle-timeout alert's modal loop.");

        Application.RaiseIdle(EventArgs.Empty);
        _uiThread.RunPosted();

        Assert.That(second.Closing, Is.True, "The second session was never closed after the alert.");
    }

    [Test]
    public void TheAlertComesOnlyAfterItsOwnSessionClosedOnTheIdleTurn()
    {
        RdpSessionStandIn session = OpenAndLogOn("server241", alert: true);

        session.Raise("RDPEvent_OnIdleTimeoutNotification");
        _uiThread.RunPosted();
        int alertsBeforeTheIdleTurn = session.IdleTimeoutAlerts.Count;

        Application.RaiseIdle(EventArgs.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(alertsBeforeTheIdleTurn, Is.Zero,
                        "The alert came from a plain post, before the idle turn closed the session.");
            Assert.That(session.IdleTimeoutAlerts, Has.Count.EqualTo(1), "RDPAlertIdleTimeout is on: one alert.");
            Assert.That(session.IdleTimeoutAlerts.Select(alert => alert.ClosedFirst), Is.All.True,
                        "The alert came before its own session's Tab had started to close.");
        });
    }

    /// <summary>The guard: with RDPAlertIdleTimeout off there is no alert, and the Tab still closes.</summary>
    [Test]
    public void WithTheAlertOffTheSessionClosesWithoutOne()
    {
        RdpSessionStandIn session = OpenAndLogOn("server241", alert: false);

        session.Raise("RDPEvent_OnIdleTimeoutNotification");
        _uiThread.RunPosted();
        Application.RaiseIdle(EventArgs.Empty);
        _uiThread.RunPosted();

        Assert.Multiple(() =>
        {
            Assert.That(session.IdleTimeoutAlerts, Is.Empty, "An alert came with RDPAlertIdleTimeout off.");
            Assert.That(session.Closing, Is.True, "The timed-out session was not closed.");
        });
    }

    private RdpSessionStandIn OpenAndLogOn(string name, bool alert)
    {
        var info = new ConnectionInfo
        {
            Name = name,
            Hostname = "127.0.0.41",
            Resolution = RdpProtocol.RDPResolutions.FitToWindow,
            RDPAlertIdleTimeout = alert,
            RDPMinutesToIdleTimeout = 1
        };
        ConnectionTabPage tabPage = _window.AddConnectionTab(info)
            ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        var session = new RdpSessionStandIn();
        session.InterfaceControl = new InterfaceControl(tabPage, session, info);
        session.UiThreadInvoker = _uiThread;
        Assert.That(session.Initialize(), Is.True,
                    "RdpProtocol.Initialize() failed - no RDP ActiveX control could be created.");

        // Whatever the layout posted while the Tab was built runs now, not in the middle of a test.
        MessagePump.UntilIdle();
        _uiThread.RunPosted();

        session.ConnectedState = Up;
        session.LogOn();
        _uiThread.RunPosted();
        session.ForgetCalls();
        return session;
    }

    private static int ClosedCount(IEnumerable<RdpSessionStandIn> sessions) =>
        sessions.Count(session => session.Closing);
}
