using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Controls;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// An RDP session never shows the OCX's own white connecting page.
/// </summary>
/// <remarks>
/// The overlay has to be in place before the OCX is ever painted, which means during
/// <see cref="RdpProtocol.Initialize"/> rather than at <c>Connect()</c>: Initialize pumps
/// messages while it waits for the control's window handle, and the white page is drawn in
/// that window.
/// <para>
/// There is no test here of a real connection attempt. This machine has no route to an RDP
/// server, and a connect that neither succeeds nor fails promptly leaves a control mid-connect
/// - ADR-0005 territory, and driving it from the suite hung the test host rather than proving
/// anything. The one removal path reachable from here is the close.
/// </para>
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class RdpProtocolConnectingOverlayTests
{
    // Rebuilt by [SetUp] before each test, so null! rather than an initializer here;
    // see ADR-0022 on when that is the right answer.
    private ConnectionWindow _window = null!;
    private RdpProtocol? _protocol;

    [SetUp]
    public void Setup()
    {
        _window = new ConnectionWindow();
        _window.Show();
    }

    [TearDown]
    public void TearDown()
    {
        if (_protocol != null)
        {
            try { _protocol.Close(); } catch (Exception) { /* the test may already have closed it */ }
            MessagePump.UntilIdle();
        }
        DeferredControlDisposal.ResetForTests();
        _protocol = null;
        _window?.Dispose();
    }

    [Test]
    public void TheOverlayStandsInFrontOfTheRdpControlFromTheMomentItExists()
    {
        InterfaceControl interfaceControl = HostAnRdpSession("127.0.0.2");

        ConnectingOverlay? overlay = interfaceControl.Controls.OfType<ConnectingOverlay>().SingleOrDefault();
        AxHost? rdpControl = interfaceControl.Controls.OfType<AxHost>().SingleOrDefault();

        Assert.Multiple(() =>
        {
            Assert.That(rdpControl, Is.Not.Null,
                        "No RDP control was hosted, so this test proves nothing.");
            Assert.That(overlay, Is.Not.Null,
                        "Nothing covers the RDP control, so the user sees the OCX's white page.");
            if (overlay != null && rdpControl != null)
            {
                Assert.That(interfaceControl.Controls.GetChildIndex(overlay),
                            Is.LessThan(interfaceControl.Controls.GetChildIndex(rdpControl)),
                            "The overlay is behind the RDP control. A lower index is nearer the front.");
            }
        });
    }

    [Test]
    public void ClosingASessionThatNeverConnectedTakesTheOverlayAway()
    {
        // The removal path this machine can actually drive. Nothing here has a route to an RDP
        // server, so a real connect cannot be tested from here: it neither succeeds nor fails
        // promptly, and closing a control that is still mid-connect is ADR-0005's minefield -
        // driving it from the test suite hung the test host rather than proving anything.
        // What the close path does share with every other way the wait ends is
        // HideTheConnectingOverlay, so that much is pinned here and the rest is logged rather
        // than asserted - see the "Connecting overlay" lines in mRemoteUG.log.
        //
        // Asserted at the Closed event, not after Close() returns. The last stage of the
        // teardown disposes the InterfaceControl, and that dispose takes every child with it,
        // the overlay included, so afterwards the overlay is gone whether
        // HideTheConnectingOverlay ran or not. The Closed event is raised one stage earlier,
        // while the InterfaceControl still stands, so only HideTheConnectingOverlay can have
        // taken the overlay away by then.
        InterfaceControl interfaceControl = HostAnRdpSession("127.0.0.2");
        ConnectingOverlay? overlay = interfaceControl.Controls.OfType<ConnectingOverlay>().SingleOrDefault();
        Assert.That(overlay, Is.Not.Null,
                    "Nothing was covering the session, so this test proves nothing.");

        bool? interfaceControlDisposedAtClosed = null;
        bool? overlayHostedAtClosed = null;
        _protocol.Closed += _ =>
        {
            interfaceControlDisposedAtClosed = interfaceControl.IsDisposed;
            overlayHostedAtClosed = interfaceControl.Controls.Contains(overlay);
        };

        _protocol.Close();
        MessagePump.UntilIdle();

        Assert.That(interfaceControlDisposedAtClosed, Is.False,
                    "The Closed event was not raised, or the InterfaceControl was already "
                    + "disposed by then, so this test proves nothing.");
        Assert.Multiple(() =>
        {
            Assert.That(overlayHostedAtClosed, Is.False,
                        "The overlay was still in front of the session when the rest of the "
                        + "application was told it had closed: nothing but the InterfaceControl's "
                        + "own dispose would have taken it away.");
            Assert.That(overlay!.IsDisposed, Is.True,
                        "The overlay outlived the session it was covering.");
        });
    }

    [MemberNotNull(nameof(_protocol))]
    private InterfaceControl HostAnRdpSession(string hostname)
    {
        var connectionInfo = new ConnectionInfo { Name = "server1", Hostname = hostname };
        ConnectionTabPage tabPage = _window.AddConnectionTab(connectionInfo)
            ?? throw new AssertionException("AddConnectionTab returned no tab page.");

        _protocol = new RdpProtocol();
        var interfaceControl = new InterfaceControl(tabPage, _protocol, connectionInfo);
        _protocol.InterfaceControl = interfaceControl;

        Assert.That(_protocol.Initialize(), Is.True,
                    "RdpProtocol.Initialize() failed - no RDP ActiveX control could be created.");
        MessagePump.UntilIdle();
        return interfaceControl;
    }
}
