using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// A size the display-control channel cannot express is skipped, not answered with a reconnect (#243).
/// </summary>
/// <remarks>
/// The channel takes 200 to 8192 pixels a side. A minimised window measures 0x0 here, and a Tab
/// squeezed by the window or a splitter goes below 200. Each used to fall through to
/// <c>Reconnect</c> at that size: a dropped session, or a warning, for a passing layout state.
/// The sizes are the ones the test window really gives the hosted control, through both ways a
/// size reaches the session: the hosted control's own resize, posted, and the panel's
/// <c>Resize</c>.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class RdpResizeOutOfRangeTests
{
    private static readonly Size s_windowSize = new(900, 650);
    private static readonly Size s_smallerWindowSize = new(700, 500);

    private ConnectionWindow _window = null!;
    private RdpSessionStandIn _session = null!;

    /// <remarks>
    /// An exception that reaches the UI thread's handler during teardown fails the test through
    /// <see cref="FailTheTestOnAUiThreadExceptionAttribute"/>.
    /// </remarks>
    [TearDown]
    public void TearDown()
    {
        // The session is closed first, as the window's FormClosing does in the application,
        // which takes it off the window's Resize. A window disposed with its session still on
        // it raises Resize after the RDP control is gone, into a released COM object.
        _session?.Close();
        MessagePump.UntilIdle();
        _window?.Dispose();
        MessagePump.UntilIdle();
    }

    [Test]
    public void AZeroHeightIsNeitherSentNorReconnected()
    {
        OpenASession();

        ResizeTheWindow(new Size(0, 0));

        Assume.That(TabSize().Height, Is.Zero, $"The test window gave the session a {TabSize()} Tab.");
        AssertNothingWasAskedOfTheSession();
    }

    [Test]
    public void AWidthUnder200IsNeitherSentNorReconnected()
    {
        OpenASession();

        ResizeTheWindow(new Size(150, s_windowSize.Height));

        Assume.That(TabSize().Width, Is.LessThan(RdpDisplayScale.MinSessionDimension),
                    $"The test window gave the session a {TabSize()} Tab.");
        AssertNothingWasAskedOfTheSession();
    }

    [Test]
    public void AnOutOfRangeSizeIsLoggedOncePerSize()
    {
        OpenASession();
        using var recorder = new MessageRecorder();

        ResizeTheWindow(new Size(150, s_windowSize.Height));
        _session.Resize();
        _session.Resize();

        string size = $"{TabSize().Width}x{TabSize().Height}";
        int logged = recorder.Messages
            .Count(m => m.Text?.Contains($"{size} is outside", StringComparison.Ordinal) == true);
        Assert.That(logged, Is.EqualTo(1), $"The skip of {size} was not logged exactly once.");
    }

    [Test]
    public void AMinimisedWindowIsNeitherSentNorReconnected()
    {
        OpenASession();
        using var recorder = new MessageRecorder();

        _window.WindowState = FormWindowState.Minimized;
        MessagePump.UntilIdle();
        _session.Resize(null, EventArgs.Empty);

        AssertNothingWasAskedOfTheSession();
        Assert.That(recorder.Messages
                        .Any(m => m.Text?.Contains(
                             "skipped: the window is minimised", StringComparison.Ordinal) == true),
                    Is.True, "The resize was not skipped for the window being minimised.");
    }

    [Test]
    public void TheSizeAfterAnOutOfRangeOneIsSent()
    {
        OpenASession();
        ResizeTheWindow(new Size(150, s_windowSize.Height));

        ResizeTheWindow(s_smallerWindowSize);

        Assert.Multiple(() =>
        {
            Assert.That(_session.Taken.Select(layout => layout.Size), Is.EqualTo(new[] { AcceptedTabSize() }),
                        "The valid size after an out-of-range one was not sent, once.");
            Assert.That(_session.Reconnects, Is.Zero);
        });
    }

    [Test]
    public void ARestoreAfterAMinimiseNeitherReconnectsNorLosesTheSession()
    {
        OpenASession();
        Size before = TabSize();
        _window.WindowState = FormWindowState.Minimized;
        MessagePump.UntilIdle();

        _window.WindowState = FormWindowState.Normal;
        MessagePump.UntilIdle();
        _session.Resize(null, EventArgs.Empty);

        Assume.That(TabSize(), Is.EqualTo(before), "The restore did not bring back the Tab's size.");
        Assert.Multiple(() =>
        {
            // The session was never told anything else, so it is still at the size it had.
            Assert.That(_session.Attempts, Is.Empty, "The restore asked the session for the size it already has.");
            Assert.That(_session.Reconnects, Is.Zero);
        });

        ResizeTheWindow(s_smallerWindowSize);

        Assert.That(_session.Taken.Select(layout => layout.Size), Is.EqualTo(new[] { AcceptedTabSize() }),
                    "A resize after the restore was not sent.");
    }

    [Test]
    public void AGenuineRefusalOfAValidSizeStillReconnects()
    {
        OpenASession();
        _session.RefuseForGood = true;

        ResizeTheWindow(s_smallerWindowSize);

        Assert.Multiple(() =>
        {
            Assert.That(_session.Attempts, Has.Count.EqualTo(1));
            Assert.That(_session.Reconnects, Is.EqualTo(1),
                        "A server that refused a valid size for good was not resized by reconnecting.");
        });
    }

    [Test]
    public void ASessionThatResizesByReconnectingIsNotReconnectedAtAnOutOfRangeSize()
    {
        OpenASession();
        _session.RefuseForGood = true;
        ResizeTheWindow(s_smallerWindowSize);
        _session.ForgetCalls();

        ResizeTheWindow(new Size(150, s_windowSize.Height));
        _window.WindowState = FormWindowState.Minimized;
        MessagePump.UntilIdle();
        _session.Resize(null, EventArgs.Empty);

        Assert.That(_session.Reconnects, Is.Zero,
                    "A session latched to reconnect-based resizing was reconnected at a size it cannot take.");
    }

    private void AssertNothingWasAskedOfTheSession()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_session.Attempts, Is.Empty, "An out-of-range size was sent to the session.");
            Assert.That(_session.Reconnects, Is.Zero, "An out-of-range size was answered with a reconnect.");
        });
    }

    /// <summary>
    /// Resizes the test window, lets the hosted control's posted follow-up run, then raises the
    /// panel's <c>Resize</c> as well.
    /// </summary>
    private void ResizeTheWindow(Size clientSize)
    {
        _window.ClientSize = clientSize;
        MessagePump.UntilIdle();
        _session.Resize(null, EventArgs.Empty);
    }

    private Size TabSize()
    {
        Control control = _session.HostedControl
                          ?? throw new AssertionException("Initialize left no hosted control.");
        return control.Size;
    }

    /// <summary>The Tab's size as the protocol accepts it: an odd width is rounded down.</summary>
    private Size AcceptedTabSize()
    {
        Size tab = TabSize();
        return new Size(tab.Width - (tab.Width % 2), tab.Height);
    }

    private void OpenASession()
    {
        _window = new ConnectionWindow();
        _window.Show();
        _window.ClientSize = s_windowSize;
        var info = new ConnectionInfo
        {
            Name = "server7",
            Hostname = "127.0.0.8",
            Resolution = RdpProtocol.RDPResolutions.FitToWindow,
            AutomaticResize = true
        };
        ConnectionTabPage tabPage = _window.AddConnectionTab(info)
            ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        _session = new RdpSessionStandIn();
        _session.InterfaceControl = new InterfaceControl(tabPage, _session, info);
        Assert.That(_session.Initialize(), Is.True,
                    "RdpProtocol.Initialize() failed - no RDP ActiveX control could be created.");

        // Whatever the layout posted while the Tab was built runs now, not in the middle of a test.
        MessagePump.UntilIdle();
        _session.LogOn();
        _session.ForgetCalls();

        Size tab = TabSize();
        Assume.That(Math.Min(tab.Width, tab.Height), Is.AtLeast(RdpDisplayScale.MinSessionDimension),
                    $"The test window gave the session a {tab.Width}x{tab.Height} Tab, too small for a layout.");
    }
}
