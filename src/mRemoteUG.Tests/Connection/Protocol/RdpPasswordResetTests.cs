using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;

using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Window;

using MSTSCLib;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// Pins that the RDP control is told to forget its passwords once its session is down, and never
/// while it is up (#342, #344).
/// </summary>
/// <remarks>
/// The control keeps its own copy of the password it is given, for as long as it lives.
/// <c>IMsTscNonScriptable.ResetPassword</c> clears it, and Microsoft documents that it works only
/// while the control is not connected. The call goes in the teardown, once the session is down:
/// on the direct path in stage 2, on the parked path just before the parked control is released
/// (ADR-0005). Not in the disconnect handler, because a disconnect followed by this application's
/// own reconnect connects the same control again and needs the password.
/// <para>
/// The RD Gateway password has no reset of its own, so it is overwritten with an empty string at
/// the same point, under the same guard, in its own try/catch so that one failing does not skip
/// the other.
/// </para>
/// <para>
/// Only the connection state and the two calls themselves are stood in for. Everything that decides
/// whether to call it is the real <see cref="RdpProtocol"/> on a real control.
/// </para>
/// </remarks>
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class RdpPasswordResetTests
{
    /// <summary>A session whose state and logon the test sets, counting each reset.</summary>
    private sealed class SessionUnderTest : RdpProtocol
    {
        public short ConnectedState;
        public bool LoggedIn = true;
        public bool GoesDownWhenAsked = true;
        public int ResetCalls;
        public Exception? ResetThrows;
        public int GatewayClears;
        public Exception? GatewayClearThrows;

        /// <summary>Connected, as the control reported it, at each reset.</summary>
        public List<short> ConnectedAtReset { get; } = [];

        /// <summary>Connected, as the control reported it, at each gateway clear.</summary>
        public List<short> ConnectedAtGatewayClear { get; } = [];

        public Control? HostedControl => Control;

        protected override short QueryConnectedState() => ConnectedState;

        protected override bool LoginHasCompleted => LoggedIn;

        protected override void DisconnectTheSession()
        {
            if (GoesDownWhenAsked)
            {
                ConnectedState = 0;
            }
        }

        protected override void ResetTheControlsPassword(MsRdpClient11NotSafeForScripting client)
        {
            ResetCalls++;
            ConnectedAtReset.Add(ConnectedState);
            if (ResetThrows != null)
            {
                throw ResetThrows;
            }
        }

        protected override void ClearTheGatewayPassword(MsRdpClient11NotSafeForScripting client)
        {
            GatewayClears++;
            ConnectedAtGatewayClear.Add(ConnectedState);
            if (GatewayClearThrows != null)
            {
                throw GatewayClearThrows;
            }
        }
    }

    /// <summary>The real reset, made reachable on a real control that has never connected.</summary>
    private sealed class RealReset : RdpProtocol
    {
        public void ResetOn(MsRdpClient11NotSafeForScripting client) => ResetTheControlsPassword(client);

        public void ClearGatewayOn(MsRdpClient11NotSafeForScripting client) => ClearTheGatewayPassword(client);

        public MsRdpClient11NotSafeForScripting Client =>
            (MsRdpClient11NotSafeForScripting)(((AxHost?)Control)?.GetOcx()
                ?? throw new AssertionException("The protocol hosts no control."));
    }

    /// <summary>The connection's password, which must never reach the log.</summary>
    private const string Secret = "Pa55w0rd-342";

    // Rebuilt by [SetUp] before each test, so null! rather than an initializer here;
    // see ADR-0022 on when that is the right answer.
    private ConnectionWindow _window = null!;
    private TimeSpan _originalTimeout;

    [SetUp]
    public void Setup()
    {
        _originalTimeout = RdpProtocol.SessionDownTimeout;
        RdpProtocol.SessionDownTimeout = TimeSpan.FromMilliseconds(150);
        ProtocolBase.ResetIdleQueueForTests();
        _window = new ConnectionWindow();
        _window.Show();
    }

    [TearDown]
    public void TearDown()
    {
        RdpProtocol.SessionDownTimeout = _originalTimeout;
        ProtocolBase.ResetIdleQueueForTests();
        // Nothing may outlive the fixture: a live RDP control still alive at process exit
        // crashes the process, and would take the whole test run down with it.
        DeferredControlDisposal.ResetForTests();
        _window?.Dispose();
    }

    [Test]
    public void ClosingASessionThatIsDownResetsThePasswordOnce()
    {
        SessionUnderTest protocol = Host(new SessionUnderTest { ConnectedState = 0 });

        string[] logged = Logged(() =>
        {
            protocol.Close();
            Pump();
        });

        Assert.Multiple(() =>
        {
            Assert.That(protocol.ResetCalls, Is.EqualTo(1), "The password was not reset exactly once.");
            Assert.That(protocol.GatewayClears, Is.EqualTo(1),
                        "The RD Gateway password was not cleared exactly once.");
            Assert.That(protocol.HostedControl?.IsDisposed ?? true, Is.True, "The control was not disposed.");
            Assert.That(logged, Has.Some.Contains("password reset"));
            Assert.That(logged, Has.Some.Contains("RD Gateway password cleared"));
        });
    }

    [Test]
    public void ASessionThatIsStillUpIsNeverAskedToResetItsPassword()
    {
        // Its control is parked, and the probe never sees it go down. ResetPassword works only on
        // a control that is not connected, and any call into a live session is one more outgoing
        // COM call on the UI thread (ADR-0005).
        SessionUnderTest protocol = Host(new SessionUnderTest { ConnectedState = 1, GoesDownWhenAsked = false });
        protocol.Close();
        Pump();
        DeferredControlDisposal.RunOneIdleTurnForTests();

        Assert.Multiple(() =>
        {
            Assert.That(protocol.ResetCalls, Is.Zero, "The password was reset while the session was connected.");
            Assert.That(protocol.GatewayClears, Is.Zero,
                        "The RD Gateway password was cleared while the session was connected.");
        });
    }

    [Test]
    public void ASessionStillUpWhenItsParkedControlIsReleasedAnywayIsNotAskedEither()
    {
        // The way out: a parked control that never went down is disposed regardless, through the
        // same pre-dispose hook. The hook must not reset a connected control either.
        SessionUnderTest protocol = Host(new SessionUnderTest { ConnectedState = 1, GoesDownWhenAsked = false });
        protocol.Close();
        Pump();
        Assert.That(DeferredControlDisposal.Count, Is.EqualTo(1), "The control was not parked.");

        DeferredControlDisposal.DisposeEverythingNow();

        Assert.Multiple(() =>
        {
            Assert.That(protocol.HostedControl?.IsDisposed ?? true, Is.True, "The parked control was not disposed.");
            Assert.That(protocol.ResetCalls, Is.Zero, "The password was reset while the session was connected.");
            Assert.That(protocol.GatewayClears, Is.Zero,
                        "The RD Gateway password was cleared while the session was connected.");
        });
    }

    [Test]
    public void AParkedSessionResetsItsPasswordOnceAfterItHasGoneDown()
    {
        // Closed mid-logon: nothing may be asked of it until it settles (ADR-0005). Once it has
        // and the probe has seen it go down, the release resets the password, once.
        SessionUnderTest protocol = Host(new SessionUnderTest { ConnectedState = 1, LoggedIn = false });
        protocol.Close();
        Pump();
        DeferredControlDisposal.RunOneIdleTurnForTests();
        Assert.That(protocol.ResetCalls + protocol.GatewayClears, Is.Zero, "A password was touched mid-logon.");

        protocol.LoggedIn = true;
        DeferredControlDisposal.RunOneIdleTurnForTests();
        DeferredControlDisposal.RunOneIdleTurnForTests();

        Assert.Multiple(() =>
        {
            Assert.That(protocol.HostedControl?.IsDisposed ?? true, Is.True, "The parked control was not disposed.");
            Assert.That(protocol.ResetCalls, Is.EqualTo(1), "The password was not reset exactly once.");
            Assert.That(protocol.ConnectedAtReset, Has.All.EqualTo((short)0),
                        "The password was reset on a control that was still connected.");
            Assert.That(protocol.GatewayClears, Is.EqualTo(1),
                        "The RD Gateway password was not cleared exactly once.");
            Assert.That(protocol.ConnectedAtGatewayClear, Has.All.EqualTo((short)0),
                        "The RD Gateway password was cleared on a control that was still connected.");
        });
    }

    [Test]
    public void TheDisconnectEventItselfResetsNothingAndTheTeardownItQueuesDoes()
    {
        // Inside the control's own event sink nothing is called back into it, and a disconnect
        // that this application then reconnects ("Reconnect when ready") reuses the password.
        SessionUnderTest protocol = Host(new SessionUnderTest { ConnectedState = 0 });
        const int normalDisconnect = 0xB08;

        RaiseDisconnected(protocol, normalDisconnect);
        Assert.That(protocol.ResetCalls + protocol.GatewayClears, Is.Zero,
                    "The disconnect handler touched a password itself.");

        Pump();
        ProtocolBase.DrainQueuedTeardownsNow();

        Assert.Multiple(() =>
        {
            Assert.That(protocol.ResetCalls, Is.EqualTo(1),
                        "The teardown that follows a disconnect did not reset the password exactly once.");
            Assert.That(protocol.GatewayClears, Is.EqualTo(1),
                        "The teardown that follows a disconnect did not clear the RD Gateway password once.");
        });
    }

    [Test]
    public void AResetThatThrowsIsSwallowedAndLoggedAtDebug()
    {
        SessionUnderTest protocol = Host(new SessionUnderTest
        {
            ConnectedState = 0,
            // E_FAIL, as the interop layer turns a failed HRESULT into an exception.
            ResetThrows = Marshal.GetExceptionForHR(unchecked((int)0x80004005))
        });

        string[] logged = [];
        Assert.DoesNotThrow(() => logged = LoggedWithClass(() =>
        {
            protocol.Close();
            Pump();
        }));

        Assert.Multiple(() =>
        {
            Assert.That(protocol.ResetCalls, Is.EqualTo(1));
            Assert.That(protocol.GatewayClears, Is.EqualTo(1), "A failed reset skipped the RD Gateway clear.");
            Assert.That(protocol.HostedControl?.IsDisposed ?? true, Is.True,
                        "A failed reset stopped the control from being released.");
            Assert.That(logged, Has.Some.StartsWith("DebugMsg:").And.Contains("Couldn't reset")
                                         .And.Contains("COMException"));
            Assert.That(logged, Has.None.Contains("Couldn't clean up protocol resources"),
                        "The exception escaped into the teardown's own catch.");
            Assert.That(logged, Has.None.Contains(Secret));
        });
    }

    [Test]
    public void AGatewayClearThatThrowsIsSwallowedAndLoggedAtDebug()
    {
        SessionUnderTest protocol = Host(new SessionUnderTest
        {
            ConnectedState = 0,
            GatewayClearThrows = Marshal.GetExceptionForHR(unchecked((int)0x80004005))
        });

        string[] logged = [];
        Assert.DoesNotThrow(() => logged = LoggedWithClass(() =>
        {
            protocol.Close();
            Pump();
        }));

        Assert.Multiple(() =>
        {
            Assert.That(protocol.GatewayClears, Is.EqualTo(1));
            Assert.That(protocol.ResetCalls, Is.EqualTo(1), "A failed gateway clear skipped the reset.");
            Assert.That(protocol.HostedControl?.IsDisposed ?? true, Is.True,
                        "A failed gateway clear stopped the control from being released.");
            Assert.That(logged, Has.Some.StartsWith("DebugMsg:").And.Contains("Couldn't clear the RD Gateway")
                                         .And.Contains("COMException"));
            Assert.That(logged, Has.None.Contains("Couldn't clean up protocol resources"),
                        "The exception escaped into the teardown's own catch.");
            Assert.That(logged, Has.None.Contains(Secret));
        });
    }

    [Test]
    public void TheRealControlAcceptsTheGatewayClearWhileNotConnected()
    {
        // As below: the real interface and the real write, on a control that has never connected.
        var protocol = new RealReset();
        Host(protocol);

        Assert.DoesNotThrow(() => protocol.ClearGatewayOn(protocol.Client),
                            "mstscax refused an empty GatewayPassword on a control that is not connected.");
    }

    [Test]
    public void TheRealControlAcceptsTheResetWhileNotConnected()
    {
        // The one part that needs no server: the real cast and the real call, on a control that
        // has never connected - the only state Microsoft documents ResetPassword for.
        var protocol = new RealReset();
        Host(protocol);

        Assert.DoesNotThrow(() => protocol.ResetOn(protocol.Client),
                            "mstscax refused ResetPassword on a control that is not connected.");
    }

    private T Host<T>(T protocol) where T : RdpProtocol
    {
        var connectionInfo = new ConnectionInfo
        {
            Name = "server342",
            Hostname = "127.0.0.42",
            Password = Secret,
            RDGatewayPassword = Secret
        };
        ConnectionTabPage tabPage = _window.AddConnectionTab(connectionInfo)
            ?? throw new AssertionException("AddConnectionTab returned no tab page.");

        protocol.InterfaceControl = new InterfaceControl(tabPage, protocol, connectionInfo);
        Assert.That(protocol.Initialize(), Is.True,
                    "RdpProtocol.Initialize() failed - no RDP ActiveX control could be created.");
        Pump();

        Assert.That(protocol.InterfaceControl.Controls.OfType<AxHost>().SingleOrDefault(), Is.Not.Null,
                    "No control was hosted in the InterfaceControl, so this test proves nothing.");
        return protocol;
    }

    private static void RaiseDisconnected(RdpProtocol protocol, int discReason)
    {
        MethodInfo method = typeof(RdpProtocol).GetMethod("RDPEvent_OnDisconnected",
                                                          BindingFlags.Instance | BindingFlags.NonPublic)
                            ?? throw new AssertionException("RdpProtocol has no RDPEvent_OnDisconnected.");
        method.Invoke(protocol, [discReason]);
    }

    private static string[] Logged(Action action)
    {
        using var recorder = new MessageRecorder();
        action();
        return recorder.Messages.Select(m => m.Text).ToArray();
    }

    private static string[] LoggedWithClass(Action action)
    {
        using var recorder = new MessageRecorder();
        action();
        return recorder.Messages.Select(m => $"{m.Class}: {m.Text}").ToArray();
    }

    private static void Pump()
    {
        for (int i = 0; i < 40; i++)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
    }
}
