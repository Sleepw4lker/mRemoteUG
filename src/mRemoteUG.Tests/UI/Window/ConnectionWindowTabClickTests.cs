using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using mRemoteUG.App;
using mRemoteUG.Config;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.TitleBar;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Window;

/// <summary>
/// A right-click on a Tab opens the Tab menu for that Tab, and leaves the active Tab active.
/// </summary>
/// <remarks>
/// <para>
/// The menu's item states and its actions refer to the Tab that was right-clicked - the menu's
/// target - and not to <c>Pages.SelectedTab</c>. Only the left button selects a Tab, so an
/// inactive Tab stays inactive while its menu is open and after a background-safe action on it.
/// </para>
/// <para>
/// The clicks are real button messages sent to the strip's window. What they do not model: the
/// cursor (the messages carry their own position, and the cursor stays wherever it is), mouse
/// capture by another window, and which window has the foreground. The menu
/// is cancelled in <c>Opening</c> rather than shown, and its items are clicked with
/// <c>PerformClick</c>.
/// </para>
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ConnectionWindowTabClickTests
{
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_RBUTTONUP = 0x0205;
    private const int MK_RBUTTON = 0x0002;
    private const int WM_MBUTTONDOWN = 0x0207;
    private const int WM_MBUTTONUP = 0x0208;
    private const int MK_MBUTTON = 0x0010;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int MK_LBUTTON = 0x0001;
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int HTCLIENT = 1;
    /// <summary>No WM_MOUSEACTIVATE reaches the main window before the activation.</summary>
    private const int NoMouseActivate = 0;

    private sealed class RecordingProtocol : ProtocolBase
    {
        public RecordingProtocol(string name) : base(name)
        {
            Control = new Panel();
        }

        public int CloseCalls { get; private set; }

        public int FocusCalls { get; private set; }

        public bool FailsToClose { get; init; }

        public override void Focus() => FocusCalls++;

        public override void Close()
        {
            CloseCalls++;
            if (FailsToClose)
            {
                throw new InvalidOperationException("This session does not close.");
            }

            base.Close();
        }

        protected override void CleanupProtocolResources()
        {
        }
    }

    /// <summary>A PuTTY Tab as far as the menu can tell: no process is started.</summary>
    private sealed class IdlePutty : PuttyBase
    {
        public IdlePutty()
        {
            Control = new Panel();
        }
    }

    private ConnectionWindow _window = null!;
    private Form _stripHost = null!;
    private TitleBarStrip _strip = null!;
    private int _originalConfirmClose;
    private int _menuOpenings;
    private ConnectionTabPage? _selectedWhenTheMenuOpened;
    private bool _puttySettingsOfferedWhenTheMenuOpened;
    private const string SeparatorMark = "----";
    /// <summary>
    /// The menu's items, in order, as the user would see them; a separator is <see cref="SeparatorMark"/>.
    /// </summary>
    private string[] _itemsShownWhenTheMenuOpened = [];

    [SetUp]
    public void SetUp()
    {
        // The default asks before closing a Tab, which would put a modal dialog in the test.
        _originalConfirmClose = Settings.Default.ConfirmCloseConnection;
        Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseMode.Never;

        // ActivateMainWindowByClick sends the main window a real WM_MOUSEACTIVATE.
        MainWindowThread.RequireTheCallingThread();

        _window = new ConnectionWindow() { Size = new Size(800, 400) };
        _window.Show();
        _strip = new TitleBarStrip { Dock = DockStyle.Top };
        _stripHost = new Form { Size = new Size(1600, 200) };
        _stripHost.Controls.Add(_strip);
        _stripHost.Show();
        _strip.ShowTabsOf(_window);

        _menuOpenings = 0;
        _selectedWhenTheMenuOpened = null;
        _window.cmenTab.Opening += (sender, e) =>
        {
            _menuOpenings++;
            _selectedWhenTheMenuOpened = _window.Pages.SelectedTab;
            // Available, not Visible: Visible also needs the menu itself on screen.
            _puttySettingsOfferedWhenTheMenuOpened = MenuItem("cmenTabPuttySettings").Available;
            _itemsShownWhenTheMenuOpened = _window.cmenTab.Items.Cast<ToolStripItem>()
                                                  .Where(item => item.Available)
                                                  .Select(item => item is ToolStripSeparator
                                                                      ? SeparatorMark
                                                                      : item.Name ?? "")
                                                  .ToArray();
            e.Cancel = true;
        };
    }

    [TearDown]
    public void TearDown()
    {
        _stripHost?.Dispose();
        _window?.Dispose();
        Settings.Default.ConfirmCloseConnection = _originalConfirmClose;
    }

    [Test]
    public void RightClickingAnInactiveTabOpensItsMenuAndLeavesItInactive()
    {
        ConnectionTabPage activePage = PageOf(HostATab("active"));
        ConnectionTabPage inactivePage = PageOf(HostATab("inactive"));
        SelectByLeftClick(activePage);

        ConnectionTabPage? selectedAfterButtonDown = RightClick(CentreOf(inactivePage));

        Assert.That(selectedAfterButtonDown, Is.SameAs(activePage), "The button going down selected the Tab.");
        Assert.Multiple(() =>
        {
            Assert.That(_menuOpenings, Is.EqualTo(1), "The Tab menu did not open.");
            Assert.That(_window.MenuTargetTab, Is.SameAs(inactivePage),
                        "The menu does not target the Tab that was right-clicked.");
            Assert.That(_selectedWhenTheMenuOpened, Is.SameAs(activePage),
                        "The right-clicked Tab was made active before its menu opened.");
            Assert.That(_window.Pages.SelectedTab, Is.SameAs(activePage),
                        "The right-click changed the active Tab.");
        });
    }

    [Test]
    public void RightClickingTheActiveTabTargetsIt()
    {
        HostATab("other");
        ConnectionTabPage activePage = PageOf(HostATab("active"));
        SelectByLeftClick(activePage);

        RightClick(CentreOf(activePage));

        Assert.Multiple(() =>
        {
            Assert.That(_menuOpenings, Is.EqualTo(1), "The Tab menu did not open.");
            Assert.That(_window.MenuTargetTab, Is.SameAs(activePage));
            Assert.That(_window.Pages.SelectedTab, Is.SameAs(activePage));
        });
    }

    [Test]
    public void DisconnectOnAnInactiveTabsMenuClosesThatTabAndLeavesTheActiveOne()
    {
        RecordingProtocol active = HostATab("active");
        RecordingProtocol inactive = HostATab("inactive");
        ConnectionTabPage activePage = PageOf(active);
        ConnectionTabPage inactivePage = PageOf(inactive);
        SelectByLeftClick(activePage);

        var selectionsSeen = new List<ConnectionTabPage?>();
        _window.Pages.SelectedTabChanged +=
            (sender, e) => selectionsSeen.Add(_window.Pages.SelectedTab);

        RightClick(CentreOf(inactivePage));
        MenuItem("cmenTabDisconnect").PerformClick();
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(inactive.CloseCalls, Is.EqualTo(1), "The right-clicked Tab's session was not closed.");
            Assert.That(_window.Pages.Tabs, Does.Not.Contain(inactivePage),
                        "The right-clicked Tab is still in the strip.");
            Assert.That(active.CloseCalls, Is.Zero, "The active Tab's session was closed instead.");
            Assert.That(_window.Pages.SelectedTab, Is.SameAs(activePage),
                        "The active Tab is no longer the active one.");
            Assert.That(selectionsSeen, Does.Not.Contain(inactivePage),
                        "The right-clicked Tab was made active on the way to closing it.");
            Assert.That(_window.MenuTargetTab, Is.Null,
                        "The menu still holds on to the closed Tab.");
        });
    }

    [TestCase(true, TestName = "Close Other Tabs on the active Tab keeps that one")]
    [TestCase(false, TestName = "Close Other Tabs on an inactive Tab keeps that one")]
    public void CloseOtherTabsKeepsOnlyTheRightClickedTab(bool rightClickedTabIsActive)
    {
        RecordingProtocol first = HostATab("first");
        RecordingProtocol kept = HostATab("kept");
        RecordingProtocol third = HostATab("third");
        RecordingProtocol last = HostATab("last");
        ConnectionTabPage keptPage = PageOf(kept);
        SelectByLeftClick(rightClickedTabIsActive ? keptPage : PageOf(first));
        var selectionsSeen = new List<ConnectionTabPage?>();
        _window.Pages.SelectedTabChanged +=
            (sender, e) => selectionsSeen.Add(_window.Pages.SelectedTab);

        RightClick(CentreOf(keptPage));
        MenuItem("cmenTabCloseOtherTabs").PerformClick();
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(_window.Pages.Tabs, Is.EqualTo(new[] { keptPage }));
            Assert.That(new[] { first.CloseCalls, third.CloseCalls, last.CloseCalls }, Is.All.EqualTo(1));
            Assert.That(kept.CloseCalls, Is.Zero, "The right-clicked Tab's session was closed.");
            Assert.That(_window.Pages.SelectedTab, Is.SameAs(keptPage));
            Assert.That(selectionsSeen, Is.All.SameAs(keptPage),
                        "A Tab was brought to the front on the way to being closed.");
        });
    }

    [Test]
    public void CloseOtherTabsIsGreyedOutOnTheOnlyTab()
    {
        ConnectionTabPage first = PageOf(HostATab("first"));
        RightClick(CentreOf(first));
        Assert.That(MenuItem("cmenTabCloseOtherTabs").Enabled, Is.False, "There is no other Tab to close.");

        HostATab("second");
        RightClick(CentreOf(first));
        Assert.That(MenuItem("cmenTabCloseOtherTabs").Enabled, Is.True, "There is another Tab to close.");
    }

    [TestCase(ConfirmCloseMode.All, 1, true)]
    [TestCase(ConfirmCloseMode.Multiple, 1, false)]
    [TestCase(ConfirmCloseMode.Multiple, 2, true)]
    [TestCase(ConfirmCloseMode.Exit, 2, false)]
    public void CloseOtherTabsAsksOnceAsTheSettingSays(ConfirmCloseMode mode, int others, bool asks)
    {
        Settings.Default.ConfirmCloseConnection = (int)mode;
        ConnectionTabPage kept = PageOf(HostATab("kept"));
        for (int i = 0; i < others; i++)
        {
            HostATab($"other{i}");
        }

        int questions = 0;
        _window.AskToClose = _ =>
        {
            questions++;
            return false;
        };

        RightClick(CentreOf(kept));
        MenuItem("cmenTabCloseOtherTabs").PerformClick();
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(questions, Is.EqualTo(asks ? 1 : 0));
            Assert.That(_window.Pages.Tabs, Has.Count.EqualTo(asks ? others + 1 : 1),
                        "Answering No closed Tabs, or not being asked left some open.");
        });
    }

    /// <summary>A Session can drop, and another open, while the question is on screen.</summary>
    [TestCase(true, TestName = "Close Other Tabs closes nothing if the Tab to keep drops during the question")]
    [TestCase(false, TestName = "Close Other Tabs leaves a Tab alone that opened during the question")]
    public void CloseOtherTabsCopesWithTabsThatChangeDuringTheQuestion(bool keptTabDrops)
    {
        Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseMode.All;
        RecordingProtocol kept = HostATab("kept");
        ConnectionTabPage keptPage = PageOf(kept);
        ConnectionTabPage otherPage = PageOf(HostATab("other"));
        ConnectionTabPage? newPage = null;
        _window.AskToClose = _ =>
        {
            if (keptTabDrops)
            {
                kept.Close();
            }
            else
            {
                newPage = PageOf(HostATab("new"));
            }

            return true;
        };

        RightClick(CentreOf(keptPage));
        MenuItem("cmenTabCloseOtherTabs").PerformClick();
        MessagePump.UntilIdle();

        Assert.That(_window.Pages.Tabs, Is.EquivalentTo(keptTabDrops ? [otherPage] : new[] { keptPage, newPage }));
    }

    [Test]
    public void ASessionThatFailsToCloseDoesNotKeepTheOtherTabsOpen()
    {
        ConnectionTabPage kept = PageOf(HostATab("kept"));
        ConnectionTabPage failing = PageOf(Host(new RecordingProtocol("failing") { FailsToClose = true }, "failing"));
        HostATab("last");

        RightClick(CentreOf(kept));
        MenuItem("cmenTabCloseOtherTabs").PerformClick();
        MessagePump.UntilIdle();

        Assert.That(_window.Pages.Tabs, Is.EqualTo(new[] { kept, failing }));
    }

    [TestCase(true, TestName = "The menu of an inactive PuTTY Tab offers PuTTY settings")]
    [TestCase(false, TestName = "The menu of an inactive non-PuTTY Tab does not offer PuTTY settings")]
    public void TheMenuStatesDescribeTheRightClickedTab(bool rightClickedTabIsPutty)
    {
        ConnectionTabPage activePage = PageOf(rightClickedTabIsPutty ? HostATab("active") : HostAPuttyTab("active"));
        ConnectionTabPage inactivePage =
            PageOf(rightClickedTabIsPutty ? HostAPuttyTab("inactive") : HostATab("inactive"));
        SelectByLeftClick(activePage);

        RightClick(CentreOf(inactivePage));

        Assume.That(_menuOpenings, Is.EqualTo(1), "The Tab menu did not open.");
        Assert.That(_puttySettingsOfferedWhenTheMenuOpened, Is.EqualTo(rightClickedTabIsPutty),
                    "The menu's items describe the active Tab, not the one that was right-clicked.");
    }

    /// <summary>
    /// The Tab menu, as it opens, shows no separator line first, last, or directly after
    /// another: a <c>ToolStrip</c> does not collapse separators around hidden items itself.
    /// </summary>
    /// <remarks>
    /// The PuTTY-then-RDP and RDP-then-PuTTY cases open the menu on one Tab and then the other,
    /// so a separator hidden for the first is shown again for the second where it is due.
    /// </remarks>
    [TestCase("rdp", TestName = "An RDP Tab's menu shows no redundant separator")]
    [TestCase("putty", TestName = "A PuTTY Tab's menu shows no redundant separator")]
    [TestCase("other", TestName = "Another protocol's Tab menu shows no redundant separator")]
    [TestCase("putty", "rdp", TestName = "An RDP Tab's menu after a PuTTY Tab's shows no redundant separator")]
    [TestCase("rdp", "putty", TestName = "A PuTTY Tab's menu after an RDP Tab's shows no redundant separator")]
    public void TheTabMenuShowsNoRedundantSeparator(params string[] protocols)
    {
        var pages = protocols.Select((protocol, i) => PageOf(protocol switch
        {
            "rdp" => HostAnRdpTab($"tab{i}"),
            "putty" => HostAPuttyTab($"tab{i}"),
            _ => HostATab($"tab{i}"),
        })).ToList();
        SelectByLeftClick(pages[0]);

        foreach (ConnectionTabPage page in pages)
        {
            RightClick(CentreOf(page));
        }

        Assume.That(_menuOpenings, Is.EqualTo(pages.Count), "The Tab menu did not open each time.");
        string[] shown = _itemsShownWhenTheMenuOpened;
        string layout = string.Join(", ", shown);
        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.Not.Empty, "The menu shows no items.");
            Assert.That(shown.FirstOrDefault(), Is.Not.EqualTo(SeparatorMark),
                        $"The menu starts with a separator: {layout}");
            Assert.That(shown.LastOrDefault(), Is.Not.EqualTo(SeparatorMark),
                        $"The menu ends with a separator: {layout}");
            Assert.That(shown.Zip(shown.Skip(1)).Any(p => p.First == SeparatorMark && p.Second == SeparatorMark),
                        Is.False, $"The menu shows two separators in a row: {layout}");
            // RDP and PuTTY have protocol items above the Tab items; another protocol has none.
            Assert.That(shown.Count(s => s == SeparatorMark), Is.EqualTo(protocols[^1] == "other" ? 0 : 1),
                        $"The menu does not separate its protocol items from the Tab items by one line: {layout}");
        });
    }

    [Test]
    public void RightClickingEmptyStripSpaceOpensNoMenu()
    {
        HostATab("first");
        ConnectionTabPage secondPage = PageOf(HostATab("second"));
        SelectByLeftClick(secondPage);

        RightClick(BesideTheLastTab());

        Assert.Multiple(() =>
        {
            Assert.That(_menuOpenings, Is.Zero, "A right-click beside the Tabs opened the Tab menu.");
            Assert.That(_window.Pages.SelectedTab, Is.SameAs(secondPage),
                        "A right-click beside the Tabs changed the selection.");
        });
    }

    [Test]
    public void MiddleClickingAnInactiveTabClosesThatTabAndLeavesTheActiveOne()
    {
        RecordingProtocol active = HostATab("active");
        RecordingProtocol inactive = HostATab("inactive");
        ConnectionTabPage activePage = PageOf(active);
        ConnectionTabPage inactivePage = PageOf(inactive);
        SelectByLeftClick(activePage);

        var selectionsSeen = new List<ConnectionTabPage?>();
        _window.Pages.SelectedTabChanged +=
            (sender, e) => selectionsSeen.Add(_window.Pages.SelectedTab);

        ConnectionTabPage? selectedAfterButtonDown = MiddleClick(CentreOf(inactivePage));
        MessagePump.UntilIdle();

        Assert.That(selectedAfterButtonDown, Is.SameAs(activePage), "The button going down selected the Tab.");
        Assert.Multiple(() =>
        {
            Assert.That(inactive.CloseCalls, Is.EqualTo(1), "The middle-clicked Tab's session was not closed.");
            Assert.That(_window.Pages.Tabs, Does.Not.Contain(inactivePage),
                        "The middle-clicked Tab is still in the strip.");
            Assert.That(active.CloseCalls, Is.Zero, "The active Tab's session was closed instead.");
            Assert.That(_window.Pages.SelectedTab, Is.SameAs(activePage),
                        "The active Tab is no longer the active one.");
            Assert.That(selectionsSeen, Does.Not.Contain(inactivePage),
                        "The middle-clicked Tab was switched to before it was closed.");
        });
    }

    [Test]
    public void MiddleClickingEmptyStripSpaceClosesNothing()
    {
        RecordingProtocol first = HostATab("first");
        RecordingProtocol second = HostATab("second");
        ConnectionTabPage secondPage = PageOf(second);
        SelectByLeftClick(secondPage);

        MiddleClick(BesideTheLastTab());
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(first.CloseCalls + second.CloseCalls, Is.Zero, "A middle-click beside the Tabs closed a Tab.");
            Assert.That(_window.Pages.Tabs.Count, Is.EqualTo(2));
            Assert.That(_window.Pages.SelectedTab, Is.SameAs(secondPage));
        });
    }

    /// <summary>
    /// A click on a Tab that activates the main window - because a hosted PuTTY window (a
    /// top-level window of its own, ADR-0023) or another application had the foreground - is left
    /// to the strip, which acts on it once.
    /// </summary>
    /// <remarks>
    /// For other controls <c>FrmMain</c> answers a click activation with a simulated left
    /// button-down. On the strip that would select a Tab for a right-click, and count a left
    /// click twice. The activation is driven by calling its handler with a position, since
    /// <c>WM_ACTIVATE</c> reads the real cursor, which a test cannot move. Whether Windows then
    /// delivers the click itself is for the lab.
    /// </remarks>
    [TestCase(WM_LBUTTONDOWN)]
    [TestCase(NoMouseActivate)]
    [TestCase(WM_RBUTTONDOWN)]
    [TestCase(WM_MBUTTONDOWN)]
    public void AClickThatActivatesTheMainWindowIsLeftToTheStrip(int buttonDown)
    {
        ConnectionTabPage activePage = PageOf(HostATab("active"));
        ConnectionTabPage inactivePage = PageOf(HostATab("inactive"));
        SelectByLeftClick(activePage);
        var buttonsSeen = new List<MouseButtons>();
        _strip.MouseDown += (_, e) => buttonsSeen.Add(e.Button);

        ActivateMainWindowByClick(buttonDown, _strip, _strip.PointToScreen(CentreOf(inactivePage)));

        Assert.That(buttonsSeen, Is.Empty, "The activation simulated a click on the strip.");
        Assert.That(_window.Pages.SelectedTab, Is.SameAs(activePage));

        LeftClick(CentreOf(inactivePage));

        Assert.That(_window.Pages.SelectedTab, Is.SameAs(inactivePage), "The click itself did not select the Tab.");
    }

    /// <summary>
    /// A click on the strip may have taken the foreground from a hosted PuTTY. If it selects no
    /// Tab, it still gives the keyboard back to the selected Session.
    /// </summary>
    [TestCase("close another Tab")]
    [TestCase("slide off the close button")]
    [TestCase("middle-click another Tab")]
    public void AClickThatSelectsNothingGivesTheKeyboardBack(string click)
    {
        RecordingProtocol active = HostATab("active");
        ConnectionTabPage otherPage = PageOf(HostATab("other"));
        SelectByLeftClick(PageOf(active));
        int before = active.FocusCalls;

        Point glyph = CentreOf(_strip.CloseBounds(otherPage));
        switch (click)
        {
            case "close another Tab":
                LeftClick(glyph);
                break;
            case "slide off the close button":
                Send(WM_LBUTTONDOWN, MK_LBUTTON, glyph);
                Send(WM_LBUTTONUP, 0, BesideTheLastTab());
                break;
            default:
                MiddleClick(CentreOf(otherPage));
                break;
        }

        Assert.That(active.FocusCalls, Is.GreaterThan(before));
    }

    /// <summary>
    /// A left click that activates the main window reaches an item on a menu bar or toolbar at once; a right
    /// or middle click gets no simulated left button-down.
    /// </summary>
    [TestCase(typeof(MenuStrip), WM_LBUTTONDOWN, true)]
    [TestCase(typeof(ToolStrip), WM_LBUTTONDOWN, true)]
    [TestCase(typeof(MenuStrip), NoMouseActivate, true)]
    [TestCase(typeof(ToolStrip), NoMouseActivate, true)]
    [TestCase(typeof(MenuStrip), WM_RBUTTONDOWN, false)]
    [TestCase(typeof(ToolStrip), WM_MBUTTONDOWN, false)]
    public void AClickThatActivatesTheMainWindowReachesAStripOnlyAsALeftClick(
        Type stripType, int buttonDown, bool expectLeftButtonDown)
    {
        using var form = new Form();
        var strip = (ToolStrip)Activator.CreateInstance(stripType)!;
        strip.Dock = DockStyle.Top;
        ToolStripItem item = strip.Items.Add("an item");
        form.Controls.Add(strip);
        form.Show();

        // The strip hands a button-down on an item to the item, and does not raise its own event.
        var buttonsSeen = new List<MouseButtons>();
        item.MouseDown += (sender, e) => buttonsSeen.Add(e.Button);

        ActivateMainWindowByClick(buttonDown, strip, strip.PointToScreen(CentreOf(item.Bounds)));

        Assert.That(buttonsSeen, expectLeftButtonDown ? Is.EqualTo(new[] { MouseButtons.Left }) : Is.Empty,
                    expectLeftButtonDown
                        ? "A left click that activated the main window did not reach the strip, "
                          + "so the first click on the menu bar or toolbar is lost."
                        : "A right or middle click that activated the main window reached the strip "
                          + "as a left button-down.");
    }

    /// <summary>
    /// The button for the items that do not fit counts as an item: a click on it is the strip's.
    /// </summary>
    [Test]
    public void AClickThatActivatesTheMainWindowReachesAToolbarsOverflowButton()
    {
        using var form = new Form();
        using var strip = new ToolStrip { Dock = DockStyle.Top };
        for (int i = 0; i < 20; i++)
        {
            strip.Items.Add($"button number {i}");
        }

        form.Controls.Add(strip);
        form.Show();
        Assume.That(strip.OverflowButton.Visible, Is.True, "Everything fits, so there is no overflow button.");
        int buttonsDown = 0;
        strip.OverflowButton.MouseDown += (_, _) => buttonsDown++;
        // Opening its drop-down would show a window that can take the foreground.
        strip.OverflowButton.DropDown.Opening += (_, e) => e.Cancel = true;

        ActivateMainWindowByClick(WM_LBUTTONDOWN, strip, strip.PointToScreen(CentreOf(strip.OverflowButton.Bounds)));

        Assert.That(buttonsDown, Is.EqualTo(1));
    }

    /// <summary>
    /// A click into a session that activates the main window gets the simulated left button-down
    /// it got before #259.
    /// </summary>
    /// <remarks>
    /// <c>ConnectionWindow</c> answers the <c>WM_MOUSEACTIVATE</c> of a click inside a session
    /// itself, so the main window never learns the button; by the time the activation is handled
    /// it may already be released. The hosted control is a selectable stand-in, as the RDP
    /// control's <c>AxHost</c> is.
    /// </remarks>
    [Test]
    public void AClickIntoASessionThatActivatesTheMainWindowStillReachesIt()
    {
        RecordingProtocol session = HostATab("session");
        Control sessionPanel = session.InterfaceControl
                               ?? throw new AssertionException("The protocol has no interface control.");
        var hostedControl = new UserControl { Dock = DockStyle.Fill };
        sessionPanel.Controls.Add(hostedControl);
        Assume.That(hostedControl.CanSelect, Is.True, "The stand-in is not selectable, as the RDP control is.");
        var buttonsSeen = new List<MouseButtons>();
        hostedControl.MouseDown += (sender, e) => buttonsSeen.Add(e.Button);

        ActivateMainWindowByClick(NoMouseActivate, hostedControl, hostedControl.PointToScreen(new Point(10, 10)));

        Assert.That(buttonsSeen, Is.EqualTo(new[] { MouseButtons.Left }),
                    "A click into a session that activated the main window no longer reached it.");
    }

    /// <summary>
    /// A click activation is logged step by step, for the lab cases a test cannot reach: the
    /// WM_MOUSEACTIVATE the main window saw and how it answered, which button the activation
    /// decided on and from what, and whether a click was simulated.
    /// </summary>
    [TestCase(WM_LBUTTONDOWN, "WM_LBUTTONDOWN", "simulated a left button-down")]
    [TestCase(WM_RBUTTONDOWN, "WM_RBUTTONDOWN", "no click simulated")]
    public void AClickActivationIsLogged(int buttonDown, string buttonName, string outcome)
    {
        using var form = new Form();
        var button = new Button();
        form.Controls.Add(button);
        form.Show();
        // A recorder, not a count of the collector's messages: the collector keeps the last 5000,
        // and once earlier tests have filled it, its count no longer grows.
        using var recorder = new MessageRecorder();

        ActivateMainWindowByClick(buttonDown, button, button.PointToScreen(new Point(2, 2)));

        string[] logged = recorder.Messages
                                 .Select(m => m.Text ?? "")
                                 .Where(t => t.StartsWith("Activation:", StringComparison.Ordinal))
                                 .ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(logged, Has.Some.Contains("WM_MOUSEACTIVATE").And.Contains(buttonName).And.Contains("answered"),
                        "The WM_MOUSEACTIVATE the main window saw was not logged with its button and answer.");
            Assert.That(logged, Has.Some.Contains("from WM_MOUSEACTIVATE").And.Contains(outcome),
                        "The activation's button decision and its outcome were not logged.");
        });
    }

    /// <summary>
    /// The active Tab's connection is the main window's selected connection, which its title shows.
    /// </summary>
    [Test]
    public void SelectingATabMakesItsConnectionTheSelectedOne()
    {
        RecordingProtocol first = HostATab("first");
        RecordingProtocol second = HostATab("second");
        ConnectionInfo? before = FrmMain.Default.SelectedConnection;
        try
        {
            _window.Pages.SelectedTab = PageOf(first);
            ConnectionInfo? afterFirst = FrmMain.Default.SelectedConnection;
            _window.Pages.SelectedTab = PageOf(second);
            ConnectionInfo? afterSecond = FrmMain.Default.SelectedConnection;

            Assert.Multiple(() =>
            {
                Assert.That(afterFirst, Is.SameAs(first.InterfaceControl!.Info));
                Assert.That(afterSecond, Is.SameAs(second.InterfaceControl!.Info));
            });
        }
        finally
        {
            FrmMain.Default.SelectedConnection = before;
        }
    }

    [Test]
    public void DisconnectingTheLastTabLeavesTheSessionWindowOpen()
    {
        RecordingProtocol only = HostATab("only");
        bool closed = false;
        _window.FormClosed += (sender, e) => closed = true;

        RightClick(CentreOf(PageOf(only)));
        MenuItem("cmenTabDisconnect").PerformClick();
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(closed, Is.False, "The session window closed with its last Tab.");
            Assert.That(_window.Pages.Tabs.Count, Is.Zero);
        });
    }

    /// <summary>
    /// Leaving ends the Sessions but not their window: a Windows shutdown that another program
    /// cancels leaves the main window open, and the next Session needs somewhere to go.
    /// </summary>
    [Test]
    public void ClosingAllSessionsLeavesTheWindowReadyForTheNextOne()
    {
        RecordingProtocol first = HostATab("first");
        RecordingProtocol second = HostATab("second");

        _window.CloseSessions();
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(first.CloseCalls, Is.EqualTo(1));
            Assert.That(second.CloseCalls, Is.EqualTo(1));
            Assert.That(_window.Pages.Tabs.Count, Is.Zero);
            Assert.That(_window.IsDisposed, Is.False, "There is no window left for the next Session.");
        });
        ConnectionTabPage next = PageOf(HostATab("next"));
        Assert.That(next.IsHandleCreated, Is.True, "The next Session's Tab is not on screen.");
    }

    /// <summary>
    /// With OpenTabsRightOfSelected on, a new Session's Tab goes right of the active Tab; off, it
    /// goes last.
    /// </summary>
    [TestCase(true, 1, TestName = "With OpenTabsRightOfSelected on, a new Tab goes right of the active one")]
    [TestCase(false, 3, TestName = "With OpenTabsRightOfSelected off, a new Tab goes last")]
    public void WhereANewTabGoes(bool openTabsRightOfSelected, int expectedIndex)
    {
        bool original = Settings.Default.OpenTabsRightOfSelected;
        try
        {
            Settings.Default.OpenTabsRightOfSelected = openTabsRightOfSelected;
            ConnectionTabPage firstPage = PageOf(HostATab("first"));
            HostATab("second");
            HostATab("third");
            _window.Pages.SelectedTab = firstPage;

            ConnectionTabPage added = PageOf(HostATab("new"));

            Assert.Multiple(() =>
            {
                Assert.That(_window.Pages.IndexOf(added), Is.EqualTo(expectedIndex));
                Assert.That(_window.Pages.SelectedTab, Is.SameAs(added), "The new Tab is not the active one.");
            });
        }
        finally
        {
            Settings.Default.OpenTabsRightOfSelected = original;
        }
    }

    /// <summary>
    /// A left click on the active Tab's close glyph closes it; a right click there opens the Tab
    /// menu as anywhere else on the Tab, and closes nothing.
    /// </summary>
    [TestCase(MouseButtons.Left, TestName = "Left-clicking the close glyph closes the Tab")]
    [TestCase(MouseButtons.Right, TestName = "Right-clicking the close glyph opens the Tab menu and closes nothing")]
    public void ClickingTheCloseGlyph(MouseButtons button)
    {
        RecordingProtocol other = HostATab("other");
        RecordingProtocol active = HostATab("active");
        ConnectionTabPage activePage = PageOf(active);
        SelectByLeftClick(activePage);

        Point glyph = CloseGlyphOf(activePage);
        if (button == MouseButtons.Left)
        {
            LeftClick(glyph);
        }
        else
        {
            RightClick(glyph);
        }

        MessagePump.UntilIdle();

        bool left = button == MouseButtons.Left;
        Assert.Multiple(() =>
        {
            Assert.That(active.CloseCalls, Is.EqualTo(left ? 1 : 0), "Whether the active Tab's session was closed.");
            Assert.That(_window.Pages.Tabs.Contains(activePage), Is.EqualTo(!left),
                        "Whether the active Tab is still in the strip.");
            Assert.That(_menuOpenings, Is.EqualTo(left ? 0 : 1), "Whether the Tab menu opened.");
            Assert.That(other.CloseCalls, Is.Zero, "The other Tab's session was closed.");
        });
    }

    /// <summary>
    /// Reconnect on a Tab's menu closes that Tab's Session and opens its Connection again.
    /// </summary>
    /// <remarks>
    /// The Connections carry a protocol this build does not support, so the new open ends at
    /// <c>ProtocolFactory</c> with an error naming the protocol, and no session is started. The
    /// two Tabs carry different protocol numbers, which tells whose Connection was opened.
    /// </remarks>
    [Test]
    public void ReconnectClosesTheTargetsSessionAndOpensItsConnectionAgain()
    {
        RecordingProtocol active = HostAnUnopenableTab("active", ActiveProtocol);
        RecordingProtocol target = HostAnUnopenableTab("target", TargetProtocol);
        ConnectionTabPage targetPage = PageOf(target);
        SelectByLeftClick(PageOf(active));
        using var recorder = new MessageRecorder();

        RightClick(CentreOf(targetPage));
        MenuItem("cmenTabReconnect").PerformClick();
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(target.CloseCalls, Is.EqualTo(1), "The target's session was not closed.");
            Assert.That(_window.Pages.Tabs, Does.Not.Contain(targetPage));
            Assert.That(OpensOf(recorder, TargetProtocol), Is.EqualTo(1),
                        "The target's Connection was not opened again.");
            Assert.That(active.CloseCalls, Is.Zero, "The active Tab's session was closed.");
            Assert.That(OpensOf(recorder, ActiveProtocol), Is.Zero, "The active Tab's Connection was opened.");
        });
    }

    /// <summary>
    /// Duplicate on a Tab's menu opens its Connection once more, and leaves its Session open.
    /// </summary>
    /// <remarks>As for Reconnect: the protocol numbers tell whose Connection was opened.</remarks>
    [Test]
    public void DuplicateOpensTheTargetsConnectionAndKeepsItsSession()
    {
        RecordingProtocol active = HostAnUnopenableTab("active", ActiveProtocol);
        RecordingProtocol target = HostAnUnopenableTab("target", TargetProtocol);
        ConnectionTabPage targetPage = PageOf(target);
        SelectByLeftClick(PageOf(active));
        using var recorder = new MessageRecorder();

        RightClick(CentreOf(targetPage));
        MenuItem("cmenTabDuplicateTab").PerformClick();
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(OpensOf(recorder, TargetProtocol), Is.EqualTo(1), "The target's Connection was not opened.");
            Assert.That(target.CloseCalls, Is.Zero, "Duplicate closed the target's session.");
            Assert.That(_window.Pages.Tabs, Does.Contain(targetPage));
            Assert.That(OpensOf(recorder, ActiveProtocol), Is.Zero, "The active Tab's Connection was opened.");
        });
    }

    /// <summary>
    /// Full Screen, SmartSize and PuTTY Settings act on the right-clicked Tab, and bring it to the
    /// front first (#531). The Session here is neither RDP nor PuTTY, so nothing more happens.
    /// </summary>
    [TestCase("cmenTabFullscreen")]
    [TestCase("cmenTabSmartSize")]
    [TestCase("cmenTabPuttySettings")]
    public void ACommandThatNeedsTheSessionInFrontSelectsItsTab(string item)
    {
        ConnectionTabPage activePage = PageOf(HostATab("active"));
        ConnectionTabPage targetPage = PageOf(HostATab("target"));
        SelectByLeftClick(activePage);
        RightClick(CentreOf(targetPage));
        Assume.That(_window.Pages.SelectedTab, Is.SameAs(activePage));

        // The items are hidden for this kind of Session, and a hidden item takes no click.
        MenuItem(item).Available = true;
        MenuItem(item).PerformClick();

        Assert.That(_window.Pages.SelectedTab, Is.SameAs(targetPage));
    }

    /// <summary>Rename Tab asks for the new title, and keeps the old one when that is cancelled (#531).</summary>
    [Test]
    public void RenameTabAsksForTheTitleAndKeepsItWhenCancelled()
    {
        ConnectionTabPage page = PageOf(HostATab("before"));
        string before = page.Title;
        RightClick(CentreOf(page));
        using var recorder = new MessageRecorder();

        IReadOnlyList<string> opened = ModalDialogProbe.TitlesOpenedBy(
            () => MenuItem("cmenTabRenameTab").PerformClick());

        Assert.Multiple(() =>
        {
            if (ModalDialogProbe.DialogsCanOpen)
            {
                Assert.That(opened, Is.EqualTo(new[] { Language.strNewTitle }));
            }
            else
            {
                // RenameTab logs the refusal itself, so it does not reach the probe.
                Assert.That(recorder.Matching(MessageClass.ErrorMsg, "RenameTab"), Has.Count.EqualTo(1));
            }

            Assert.That(page.Title, Is.EqualTo(before));
        });
    }

    private const ProtocolType ActiveProtocol = (ProtocolType)901;
    private const ProtocolType TargetProtocol = (ProtocolType)902;

    private RecordingProtocol HostAnUnopenableTab(string name, ProtocolType protocol)
    {
        RecordingProtocol session = HostATab(name);
        ConnectionInfo info = session.InterfaceControl!.Info;
        info.Hostname = name + ".example.org";
        info.Protocol = protocol;
        return session;
    }

    /// <summary>
    /// How many times the Connection with <paramref name="protocol"/> was opened: each open ends in
    /// an error naming the protocol, by its number.
    /// </summary>
    private static int OpensOf(MessageRecorder recorder, ProtocolType protocol) =>
        recorder.Matching(MessageClass.ErrorMsg, ((int)protocol).ToString(CultureInfo.InvariantCulture)).Count;

    /// <summary>The centre of the close glyph the active Tab draws at its right edge.</summary>
    private Point CloseGlyphOf(ConnectionTabPage page)
    {
        Rectangle glyph = _strip.CloseBounds(page);
        Assume.That(glyph.IsEmpty, Is.False, "The Tab draws no close glyph.");
        return CentreOf(glyph);
    }

    /// <summary>
    /// What Windows does for a click on an inactive main window, minus the cursor: a
    /// <c>WM_MOUSEACTIVATE</c> naming the button message, then the click activation.
    /// </summary>
    private static void ActivateMainWindowByClick(int buttonDown, Control clicked, Point screenPosition)
    {
        IntPtr main = FrmMain.Default.Handle;
        if (buttonDown != NoMouseActivate)
        {
            NativeMethods.SendMessage(main, WM_MOUSEACTIVATE, main, (IntPtr)((buttonDown << 16) | HTCLIENT));
        }

        FrmMain.Default.OnClickActivation(clicked, screenPosition);
    }

    private Point BesideTheLastTab()
    {
        Rectangle lastTab = _strip.TabBounds(_window.Pages.Tabs[^1]);
        var empty = new Point(lastTab.Right + 40, lastTab.Top + lastTab.Height / 2);
        Assume.That(_strip.ClientRectangle.Contains(empty), Is.True,
                    "The strip is too narrow for a point beside its last Tab.");
        return empty;
    }

    /// <returns>The selected Tab between the button going down and coming up.</returns>
    private ConnectionTabPage? MiddleClick(Point location)
    {
        Send(WM_MBUTTONDOWN, MK_MBUTTON, location);
        ConnectionTabPage? selectedAfterButtonDown = _window.Pages.SelectedTab;
        Send(WM_MBUTTONUP, 0, location);
        return selectedAfterButtonDown;
    }

    private RecordingProtocol HostATab(string name) => Host(new RecordingProtocol(name), name);

    private IdlePutty HostAPuttyTab(string name) => Host(new IdlePutty(), name);

    /// <summary>
    /// An RDP Tab as far as the menu can tell. Not initialized, so no ActiveX control is
    /// created; its Full Screen and Smart Size read false.
    /// </summary>
    private RdpProtocol HostAnRdpTab(string name)
    {
        var connectionInfo = new ConnectionInfo { Name = name };
        ConnectionTabPage tabPage = _window.AddConnectionTab(connectionInfo)
                          ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        var protocol = new RdpProtocol();
        protocol.InterfaceControl = new InterfaceControl(tabPage, protocol, connectionInfo);
        // What ProtocolBase.Initialize does first, and all the menu reads.
        tabPage.Tag = protocol.InterfaceControl;
        return protocol;
    }

    private T Host<T>(T protocol, string name) where T : ProtocolBase
    {
        var connectionInfo = new ConnectionInfo { Name = name };
        ConnectionTabPage tabPage = _window.AddConnectionTab(connectionInfo)
                          ?? throw new AssertionException("AddConnectionTab returned no tab page.");

        protocol.InterfaceControl = new InterfaceControl(tabPage, protocol, connectionInfo);
        Assert.That(protocol.Initialize(), Is.True, "ProtocolBase.Initialize() failed.");

        // As ConnectionInitiator wires it: a closed session takes its Tab with it.
        protocol.Closed += _window.OnProtocolClosed;
        return protocol;
    }

    private static ConnectionTabPage PageOf(ProtocolBase protocol) =>
        protocol.InterfaceControl?.Parent as ConnectionTabPage
        ?? throw new AssertionException("The protocol was not hosted in a tab page.");

    private ToolStripItem MenuItem(string name) =>
        _window.cmenTab.Items[name] ?? throw new AssertionException($"The Tab menu has no item {name}.");

    /// <summary>Makes <paramref name="page"/> the active Tab by a left click on it.</summary>
    private void SelectByLeftClick(ConnectionTabPage page)
    {
        LeftClick(CentreOf(page));
        Assume.That(_window.Pages.SelectedTab, Is.SameAs(page), "The setup could not select the Tab.");
    }

    private void LeftClick(Point location)
    {
        Send(WM_LBUTTONDOWN, MK_LBUTTON, location);
        Send(WM_LBUTTONUP, 0, location);
    }

    /// <returns>The selected Tab between the button going down and coming up.</returns>
    private ConnectionTabPage? RightClick(Point location)
    {
        Send(WM_RBUTTONDOWN, MK_RBUTTON, location);
        ConnectionTabPage? selectedAfterButtonDown = _window.Pages.SelectedTab;
        Send(WM_RBUTTONUP, 0, location);
        return selectedAfterButtonDown;
    }

    private static Point CentreOf(Rectangle bounds) =>
        new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);

    private Point CentreOf(ConnectionTabPage page)
    {
        Rectangle rect = _strip.TabBounds(page);
        // Left of centre, away from the close button the selected Tab draws at its right edge.
        return new Point(rect.Left + rect.Width / 4, rect.Top + rect.Height / 2);
    }

    private void Send(int message, int keys, Point location) =>
        NativeMethods.SendMessage(_strip.Handle, message, (IntPtr)keys,
                                  (IntPtr)((location.Y << 16) | (location.X & 0xFFFF)));
}
