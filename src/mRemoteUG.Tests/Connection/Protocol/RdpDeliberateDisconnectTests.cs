using System.Diagnostics.CodeAnalysis;

using MSTSCLib;

using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Container;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI;
using mRemoteUG.UI.Controls;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// Disconnect from the tree leaves a logon in progress alone, and a deliberate disconnect puts up
/// no reconnect group (#240).
/// </summary>
/// <remarks>
/// Until #240, <see cref="RdpProtocol.Disconnect"/> called the control's <c>Disconnect()</c> inline
/// on the UI thread whatever state the session was in, so disconnecting a folder whose sessions
/// were still logging on interrupted each handshake in turn - the call ADR-0005 keeps off a
/// session that has not settled. And with the reconnect option of the time on, every disconnect put
/// up a reconnect group, the user's own and a logoff from inside the session included.
/// <para>
/// The RDP control is real, set up by <c>Initialize</c>. What only a live session answers - its
/// <c>Connected</c>, its extended disconnect reason, the disconnect itself - is stood in for; see
/// <see cref="RdpSessionStandIn"/>.
/// </para>
/// </remarks>
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class RdpDeliberateDisconnectTests
{
    private const int DiscReasonRemoteByUser = 2;
    private const int DiscReasonNetworkLost = 2308;
    private const short Down = 0;
    private const short Up = 1;
    private const short Connecting = 2;

    private ConnectionWindow _window = null!;
    private ConnectionInfo _info = null!;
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
        ProtocolBase.ResetIdleQueueForTests();

        _window = new ConnectionWindow();
        _window.Show();
        _window.ClientSize = new Size(900, 650);
        _uiThread = new QueuedUiThreadInvoker();
        (_info, _session) = Open("server240");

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
    /// Part 1: a session still logging on is closed through the ADR-0005 path, not disconnected
    /// inline.
    /// </summary>
    /// <param name="serverScreenUp">
    /// Whether the session has reached <c>OnConnected</c> - <c>Connected</c> reads 1 - or is still
    /// connecting, <c>Connected</c> 2.
    /// </param>
    [TestCase(false)]
    [TestCase(true)]
    public void DisconnectDuringALogonParksTheControlAndDisconnectsNothingInline(bool serverScreenUp)
    {
        StartALogon(_session, serverScreenUp);
        Control control = HostedControl(_session);

        _session.Disconnect();
        MessagePump.UntilIdle();

        AssertParkedUntouched(_session, control);

        // Parked is not abandoned: once the session is down the control goes on an idle turn.
        _session.ConnectedState = Down;
        DeferredControlDisposal.RunOneIdleTurnForTests();
        Assert.That(control.IsDisposed, Is.True, "The parked control was never disposed.");
    }

    /// <summary>The guard on part 1: a session that has logged on is disconnected as before.</summary>
    [Test]
    public void DisconnectOnALoggedOnSessionStillDisconnectsIt()
    {
        LogOn(_session);
        Control control = HostedControl(_session);

        _session.Disconnect();
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(_session.InlineDisconnectCalls, Is.EqualTo(1),
                        "Disconnect did not disconnect a session that had logged on.");
            Assert.That(_session.Closing, Is.False,
                        "Disconnect closed a logged-on session instead of disconnecting it.");
            Assert.That(control.IsDisposed, Is.False);
            Assert.That(DeferredControlDisposal.Count, Is.Zero);
        });
    }

    /// <summary>
    /// The folder loop in the tree's Disconnect, over RDP sessions that close instead of
    /// disconnecting: every one is reached, and none is interrupted.
    /// </summary>
    [Test]
    public void DisconnectingAFolderOfSessionsStillLoggingOnParksEveryOne()
    {
        var folder = new ContainerInfo { Name = "folder240" };
        folder.AddChild(_info);
        (ConnectionInfo secondInfo, RdpSessionStandIn second) = Open("server240b");
        folder.AddChild(secondInfo);
        _info.OpenConnections.Add(_session);
        secondInfo.OpenConnections.Add(second);
        StartALogon(_session, serverScreenUp: true);
        StartALogon(second, serverScreenUp: false);
        Control firstControl = HostedControl(_session);
        Control secondControl = HostedControl(second);

        ConnectionContextMenu.DisconnectConnection(folder);
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(_session.InlineDisconnectCalls + second.InlineDisconnectCalls, Is.Zero,
                        "A session still logging on was disconnected inline on the UI thread.");
            Assert.That(_session.DisconnectCalls + second.DisconnectCalls, Is.Zero,
                        "The teardown told a session still logging on to disconnect.");
            Assert.That(_session.Closing && second.Closing, Is.True,
                        "The folder's Disconnect did not close every session still logging on.");
            Assert.That(firstControl.IsDisposed || secondControl.IsDisposed, Is.False,
                        "A control was disposed mid-logon.");
            Assert.That(DeferredControlDisposal.Count, Is.EqualTo(2), "Not every control was parked.");
        });
    }

    /// <summary>
    /// Part 2: a disconnect or logoff someone asked for closes the Tab.
    /// </summary>
    [TestCase(ExtendedDisconnectReasonCode.exDiscReasonAPIInitiatedDisconnect)]
    [TestCase(ExtendedDisconnectReasonCode.exDiscReasonAPIInitiatedLogoff)]
    [TestCase(ExtendedDisconnectReasonCode.exDiscReasonRpcInitiatedDisconnectByUser)]
    [TestCase(ExtendedDisconnectReasonCode.exDiscReasonLogoffByUser)]
    public void ADeliberateDisconnectPutsUpNoReconnectGroupAndClosesTheTab(ExtendedDisconnectReasonCode reason)
    {
        LogOn(_session);
        Control control = HostedControl(_session);

        DropWith(reason, DiscReasonRemoteByUser);

        Assert.Multiple(() =>
        {
            Assert.That(_session.ReconnectGroupUp, Is.Null,
                        $"A deliberate disconnect ({reason}) put up a reconnect group.");
            Assert.That(_session.Closing, Is.True, $"A deliberate disconnect ({reason}) left the Tab open.");
            Assert.That(control.IsDisposed, Is.True, "The Tab's control was not released.");
        });
    }

    /// <summary>
    /// The guard on part 2: a network drop, a server error, or the server going down for a restart
    /// still offers the reconnect.
    /// </summary>
    [TestCase(ExtendedDisconnectReasonCode.exDiscReasonNoInfo, DiscReasonNetworkLost)]
    [TestCase(ExtendedDisconnectReasonCode.exDiscReasonServerDeniedConnection, DiscReasonRemoteByUser)]
    [TestCase(ExtendedDisconnectReasonCode.exDiscReasonShutdown, DiscReasonRemoteByUser)]
    [TestCase(ExtendedDisconnectReasonCode.exDiscReasonReboot, DiscReasonRemoteByUser)]
    public void ADisconnectNobodyAskedForStillPutsUpTheReconnectGroup(
        ExtendedDisconnectReasonCode reason, int discReason)
    {
        LogOn(_session);
        Control control = HostedControl(_session);

        DropWith(reason, discReason);

        Assert.Multiple(() =>
        {
            Assert.That(_session.ReconnectGroupUp, Is.Not.Null,
                        $"A disconnect for {reason} put up no reconnect group.");
            Assert.That(_session.Closing, Is.False, $"A disconnect for {reason} closed the Tab.");
            Assert.That(control.IsDisposed, Is.False);
        });
    }

    private (ConnectionInfo, RdpSessionStandIn) Open(string name)
    {
        var info = new ConnectionInfo
        {
            Name = name,
            Hostname = "127.0.0.40",
            Resolution = RdpProtocol.RDPResolutions.FitToWindow,
            AutomaticResize = true
        };
        ConnectionTabPage tabPage = _window.AddConnectionTab(info)
            ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        var session = new RdpSessionStandIn();
        session.InterfaceControl = new InterfaceControl(tabPage, session, info);
        session.UiThreadInvoker = _uiThread;
        Assert.That(session.Initialize(), Is.True,
                    "RdpProtocol.Initialize() failed - no RDP ActiveX control could be created.");
        return (info, session);
    }

    /// <summary>A session that has started its logon and not finished it.</summary>
    private static void StartALogon(RdpSessionStandIn session, bool serverScreenUp)
    {
        session.ConnectedState = Connecting;
        if (serverScreenUp)
        {
            session.Raise("RDPEvent_OnConnected");
            session.ConnectedState = Up;
        }

        Assert.That(session.LoggedOn, Is.False, "The session counts as logged on before its logon completed.");
    }

    /// <summary>Connects and logs on, with the control reading connected.</summary>
    private static void LogOn(RdpSessionStandIn session)
    {
        session.ConnectedState = Up;
        session.LogOn();
        Assert.That(session.LoggedOn, Is.True, "The session did not reach a completed logon.");
    }

    /// <summary>The session goes down for <paramref name="reason"/>, and whatever follows runs.</summary>
    private void DropWith(ExtendedDisconnectReasonCode reason, int discReason)
    {
        _session.ExtendedReason = reason;
        _session.ConnectedState = Down;
        _session.Raise("RDPEvent_OnDisconnected", discReason);
        _uiThread.RunPosted();
        ProtocolBase.DrainQueuedTeardownsNow();
        _uiThread.RunPosted();
    }

    private static void AssertParkedUntouched(RdpSessionStandIn session, Control control)
    {
        Assert.Multiple(() =>
        {
            Assert.That(session.InlineDisconnectCalls, Is.Zero,
                        "Disconnect interrupted a session still logging on, inline on the UI thread - " +
                        "the call ADR-0005 keeps off a handshake in flight.");
            Assert.That(session.DisconnectCalls, Is.Zero,
                        "The teardown told a session still logging on to disconnect.");
            Assert.That(session.Closing, Is.True, "Disconnect did not close a session still logging on.");
            Assert.That(control.IsDisposed, Is.False, "The control was disposed mid-logon.");
            Assert.That(DeferredControlDisposal.Count, Is.EqualTo(1),
                        "The control was not parked, so the close ran the inline teardown.");
        });
    }

    private static Control HostedControl(RdpSessionStandIn session) =>
        session.HostedControl ?? throw new AssertionException("Initialize left no hosted control.");
}
