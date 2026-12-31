using System.Diagnostics.CodeAnalysis;
using System.Timers;

using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tools;
using mRemoteUG.UI;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// A session opened again by either reconnect starts with none of the last session's state
/// (#238).
/// </summary>
/// <remarks>
/// One <see cref="RdpProtocol"/> opens more than one session, and neither reconnect comes
/// through <see cref="RdpProtocol.Connect"/>: the application's own calls the control's
/// <c>Connect()</c> straight (ADR-0054), and mstscax's own never enters managed code except to
/// raise <c>OnAutoReconnecting2</c>. Until #238 the per-session state was reset only in
/// <c>Connect()</c>, so a session that had once logged on counted as logged on through every
/// reconnect after it. A Tab closed during the new logon then had <c>RequestClose</c> and
/// <c>Disconnect</c> called on it inline, on the UI thread, mid-handshake - the hang ADR-0005
/// exists to avoid - and a resize while the session was down talked to a control with no
/// session.
/// <para>
/// The RDP control is real, set up by <c>Initialize</c>. What is stood in for is everything only
/// a live session answers - see <see cref="RdpSessionStandIn"/> - including what the control's
/// <c>Connected</c> reads. What it reads during mstscax's own reconnect is not measured; the
/// tests below take it to be "connecting", and the lab run on #238 logs it.
/// </para>
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class RdpSessionStateAcrossReconnectTests
{
    private const int DockedDpi = 192;
    private const int UndockedDpi = 144;
    private const int DiscReasonNetworkLost = 2308;
    private const short Down = 0;
    private const short Up = 1;
    private const short Connecting = 2;

    private ConnectionWindow _window = null!;
    private RdpSessionStandIn _session = null!;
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
        // A close that runs the inline path against a session standing in as up waits this long
        // for it to go down. Short, so a red run of these tests does not take minutes.
        _sessionDownTimeoutBefore = RdpProtocol.SessionDownTimeout;
        RdpProtocol.SessionDownTimeout = TimeSpan.FromMilliseconds(150);

        _window = new ConnectionWindow();
        _window.Show();
        _window.ClientSize = new Size(900, 650);
        var info = new ConnectionInfo
        {
            Name = "server9",
            Hostname = "127.0.0.10",
            Resolution = RdpProtocol.RDPResolutions.FitToWindow,
            AutomaticResize = true
        };
        ConnectionTabPage tabPage = _window.AddConnectionTab(info)
            ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        _session = new RdpSessionStandIn { Dpi = DockedDpi };
        _session.InterfaceControl = new InterfaceControl(tabPage, _session, info);
        _uiThread = new QueuedUiThreadInvoker();
        _session.UiThreadInvoker = _uiThread;
        Assert.That(_session.Initialize(), Is.True,
                    "RdpProtocol.Initialize() failed - no RDP ActiveX control could be created.");

        // Whatever the layout posted while the Tab was built runs now, not in the middle of a test.
        MessagePump.UntilIdle();
        _session.ForgetCalls();
    }

    [TearDown]
    public void TearDown()
    {
        RdpProtocol.SessionDownTimeout = _sessionDownTimeoutBefore;
        // Closed first, as the window's FormClosing does in the application (#423).
        ConnectionWindowSessions.CloseAll(_window);
        // Nothing may outlive the fixture: a live RDP control still alive at process exit
        // crashes the process.
        DeferredControlDisposal.ResetForTests();
        _window?.Dispose();
        ProtocolBase.ResetIdleQueueForTests();
    }

    /// <summary>
    /// Path A of #238: the application's own reconnect, after a completed logon, and the Tab
    /// closed while the new session logs on.
    /// </summary>
    /// <param name="serverScreenUp">
    /// Whether the new session has reached <c>OnConnected</c> - the server's logon screen is up,
    /// <c>Connected</c> reads 1 - or is still connecting, <c>Connected</c> 2.
    /// </param>
    [TestCase(false)]
    [TestCase(true)]
    public void ACloseDuringTheLogonAfterOurOwnReconnectParksTheControl(bool serverScreenUp)
    {
        LogOn();
        Drop();
        ReconnectWhenReady();
        _session.ConnectedState = Connecting;
        if (serverScreenUp)
        {
            _session.Raise("RDPEvent_OnConnected");
            _session.ConnectedState = Up;
        }

        Control control = HostedControl();
        _session.Close();
        MessagePump.UntilIdle();

        AssertParkedUntouched(control);

        // Parked is not abandoned: once the session is down the control goes on an idle turn.
        _session.ConnectedState = Down;
        DeferredControlDisposal.RunOneIdleTurnForTests();
        Assert.That(control.IsDisposed, Is.True, "The parked control was never disposed.");
    }

    /// <summary>
    /// Path B of #238: mstscax's own reconnect, after a completed logon, and the Tab closed while
    /// it runs.
    /// </summary>
    [Test]
    public void ACloseDuringMstscaxsOwnReconnectParksTheControl()
    {
        LogOn();
        _session.Raise("RDPEvent_OnAutoReconnecting2", DiscReasonNetworkLost, true, 1, 20);
        _session.ConnectedState = Connecting;

        Control control = HostedControl();
        _session.Close();
        MessagePump.UntilIdle();

        AssertParkedUntouched(control);
    }

    /// <summary>
    /// The guard on the two above: a session that is down is settled, and its Tab closes the way
    /// it always did, without parking.
    /// </summary>
    [Test]
    public void ClosingASessionThatIsDownStillDisposesItWithoutParking()
    {
        LogOn();
        Drop();

        Control control = HostedControl();
        _session.Close();
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(control.IsDisposed, Is.True, "A session that is down was not disposed.");
            Assert.That(DeferredControlDisposal.Count, Is.Zero, "A session that is down was parked.");
            Assert.That(_session.DisconnectCalls, Is.Zero,
                        "A session that is already down was told to disconnect.");
        });
    }

    [Test]
    public void AResizeWhileTheSessionIsDownAsksTheSessionNothing()
    {
        LogOn();
        Drop();
        _session.ForgetCalls();
        // Were it asked, the session would refuse the way that latches and falls back to a
        // reconnect - the second reconnect stacked on the first that #238 describes.
        _session.RefuseForGood = true;
        _session.Dpi = UndockedDpi;

        _session.Resize();

        Assert.Multiple(() =>
        {
            Assert.That(_session.Attempts, Is.Empty,
                        "A resize while the session was down sent a layout to a control with no session.");
            Assert.That(_session.Reconnects, Is.Zero,
                        "A resize while the session was down reconnected it.");
        });
    }

    /// <summary>
    /// The resize gate on its own: a logon reported while the session is down - out of order, or
    /// late - does not open it.
    /// </summary>
    [Test]
    public void AResizeWaitsForTheSessionToBeConnectedNotOnlyLoggedOn()
    {
        LogOn();
        Drop();
        _session.Raise("RDPEvent_OnLoginComplete");
        _session.ForgetCalls();
        _session.Dpi = UndockedDpi;

        _session.Resize();

        Assert.Multiple(() =>
        {
            Assert.That(_session.Attempts, Is.Empty,
                        "The resize talked to a session that is not connected.");
            Assert.That(_session.Reconnects, Is.Zero);
        });
    }

    [Test]
    public void ARefusalLatchedInOneSessionIsNotHeldAgainstTheOneAfterOurReconnect()
    {
        LogOn();
        LatchARefusal();
        Drop();
        ReconnectWhenReady();
        _session.ForgetCalls();

        _session.Raise("RDPEvent_OnConnected");
        _session.Raise("RDPEvent_OnLoginComplete");

        AssertTheNewSessionWasToldItsScale();
    }

    [Test]
    public void ARefusalLatchedInOneSessionIsNotHeldAgainstTheOneAfterMstscaxsReconnect()
    {
        LogOn();
        LatchARefusal();
        _session.Raise("RDPEvent_OnAutoReconnecting2", DiscReasonNetworkLost, true, 1, 20);
        _session.Raise("RDPEvent_OnAutoReconnected");
        _session.ForgetCalls();

        // OnLoginComplete follows mstscax's own reconnect, measured (ADR-0028, 2026-11-17).
        _session.Raise("RDPEvent_OnLoginComplete");

        AssertTheNewSessionWasToldItsScale();
    }

    [Test]
    public void ADropAfterALogonLogsTheStateItForgets()
    {
        // The line that says what the last session left behind is what a lab log of #238 reads
        // the reconnect by, so it is written whenever there is something to forget.
        LogOn();
        using var recorder = new MessageRecorder();

        Drop();

        Assert.That(recorder.Matching(MessageClass.DebugMsg,
                                      "forgetting the last session's state (logon complete True"),
                    Has.Count.EqualTo(1));
    }

    [Test]
    public void ADropBeforeAnyLogonHasNothingToForgetAndSaysNothing()
    {
        using var recorder = new MessageRecorder();

        _session.ConnectedState = Down;
        _session.Raise("RDPEvent_OnDisconnected", DiscReasonNetworkLost);
        _uiThread.RunPosted();

        Assert.That(recorder.Matching(MessageClass.DebugMsg, "forgetting the last session's state"), Is.Empty);
    }

    /// <summary>Connects and logs on, with the control reading connected.</summary>
    private void LogOn()
    {
        _session.ConnectedState = Up;
        _session.LogOn();
        Assert.That(_session.LoggedOn, Is.True, "The session did not reach a completed logon.");
    }

    /// <summary>The session drops, and the reconnect group comes up.</summary>
    private void Drop()
    {
        _session.ConnectedState = Down;
        _session.Raise("RDPEvent_OnDisconnected", DiscReasonNetworkLost);
        _uiThread.RunPosted();
        Assert.That(_session.ReconnectGroupUp, Is.Not.Null, "The disconnect put up no reconnect group.");
    }

    /// <summary>The user ticks "Reconnect when ready", the server answers, and the session is opened again.</summary>
    private void ReconnectWhenReady()
    {
        ReconnectGroup group = _session.ReconnectGroupUp
            ?? throw new AssertionException("No reconnect group is up.");
        group.ReconnectWhenReady = true;
        _session.ServerReachable = true;

        _session.TmrReconnectElapsed(_session.TmrReconnect, new ElapsedEventArgs(DateTime.Now));
        _uiThread.RunPosted();

        Assert.That(_session.SessionReconnects, Is.EqualTo(1), "The reconnect did not open the session again.");
    }

    /// <summary>A resize the session refuses for good: the latch, and a reconnect to resize.</summary>
    private void LatchARefusal()
    {
        _session.RefuseForGood = true;
        _session.Dpi = UndockedDpi;
        _session.Resize();
        Assume.That(_session.Reconnects, Is.EqualTo(1),
                    "The refusal did not latch, so these tests cannot see whether it carries over.");
        _session.RefuseForGood = false;
    }

    private void AssertTheNewSessionWasToldItsScale()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_session.Taken, Is.Not.Empty,
                        "The logon of the new session sent it nothing: the last session's refusal " +
                        "was held against it.");
            Assert.That(_session.Taken.Select(layout => layout.DesktopScale),
                        Has.All.EqualTo(RdpDisplayScale.DesktopScaleFactor(UndockedDpi)));
            Assert.That(_session.Reconnects, Is.Zero, "The new session was resized by reconnecting.");
        });
    }

    private void AssertParkedUntouched(Control control)
    {
        Assert.Multiple(() =>
        {
            Assert.That(_session.DisconnectCalls, Is.Zero,
                        "The teardown told a session that was still logging on to disconnect, inline " +
                        "on the UI thread - the call ADR-0005 keeps off a handshake in flight.");
            Assert.That(control.IsDisposed, Is.False, "The control was disposed mid-logon.");
            Assert.That(DeferredControlDisposal.Count, Is.EqualTo(1),
                        "The control was not parked, so the close ran the inline teardown.");
        });
    }

    private Control HostedControl() =>
        _session.HostedControl ?? throw new AssertionException("Initialize left no hosted control.");
}
