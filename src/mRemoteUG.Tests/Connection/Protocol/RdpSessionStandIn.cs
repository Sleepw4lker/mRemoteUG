using System.Reflection;
using System.Runtime.InteropServices;

using MSTSCLib;

using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Tools;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// An RDP session as far as the resize path can see one, on a machine with no server.
/// </summary>
/// <remarks>
/// The control set up by <c>Initialize</c> is real. What is stood in for is what only a live
/// session answers: the size the control reports, the window's DPI, and
/// <c>UpdateSessionDisplaySettings</c>, which can be told to refuse with <c>E_UNEXPECTED</c>
/// the way a session measured to do right after a connect or an automatic reconnect. The
/// control's events are raised by calling their handlers, as the control calls them.
/// </remarks>
internal sealed class RdpSessionStandIn : RdpProtocol
{
    private const int EUnexpected = unchecked((int)0x8000FFFF);
    private const int EFail = unchecked((int)0x80004005);

    /// <summary>The DPI of the monitor the window is on.</summary>
    public int Dpi { get; set; } = 192;

    /// <summary>What the control reports as the session's size.</summary>
    public Size Reported { get; set; } = new(3462, 1915);

    /// <summary>Whether the session refuses the next layouts with <c>E_UNEXPECTED</c>.</summary>
    public bool RefuseForNow { get; set; }

    /// <summary>
    /// Whether the session refuses the next layouts with <c>E_FAIL</c>, as a server with no
    /// display-control channel does: the refusal that latches.
    /// </summary>
    public bool RefuseForGood { get; set; }

    /// <summary>
    /// What the control's <c>Connected</c> reads - 0 down, 1 connected, 2 connecting - or null to
    /// ask the real control, which has no session and reads 0.
    /// </summary>
    public short? ConnectedState { get; set; }

    /// <summary>How often the teardown told the session to disconnect.</summary>
    public int DisconnectCalls { get; private set; }

    /// <summary>Every layout the session was sent, refused or not.</summary>
    public List<SessionLayout> Attempts { get; } = [];

    /// <summary>Every layout the session took.</summary>
    public List<SessionLayout> Taken { get; } = [];

    /// <summary>How often the session was resized by reconnecting it.</summary>
    public int Reconnects { get; private set; }

    /// <summary>Whether the server answers on its RDP port, as the reconnect check sees it.</summary>
    public bool ServerReachable { get; set; }

    /// <summary>Whether the next reconnect of the session throws, as a failed <c>Connect()</c> does.</summary>
    public bool ReconnectThrows { get; set; }

    /// <summary>How often the session was opened again by the reconnect, thrown or not.</summary>
    public int SessionReconnects { get; private set; }

    /// <summary>How often <c>Disconnect()</c> disconnected the session inline.</summary>
    public int InlineDisconnectCalls { get; private set; }

    /// <summary>Why the session ended, as the control reports it on a disconnect.</summary>
    public ExtendedDisconnectReasonCode ExtendedReason { get; set; } = ExtendedDisconnectReasonCode.exDiscReasonNoInfo;

    /// <summary>The control's own words for a disconnect.</summary>
    public string? ErrorDescription { get; set; } = "The network connection was lost.";

    /// <summary>Whether asking the control for its words throws, as an unusable control does.</summary>
    public bool ErrorDescriptionThrows { get; set; }

    /// <summary>Whether the session's Tab has started to close.</summary>
    public bool Closing => CloseHasStarted;

    /// <summary>The reconnect group the Tab shows, or null when none is up.</summary>
    public ReconnectGroup? ReconnectGroupUp => ActiveReconnectGroup;

    public Control? HostedControl => Control;

    public bool LoggedOn => LoginHasCompleted;

    protected override int CurrentDpi() => Dpi;

    protected override Size ReportedDesktopSize(MsRdpClient11NotSafeForScripting client) => Reported;

