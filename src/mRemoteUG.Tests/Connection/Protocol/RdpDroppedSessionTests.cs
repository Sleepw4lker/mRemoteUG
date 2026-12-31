using System.Diagnostics.CodeAnalysis;
using System.Timers;

using MSTSCLib;

using mRemoteUG.App;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tools;
using mRemoteUG.UI;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// An RDP Session that ends unexpectedly keeps its Tab and says why in it (#515, ADR-0064).
/// </summary>
/// <remarks>
/// The RDP control is real, set up by <c>Initialize</c>; what only a live session answers is stood
/// in for by <see cref="RdpSessionStandIn"/>. Which reasons a real server gives is for the lab.
/// </remarks>
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class RdpDroppedSessionTests
{
    private const int LocalNotError = 1;
    private const int RemoteByServer = 3;
    private const int NetworkLost = 2308;
    private const int NormalDisconnect = 0xB08;

    private ConnectionWindow _window = null!;
    private ConnectionTabPage _tab = null!;
    private RdpSessionStandIn _session = null!;
    private QueuedUiThreadInvoker _uiThread = null!;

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
        ProtocolBase.ResetIdleQueueForTests();
        _window = new ConnectionWindow();
        _window.Show();
        _window.ClientSize = new Size(900, 650);
        var info = new ConnectionInfo { Name = "server515", Hostname = "127.0.0.51" };
        _tab = _window.AddConnectionTab(info)
            ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        _session = new RdpSessionStandIn();
        _session.InterfaceControl = new InterfaceControl(_tab, _session, info);
        _uiThread = new QueuedUiThreadInvoker();
        _session.UiThreadInvoker = _uiThread;
        // As ConnectionInitiator wires them.
        _session.Closed += _window.OnProtocolClosed;
        _session.Disconnected += ConnectionInitiator.Prot_Event_Disconnected;
        _session.ErrorOccured += ConnectionInitiator.Prot_Event_ErrorOccured;
        Assert.That(_session.Initialize(), Is.True,
                    "RdpProtocol.Initialize() failed - no RDP ActiveX control could be created.");
        MessagePump.UntilIdle();
        _session.LogOn();
    }

    [TearDown]
    public void TearDown()
    {
        ApplicationLifecycle.IsShuttingDown = false;
        ConnectionWindowSessions.CloseAll(_window);
        // Nothing may outlive the fixture: a live RDP control still alive at process exit
        // crashes the process.
        DeferredControlDisposal.ResetForTests();
        _window.Dispose();
        ProtocolBase.ResetIdleQueueForTests();
    }

    [Test]
    public void ADroppedSessionKeepsItsTabAndShowsTheReason()
    {
        _session.ErrorDescription = "The network connection was lost.\r\n";

        Drop(NetworkLost);

        ReconnectGroup group = Group();
        Assert.Multiple(() =>
        {
            Assert.That(_window.Pages.Tabs, Does.Contain(_tab), "The Tab of the dropped Session closed.");
            Assert.That(_session.Closing, Is.False);
            Assert.That(group.Reason, Is.EqualTo("The network connection was lost."));
            Assert.That(group.OffersReconnect, Is.True);
            Assert.That(group.ReconnectWhenReady, Is.False, "Reconnecting by itself is for the user to tick.");
            Assert.That(_session.TmrReconnect.Enabled, Is.True, "Nothing checks whether the server answers.");
        });
    }

    [TestCase(ExtendedDisconnectReasonCode.exDiscReasonReboot, RemoteByServer, "restarting")]
    [TestCase(ExtendedDisconnectReasonCode.exDiscReasonShutdown, RemoteByServer, "shutting down")]
    [TestCase(ExtendedDisconnectReasonCode.exDiscReasonReboot, NormalDisconnect, "restarting")]
    [TestCase(ExtendedDisconnectReasonCode.exDiscReasonShutdown, LocalNotError, "shutting down")]
    public void AServerGoingDownIsNamedWhateverTheDisconnectCode(
        ExtendedDisconnectReasonCode extendedReason, int discReason, string words)
    {
        _session.ExtendedReason = extendedReason;

        Drop(discReason);

        Assert.That(Group().Reason, Does.Contain(words));
    }

    [TestCase(null, false)]
    [TestCase("  ", false)]
    [TestCase(null, true)]
    public void ADisconnectTheControlHasNoWordsForStillShowsAReason(string? description, bool throws)
    {
        _session.ErrorDescription = description;
        _session.ErrorDescriptionThrows = throws;

        Drop(NetworkLost);

        Assert.That(Group().Reason, Does.Contain("2308"));
    }

    [TestCase(NormalDisconnect)]
    [TestCase(LocalNotError)]
    public void ANormalDisconnectStillClosesTheTab(int discReason)
    {
        Drop(discReason);

        AssertTabClosed();
    }

    /// <summary>
    /// Which reason the control gives for a Disconnect from the tree is not measured, so the Tab
    /// must close whatever it is.
    /// </summary>
    [Test]
    public void ADisconnectAskedForHereClosesTheTabWhateverReasonFollows()
    {
        _session.ConnectedState = 1;
        _session.Disconnect();
        Assert.That(_session.InlineDisconnectCalls, Is.EqualTo(1));

        Drop(NetworkLost);

        AssertTabClosed();
    }

    [Test]
    public void DisconnectOnASessionThatHasDroppedClosesItsTab()
    {
        Drop(NetworkLost);

        _session.Disconnect();

        AssertTabClosed();
    }

    [Test]
    public void AFatalErrorKeepsTheTabWithItsReasonAndDoesNotOfferTheSameControl()
    {
        _session.Raise("RDPEvent_OnFatalError", 3);

        ReconnectGroup group = Group();
        Assert.Multiple(() =>
        {
            Assert.That(_session.Closing, Is.False);
            Assert.That(group.Reason, Does.Contain(Language.strRdpErrorWindowCreation).And.Contain("3"));
            Assert.That(group.OffersReconnect, Is.False);
            Assert.That(_session.TmrReconnect.Enabled, Is.False);
        });
    }

    [TestCase(NetworkLost)]
    [TestCase(NormalDisconnect)]
    public void TheDisconnectAfterAFatalErrorLeavesItsReasonUp(int discReason)
    {
        _session.Raise("RDPEvent_OnFatalError", 3);
        ReconnectGroup group = Group();

        Drop(discReason);

        Assert.Multiple(() =>
        {
            Assert.That(_session.ReconnectGroupUp, Is.SameAs(group));
            Assert.That(group.IsDisposed, Is.False);
            Assert.That(_session.Closing, Is.False);
            Assert.That(_session.TmrReconnect.Enabled, Is.False);
        });
    }

    /// <summary>A check under way when the control fails must not open the Session on it again.</summary>
    [Test]
    public void ACheckUnderWayDuringAFatalErrorDoesNotConnect()
    {
        Drop(NetworkLost);
        Group().ReconnectWhenReady = true;
        _session.ServerReachable = true;
        _session.TmrReconnectElapsed(_session.TmrReconnect, new ElapsedEventArgs(DateTime.Now));

        _session.Raise("RDPEvent_OnFatalError", 1);
        Group().ReconnectWhenReady = true;
        _uiThread.RunPosted();

        Assert.That(_session.SessionReconnects, Is.Zero);
    }

    [Test]
    public void AFailedReconnectShowsWhyItFailed()
    {
        Drop(NetworkLost);
        Group().ReconnectWhenReady = true;
        _session.ServerReachable = true;
        _session.ReconnectThrows = true;

        using var recorder = new MessageRecorder();

        _session.TmrReconnectElapsed(_session.TmrReconnect, new ElapsedEventArgs(DateTime.Now));
        _uiThread.RunPosted();

        Assert.That(Group().Reason, Does.Contain("127.0.0.51"));
        Assert.That(recorder.Matching(MessageClass.WarningMsg, "127.0.0.51").Single().BoxKind,
                    Is.EqualTo(MessageBoxKind.None),
                    "The Tab says why the reconnect failed, so the warning is for the log.");
    }

    /// <summary>
    /// The drop, and the reconnect after it, of a Session in an inactive Tab leave the selected Tab
    /// and the keyboard alone.
    /// </summary>
    [Test]
    public void ADropInAnInactiveTabTakesNeitherTheSelectionNorTheKeyboard()
    {
        ConnectionTabPage other = _window.AddConnectionTab(new ConnectionInfo { Name = "other" })
            ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        var typing = new TextBox();
        other.Controls.Add(typing);
        _window.Pages.SelectedTab = other;
        _window.Activate();
        typing.Focus();
        MessagePump.UntilIdle();
        Assume.That(typing.Focused, Is.True, "The test window could not be given the keyboard.");

        Drop(NetworkLost);
        MessagePump.UntilIdle();
        AssertStillTyping("the drop");

        Group().ReconnectWhenReady = true;
        _session.ServerReachable = true;
        _session.TmrReconnectElapsed(_session.TmrReconnect, new ElapsedEventArgs(DateTime.Now));
        _uiThread.RunPosted();
        MessagePump.UntilIdle();
        Assert.That(_session.SessionReconnects, Is.EqualTo(1));
        AssertStillTyping("the reconnect");

        _session.Raise("RDPEvent_OnFatalError", 1);
        MessagePump.UntilIdle();
        AssertStillTyping("the fatal error");

        void AssertStillTyping(string after) => Assert.Multiple(() =>
        {
            Assert.That(_window.Pages.SelectedTab, Is.SameAs(other), $"Another Tab came forward on {after}.");
            Assert.That(typing.Focused, Is.True, $"The keyboard went elsewhere on {after}.");
        });
    }

    /// <summary>
    /// A drop in the selected Tab, while the user types elsewhere in the window - the connection
    /// tree's search box, say - leaves the keyboard there.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void ADropInTheSelectedTabLeavesTheKeyboardWhereItIs(bool fatalError)
    {
        var typing = new TextBox { Dock = DockStyle.Bottom };
        _window.Controls.Add(typing);
        _window.Activate();
        typing.Focus();
        MessagePump.UntilIdle();
        Assume.That(typing.Focused, Is.True, "The test window could not be given the keyboard.");

        if (fatalError)
        {
            _session.Raise("RDPEvent_OnFatalError", 1);
        }
        else
        {
            Drop(NetworkLost);
        }

        MessagePump.UntilIdle();
        Assert.Multiple(() =>
        {
            Assert.That(Group().Visible, Is.True);
            Assert.That(typing.Focused, Is.True, "The group took the keyboard.");
        });
    }

    /// <summary>The group is in front of the control, not in it, and follows the size of the Tab.</summary>
    [Test]
    public void TheGroupStaysInTheMiddleOfTheTab()
    {
        Drop(NetworkLost);
        ReconnectGroup group = Group();
        Control panel = group.Parent ?? throw new AssertionException("The group is not on the Tab.");
        AssertCentred("the drop");

        _window.ClientSize = new Size(1100, 420);
        MessagePump.UntilIdle();
        AssertCentred("a resize");

        void AssertCentred(string after) => Assert.Multiple(() =>
        {
            Assert.That(panel, Is.SameAs(_session.InterfaceControl));
            Assert.That(panel.Controls.GetChildIndex(group), Is.Zero, "The RDP control covers the group.");
            Assert.That(group.Left, Is.EqualTo((panel.ClientSize.Width - group.Width) / 2).Within(1), after);
            Assert.That(group.Top, Is.EqualTo((panel.ClientSize.Height - group.Height) / 2).Within(1), after);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CloseOnTheGroupReleasesTheControlAndTakesTheTab(bool afterAFatalError)
    {
        if (afterAFatalError)
        {
            _session.Raise("RDPEvent_OnFatalError", 3);
        }
        else
        {
            Drop(NetworkLost);
        }

        ReconnectGroup group = Group();
        Control control = _session.HostedControl ?? throw new AssertionException("No hosted control.");

        group.btnClose.PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(control.IsDisposed, Is.True, "The control of a Session that is down was not disposed.");
            Assert.That(group.IsDisposed, Is.True);
        });
        AssertTabClosed();
    }

    /// <summary>A fatal error may leave the session up. Its close goes through the wait of ADR-0005.</summary>
    [Test]
    public void ClosingAfterAFatalErrorOnAConnectedSessionDisconnectsItFirst()
    {
        _session.ConnectedState = 1;
        _session.Raise("RDPEvent_OnFatalError", 3);

        Group().btnClose.PerformClick();

        Assert.That(_session.DisconnectCalls, Is.EqualTo(1), "The control was released with its session still up.");
        AssertTabClosed();
    }

    /// <summary>
    /// Leaving the application with the group up: nothing is disposed inline, the control is parked
    /// for the end of the run as any other, and the group's timer stops at once (ADR-0005).
    /// </summary>
    [Test]
    public void LeavingTheApplicationWhileTheGroupIsUpParksTheControl()
    {
        Drop(NetworkLost);
        ReconnectGroup group = Group();
        Control control = _session.HostedControl ?? throw new AssertionException("No hosted control.");

        ApplicationLifecycle.IsShuttingDown = true;
        _window.Close();

        Assert.Multiple(() =>
        {
            Assert.That(_session.Closing, Is.True);
            Assert.That(group.IsDisposed, Is.True);
            Assert.That(control.IsDisposed, Is.False, "The control was disposed inline on the way out.");
            Assert.That(DeferredControlDisposal.Count, Is.EqualTo(1));
        });

        DeferredControlDisposal.DisposeEverythingNow();
        Assert.That(control.IsDisposed, Is.True);
    }

    /// <summary>The Tab says it, so nothing else has to: the warnings are for the log.</summary>
    [Test]
    public void TheWarningsGoToTheLogOnly()
    {
        using var recorder = new MessageRecorder();

        Drop(NetworkLost);
        _session.Raise("RDPEvent_OnFatalError", 3);

        IMessage disconnected = recorder.Matching(MessageClass.WarningMsg, Language.strRdpDisconnected).Single();
        IMessage fatal = recorder.Matching(MessageClass.WarningMsg, Language.strRdpErrorWindowCreation).Single();
        Assert.Multiple(() =>
        {
            Assert.That(disconnected.BoxKind, Is.EqualTo(MessageBoxKind.None));
            Assert.That(disconnected.Text, Does.Contain(_session.ErrorDescription));
            Assert.That(fatal.BoxKind, Is.EqualTo(MessageBoxKind.None));
        });
    }

    private void Drop(int discReason)
    {
        _session.ConnectedState = 0;
        _session.Raise("RDPEvent_OnDisconnected", discReason);
        _uiThread.RunPosted();
        ProtocolBase.DrainQueuedTeardownsNow();
    }

    private ReconnectGroup Group() =>
        _session.ReconnectGroupUp ?? throw new AssertionException("The Tab shows no reconnect group.");

    private void AssertTabClosed() => Assert.Multiple(() =>
    {
        Assert.That(_session.Closing, Is.True, "The Session was not closed.");
        Assert.That(_session.ReconnectGroupUp, Is.Null);
        Assert.That(_window.Pages.Tabs, Does.Not.Contain(_tab), "The Tab stayed open.");
    });
}
