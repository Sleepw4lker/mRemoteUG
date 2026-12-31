using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// When the session is asked to change its display, and when it is left alone (#227, #243).
/// </summary>
/// <remarks>
/// Three gates, each found by mutation testing to be unchecked: the display-scale pass waits for
/// a connected session; a refusal latches only once the session has a desktop; and the hosted
/// control's own size changes are followed once each, after they settle, and not during a drag.
/// The RDP control is real; what only a live session answers is stood in for by
/// <see cref="RdpSessionStandIn"/>.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class RdpDisplayUpdateGuardTests
{
    private const int DockedDpi = 192;
    private const int UndockedDpi = 144;
    private const string FollowingTheHostedControl = "following the hosted control at";

    private ConnectionWindow _window = null!;
    private RdpSessionStandIn _session = null!;

    [SetUp]
    public void Setup()
    {
        _window = new ConnectionWindow();
        _window.Show();
        _window.ClientSize = new Size(900, 650);
        var info = new ConnectionInfo
        {
            Name = "server11",
            Hostname = "127.0.0.12",
            Resolution = RdpProtocol.RDPResolutions.FitToWindow,
            AutomaticResize = true
        };
        ConnectionTabPage tabPage = _window.AddConnectionTab(info)
            ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        _session = new RdpSessionStandIn { Dpi = DockedDpi };
        _session.InterfaceControl = new InterfaceControl(tabPage, _session, info);
        Assert.That(_session.Initialize(), Is.True,
                    "RdpProtocol.Initialize() failed - no RDP ActiveX control could be created.");

        // Whatever the layout posted while the Tab was built runs now, not in the middle of a test.
        MessagePump.UntilIdle();
        _session.ForgetCalls();
    }

    [TearDown]
    public void TearDown()
    {
        // Closed first, as the window's FormClosing does in the application (#423).
        ConnectionWindowSessions.CloseAll(_window);
        DeferredControlDisposal.ResetForTests();
        _window?.Dispose();
    }

    #region The display-scale pass waits for a connected session

    [Test]
    public void ADpiChangeBeforeTheSessionIsConnectedAsksTheSessionNothing()
    {
        _session.Dpi = UndockedDpi;

        _session.NotifyDpiChanged(UndockedDpi);

        Assert.Multiple(() =>
        {
            Assert.That(_session.Attempts, Is.Empty,
                        "A DPI change sent a layout to a control with no session yet.");
            Assert.That(_session.Reconnects, Is.Zero);
        });
    }

    [Test]
    public void ADpiChangeOnceTheSessionIsConnectedIsSent()
    {
        // The other side of the gate above: it opens on OnConnected, not only at logon.
        _session.Raise("RDPEvent_OnConnected");
        _session.ForgetCalls();

        _session.NotifyDpiChanged(UndockedDpi);

        Assert.That(_session.Taken.Select(layout => layout.DesktopScale),
                    Is.EqualTo(new[] { RdpDisplayScale.DesktopScaleFactor(UndockedDpi) }));
    }

    #endregion

    #region A refusal latches only once the session has a desktop

    [Test]
    public void ARefusalBeforeLogonIsNotHeldAgainstTheSession()
    {
        // The pass at OnConnected runs before the session has a desktop. A server that turns it
        // down then may well take the same layout at logon, so it is not taken as "never".
        _session.RefuseForGood = true;
        _session.Raise("RDPEvent_OnConnected");
        Assume.That(_session.Attempts, Has.Count.EqualTo(1), "The pass at OnConnected sent nothing to refuse.");
        _session.RefuseForGood = false;
        _session.ForgetCalls();

        _session.Raise("RDPEvent_OnLoginComplete");

        Assert.Multiple(() =>
        {
            Assert.That(_session.Taken, Has.Count.EqualTo(1),
                        "The logon sent nothing: the refusal before it was latched.");
            Assert.That(_session.Reconnects, Is.Zero);
        });
    }

    [Test]
    public void ARefusalAtLogonIsHeldAgainstTheSession()
    {
        // At logon the session has a desktop, so a refusal means the server has no display
        // channel, and every resize after it reconnects instead.
        _session.Raise("RDPEvent_OnConnected");
        _session.RefuseForGood = true;
        _session.Raise("RDPEvent_OnLoginComplete");
        _session.RefuseForGood = false;
        _session.ForgetCalls();
        _session.Dpi = UndockedDpi;

        _session.Resize();

        Assert.Multiple(() =>
        {
            Assert.That(_session.Attempts, Is.Empty,
                        "A resize after a latched refusal asked the display channel again.");
            Assert.That(_session.Reconnects, Is.EqualTo(1),
                        "A resize after a latched refusal was not made by reconnecting.");
        });
    }

    #endregion

    #region The hosted control's own size changes

    [Test]
    public void AHostedControlSizeChangeIsFollowedOnceItSettles()
    {
        LogOn();
        _session.Dpi = UndockedDpi;

        RaiseHostedControlSizeChanged();
        Assume.That(_session.Attempts, Is.Empty, "The size change was followed inline, not posted.");
        MessagePump.UntilIdle();

        Assert.That(_session.Taken.Select(layout => layout.DesktopScale),
                    Is.EqualTo(new[] { RdpDisplayScale.DesktopScaleFactor(UndockedDpi) }),
                    "The session did not follow its hosted control.");
    }

    [Test]
    public void SizeChangesInOneTurnAreFollowedOnce()
    {
        // One DPI change passes the control through several sizes inside a single message;
        // only the size it settles at should reach the session.
        LogOn();
        _session.Dpi = UndockedDpi;
        using var recorder = new MessageRecorder();

        RaiseHostedControlSizeChanged();
        RaiseHostedControlSizeChanged();
        RaiseHostedControlSizeChanged();
        MessagePump.UntilIdle();

        Assert.That(recorder.Matching(MessageClass.DebugMsg, FollowingTheHostedControl), Has.Count.EqualTo(1));
    }

    [Test]
    public void ASizeChangeAfterTheLastOneWasFollowedIsFollowedToo()
    {
        LogOn();
        _session.Dpi = UndockedDpi;
        RaiseHostedControlSizeChanged();
        MessagePump.UntilIdle();
        _session.ForgetCalls();
        _session.Dpi = DockedDpi;

        RaiseHostedControlSizeChanged();
        MessagePump.UntilIdle();

        Assert.That(_session.Taken.Select(layout => layout.DesktopScale),
                    Is.EqualTo(new[] { RdpDisplayScale.DesktopScaleFactor(DockedDpi) }),
                    "After the first size change, the session never followed its control again.");
    }

    [Test]
    public void ASizeChangeDuringADragIsLeftForTheEndOfTheDrag()
    {
        LogOn();
        _session.Dpi = UndockedDpi;
        using var recorder = new MessageRecorder();

        _session.ResizeBegin(null, EventArgs.Empty);
        RaiseHostedControlSizeChanged();
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(recorder.Matching(MessageClass.DebugMsg, FollowingTheHostedControl), Is.Empty);
            Assert.That(_session.Attempts, Is.Empty, "The session was resized in the middle of a drag.");
        });
    }

    #endregion

    private void LogOn()
    {
        _session.ConnectedState = 1;
        _session.LogOn();
        MessagePump.UntilIdle();
        _session.ForgetCalls();
    }

    /// <summary>Raises the hosted control's <c>SizeChanged</c>, as a layout pass does.</summary>
    private void RaiseHostedControlSizeChanged()
    {
        Control control = _session.HostedControl
                          ?? throw new AssertionException("Initialize left no hosted control.");
        _session.Raise("HostedControl_SizeChanged", control, EventArgs.Empty);
    }
}