    protected override void SendSessionDisplaySettings(
        MsRdpClient11NotSafeForScripting client, uint width, uint height, uint desktopScale, uint deviceScale)
    {
        var layout = new SessionLayout(new Size((int)width, (int)height), desktopScale, deviceScale);
        Attempts.Add(layout);
        if (RefuseForNow)
        {
            // As the interop layer turns a failed HRESULT into an exception.
            Marshal.ThrowExceptionForHR(EUnexpected);
        }

        if (RefuseForGood)
        {
            Marshal.ThrowExceptionForHR(EFail);
        }

        Taken.Add(layout);
    }

    protected override short QueryConnectedState() => ConnectedState ?? base.QueryConnectedState();

    protected override void DisconnectTheSession()
    {
        DisconnectCalls++;
        ConnectedState = 0;
    }

    protected override void DisconnectTheClient(MsRdpClient11NotSafeForScripting client)
    {
        InlineDisconnectCalls++;
    }

    protected override ExtendedDisconnectReasonCode ReadExtendedDisconnectReason(
        MsRdpClient11NotSafeForScripting client) => ExtendedReason;

    protected override string? ReadErrorDescription(
        MsRdpClient11NotSafeForScripting client, int discReason, ExtendedDisconnectReasonCode extendedReason)
    {
        if (ErrorDescriptionThrows)
        {
            Marshal.ThrowExceptionForHR(EFail);
        }

        return ErrorDescription;
    }

    protected override void ReconnectAtSize(MsRdpClient11NotSafeForScripting client, uint width, uint height)
    {
        Reconnects++;
    }

    /// <summary>The delay of every reconnect check the timer was started for.</summary>
    public List<TimeSpan> CheckDelays { get; } = [];

    /// <summary>How often the server's port was checked.</summary>
    public int PortChecks { get; private set; }

    /// <summary>Runs in the middle of a port check, on the thread that makes it.</summary>
    public Action? DuringThePortCheck { get; set; }

    /// <summary>
    /// Really started, so <c>Enabled</c> is what it is in the application, but never due: the tests
    /// make the ticks.
    /// </summary>
    protected override void StartTheReconnectTimer(TimeSpan delay)
    {
        CheckDelays.Add(delay);
        base.StartTheReconnectTimer(TimeSpan.FromHours(1));
    }

    protected override bool IsServerReachable(string hostname, int port)
    {
        PortChecks++;
        DuringThePortCheck?.Invoke();
        return ServerReachable;
    }

    protected override void ReconnectTheSession(MsRdpClient11NotSafeForScripting client)
    {
        SessionReconnects++;
        if (ReconnectThrows)
        {
            // As the interop layer turns a failed HRESULT into an exception.
            Marshal.ThrowExceptionForHR(EFail);
        }
    }

    /// <summary>
    /// The idle-timeout alerts shown, each with whether this session's Tab had started to close by
    /// then.
    /// </summary>
    public List<(string Message, bool ClosedFirst)> IdleTimeoutAlerts { get; } = [];

    /// <summary>
    /// Runs while the idle-timeout alert is up, in place of the message box's modal loop - which
    /// dispatches whatever was posted to the UI thread meanwhile.
    /// </summary>
    public Action? WhileTheIdleTimeoutAlertIsUp { get; set; }

    protected override void ShowTheIdleTimeoutAlert(string message)
    {
        IdleTimeoutAlerts.Add((message, CloseHasStarted));
        WhileTheIdleTimeoutAlertIsUp?.Invoke();
    }

    /// <summary>Raises one of the control's events, by calling its handler.</summary>
    public void Raise(string handler, params object[] arguments)
    {
        MethodInfo method = typeof(RdpProtocol).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)
                            ?? throw new AssertionException($"RdpProtocol has no {handler}.");
        method.Invoke(this, arguments);
    }

    /// <summary>What a resize of the window, or of the hosted control, asks of the session.</summary>
    public void Resize() => Raise("ReconnectForResize");

    /// <summary>Connects and logs on, the way the control reports a first logon.</summary>
    public void LogOn()
    {
        Raise("RDPEvent_OnConnected");
        Raise("RDPEvent_OnLoginComplete");
    }

    /// <summary>Forgets every call made so far.</summary>
    public void ForgetCalls()
    {
        Attempts.Clear();
        Taken.Clear();
        Reconnects = 0;
    }
}
