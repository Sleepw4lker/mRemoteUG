using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.Config;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.TitleBar;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Window;

/// <summary>
/// With "double-click on a Tab closes it" on, a double-click closes the active Tab's Session;
/// with it off, or for a single click, nothing closes.
/// </summary>
/// <remarks>
/// <para>
/// The strip counts clicks itself, on button-up, against the double-click time and area: a message
/// sent to it is not turned into a double-click by Windows.
/// </para>
/// <para>
/// No window is ever shown.
/// </para>
/// </remarks>
[TestFixture]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ConnectionWindowTabDoubleClickTests
{
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int MK_LBUTTON = 0x0001;

    private sealed class RecordingProtocol : ProtocolBase
    {
        public RecordingProtocol(string name) : base(name)
        {
            Control = new Panel();
        }

        public int CloseCalls { get; private set; }

        public override void Close()
        {
            CloseCalls++;
            base.Close();
        }

        protected override void CleanupProtocolResources()
        {
        }
    }

    private ConnectionWindow _window = null!;
    private Form _stripHost = null!;
    private TitleBarStrip _strip = null!;
    private int _originalConfirmClose;
    private bool _originalDoubleClickCloses;
    private RecordingProtocol _first = null!;
    private RecordingProtocol _second = null!;
    private RecordingProtocol _third = null!;
    private ConnectionTabPage _secondPage = null!;

    [SetUp]
    public void SetUp()
    {
        // The default asks before closing a Tab, which would put a modal dialog in the test.
        _originalConfirmClose = Settings.Default.ConfirmCloseConnection;
        Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseMode.Never;
        _originalDoubleClickCloses = Settings.Default.DoubleClickOnTabClosesIt;

        _window = new ConnectionWindow() { Size = new Size(800, 400) };
        _strip = new TitleBarStrip { Dock = DockStyle.Top };
        _stripHost = new Form { Size = new Size(1600, 200) };
        _stripHost.Controls.Add(_strip);
        _ = _stripHost.Handle;
        _strip.ShowTabsOf(_window);

        _first = Host("first");
        _second = Host("second");
        _third = Host("third");
        _secondPage = _window.Pages.Tabs[1];
        _window.Pages.SelectedTab = _secondPage;
    }

    [TearDown]
    public void TearDown()
    {
        ConnectionWindowSessions.CloseAll(_window);
        _stripHost?.Dispose();
        _window?.Dispose();
        Settings.Default.ConfirmCloseConnection = _originalConfirmClose;
        Settings.Default.DoubleClickOnTabClosesIt = _originalDoubleClickCloses;
    }

    [Test]
    public void ADoubleClickClosesTheTabWhenTheSettingIsOn()
    {
        Settings.Default.DoubleClickOnTabClosesIt = true;
        Point onTheTab = CentreOf(_secondPage);

        Click(onTheTab);
        Click(onTheTab);
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(_second.CloseCalls, Is.EqualTo(1), "The double-clicked Tab's Session was not closed.");
            Assert.That(_first.CloseCalls + _third.CloseCalls, Is.Zero, "Another Tab's Session was closed.");
            Assert.That(_window.Pages.Tabs, Does.Not.Contain(_secondPage));
        });
    }

    [Test]
    public void ADoubleClickClosesNothingWhenTheSettingIsOff()
    {
        Settings.Default.DoubleClickOnTabClosesIt = false;
        Point onTheTab = CentreOf(_secondPage);

        Click(onTheTab);
        Click(onTheTab);
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(_first.CloseCalls + _second.CloseCalls + _third.CloseCalls, Is.Zero);
            Assert.That(_window.Pages.Tabs.Count, Is.EqualTo(3));
        });
    }

    [Test]
    public void ASingleClickClosesNothing()
    {
        Settings.Default.DoubleClickOnTabClosesIt = true;

        Click(CentreOf(_secondPage));
        MessagePump.UntilIdle();

        Assert.That(_first.CloseCalls + _second.CloseCalls + _third.CloseCalls, Is.Zero);
    }

    /// <summary>
    /// Two clicks further apart than the double-click time are two single clicks.
    /// </summary>
    [Test]
    public void TwoClicksFurtherApartThanTheDoubleClickTimeCloseNothing()
    {
        Settings.Default.DoubleClickOnTabClosesIt = true;
        Point onTheTab = CentreOf(_secondPage);

        Click(onTheTab);
        Thread.Sleep(SystemInformation.DoubleClickTime + 100);
        Click(onTheTab);
        MessagePump.UntilIdle();

        Assert.That(_first.CloseCalls + _second.CloseCalls + _third.CloseCalls, Is.Zero);
    }

    /// <summary>
    /// A double-click is used up by the close: a third click straight after it starts a new
    /// count, rather than closing the Tab that became active.
    /// </summary>
    [Test]
    public void AThirdClickAfterADoubleClickClosesNothingMore()
    {
        Settings.Default.DoubleClickOnTabClosesIt = true;
        Point onTheTab = CentreOf(_secondPage);

        Click(onTheTab);
        Click(onTheTab);
        Click(onTheTab);
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(_second.CloseCalls, Is.EqualTo(1), "The double-click did not close the Tab once.");
            Assert.That(_first.CloseCalls + _third.CloseCalls, Is.Zero, "The third click closed another Tab.");
            Assert.That(_window.Pages.Tabs.Count, Is.EqualTo(2));
        });
    }

    /// <remarks>
    /// The queue is pumped after the clicks, not between them: a pump can take up to its timeout,
    /// longer than the double-click time, when another fixture's timer keeps the queue busy.
    /// </remarks>
    private void Click(Point location)
    {
        nint position = (location.Y << 16) | (location.X & 0xFFFF);
        NativeMethods.SendMessage(_strip.Handle, WM_LBUTTONDOWN, MK_LBUTTON, position);
        NativeMethods.SendMessage(_strip.Handle, WM_LBUTTONUP, IntPtr.Zero, position);
    }

    private RecordingProtocol Host(string name)
    {
        var connectionInfo = new ConnectionInfo { Name = name };
        ConnectionTabPage tabPage = _window.AddConnectionTab(connectionInfo)
                          ?? throw new AssertionException("AddConnectionTab returned no tab page.");

        var protocol = new RecordingProtocol(name);
        protocol.InterfaceControl = new InterfaceControl(tabPage, protocol, connectionInfo);
        Assert.That(protocol.Initialize(), Is.True, "ProtocolBase.Initialize() failed.");

        // As ConnectionInitiator wires it: a closed session takes its Tab with it.
        protocol.Closed += _window.OnProtocolClosed;
        return protocol;
    }

    private Point CentreOf(ConnectionTabPage page)
    {
        Rectangle rect = _strip.TabBounds(page);
        // Left of centre, away from the close button the selected Tab draws at its right edge.
        return new Point(rect.Left + (rect.Width / 4), rect.Top + (rect.Height / 2));
    }
}
