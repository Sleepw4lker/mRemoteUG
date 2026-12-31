using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.Config;
using mRemoteUG.Connection;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.TitleBar;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.TitleBar;

/// <summary>
/// What the strip shows and how it is used, apart from the clicks on a Tab, which are in
/// <c>ConnectionWindowTabClickTests</c>.
/// </summary>
/// <remarks>Mouse and keys are real messages, sent to the strip's window.</remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001", Justification = "[TearDown] disposes both windows after every test.")]
public class TitleBarStripTests
{
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_MBUTTONDOWN = 0x0207;
    private const int WM_MBUTTONUP = 0x0208;
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int WM_MOUSELEAVE = 0x02A3;
    private const int MK_LBUTTON = 0x0001;
    private const int MK_MBUTTON = 0x0010;

    private Form _form = null!;
    private TitleBarStrip _strip = null!;
    private ConnectionWindow _window = null!;
    private int _savedConfirmClose;

    [SetUp]
    public void SetUp()
    {
        MainWindowThread.RequireTheCallingThread();
        // A Tab closed by mistake would ask, and the test would wait for the answer.
        _savedConfirmClose = Settings.Default.ConfirmCloseConnection;
        Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseMode.Never;
        _window = new ConnectionWindow();
        _strip = new TitleBarStrip { Dock = DockStyle.Top };
        _strip.Controls.Add(new TitleBarMenu { Dock = DockStyle.None, Items = { "..." } });
        _form = new Form { ClientSize = new Size(1500, 200) };
        _form.Controls.Add(_strip);
        _form.Show();
        _strip.ShowTabsOf(_window);
    }

    [TearDown]
    public void TearDown()
    {
        _form.Dispose();
        _window.Dispose();
        Settings.Default.ConfirmCloseConnection = _savedConfirmClose;
    }

    [Test]
    public void WithoutTabsTheStripIsOneCaption()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_strip.Overflows, Is.False);
            Assert.That(HitAt(new Point(20, _strip.Height - 5)), Is.EqualTo(TitleBarNative.HTCAPTION));
        });
    }

    [Test]
    public void TabsShareTheRoomAndLeaveSomeCaptionFree()
    {
        ConnectionTabPage[] tabs = AddTabs(5);
        Rectangle last = _strip.TabBounds(tabs[4]);

        Assert.Multiple(() =>
        {
            Assert.That(tabs.Select(tab => _strip.TabBounds(tab).Width).Distinct().Count(), Is.EqualTo(1));
            Assert.That(tabs.Skip(1).Select(tab => _strip.TabBounds(tab).Left),
                        Is.EqualTo(tabs.SkipLast(1).Select(tab => _strip.TabBounds(tab).Right)));
            Assert.That(HitAt(new Point(last.Left + 5, last.Bottom - 5)), Is.EqualTo(TitleBarNative.HTCLIENT));
            Assert.That(HitAt(new Point(last.Right + 5, last.Bottom - 5)), Is.EqualTo(TitleBarNative.HTCAPTION));
        });
    }

    [Test]
    public void TheWindowButtonsAreWindowsOwnToWindows()
    {
        int[] buttons = [TitleBarNative.HTMINBUTTON, TitleBarNative.HTMAXBUTTON, TitleBarNative.HTCLOSE];

        Assert.That(buttons.Select(button => HitAt(CentreOf(_strip.ButtonBounds(button)))), Is.EqualTo(buttons),
                    "Without HTMAXBUTTON there are no snap layouts.");
    }

    [Test]
    public void TheMenuButtonHasTheSizeOfAWindowButton()
    {
        Assert.That(_strip.Controls[0].Size,
                    Is.EqualTo(_strip.ButtonBounds(TitleBarNative.HTMINBUTTON).Size));
    }

    [Test]
    public void TheTopEdgeResizesUntilTheWindowIsMaximized()
    {
        ConnectionTabPage tab = AddTabs(1)[0];
        var onTopOfTheTab = new Point(_strip.TabBounds(tab).Left + 60, 1);
        int normal = HitAt(onTopOfTheTab);

        _form.WindowState = FormWindowState.Maximized;

        Assert.Multiple(() =>
        {
            Assert.That(normal, Is.EqualTo(TitleBarNative.HTTOP));
            Assert.That(HitAt(onTopOfTheTab), Is.EqualTo(TitleBarNative.HTCLIENT),
                        "A mouse pushed against the top of the screen misses the Tab.");
        });
    }

    [Test]
    public void InFullScreenThereIsNoFrame()
    {
        _form.FormBorderStyle = FormBorderStyle.None;

        Assert.That(HitAt(CentreOf(_strip.ButtonBounds(TitleBarNative.HTCLOSE))),
                    Is.EqualTo(TitleBarNative.HTCLIENT));
    }

    [Test]
    public void ATabThatDoesNotFitIsScrolledToWhenItIsSelected()
    {
        ConnectionTabPage[] tabs = AddTabs(40);
        _window.Pages.SelectedTab = tabs[0];
        Assume.That(_strip.Overflows, Is.True);
        Assert.That(_strip.TabBounds(tabs[39]).IsEmpty, Is.True);

        _window.Pages.SelectedTab = tabs[39];

        Assert.Multiple(() =>
        {
            Assert.That(_strip.TabBounds(tabs[39]).IsEmpty, Is.False);
            Assert.That(_strip.TabBounds(tabs[0]).IsEmpty, Is.True);
            Assert.That(_strip.OverflowBounds.Right, Is.LessThan(_strip.Controls[0].Left));
        });
    }

    [Test]
    public void TheWheelScrollsTheRowAndSelectsNothing()
    {
        ConnectionTabPage[] tabs = AddTabs(40);
        _window.Pages.SelectedTab = tabs[0];
        Assume.That(SystemInformation.MouseWheelScrollLines, Is.Not.Zero, "The wheel is switched off in Windows.");

        Wheel(-1);
        Rectangle afterOneNotch = _strip.TabBounds(tabs[0]);
        Wheel(-100);
        Rectangle lastAtTheEnd = _strip.TabBounds(tabs[39]);
        Wheel(100);

        Assert.Multiple(() =>
        {
            Assert.That(afterOneNotch.IsEmpty, Is.True, "One notch did not scroll.");
            Assert.That(lastAtTheEnd.IsEmpty, Is.False, "The end of the row was not reached.");
            Assert.That(_strip.TabBounds(tabs[0]).IsEmpty, Is.False, "The start of the row was not reached.");
            Assert.That(_window.Pages.SelectedTab, Is.SameAs(tabs[0]));
        });
    }

    [Test]
    public void TheWheelDoesNothingWhileEveryTabFits()
    {
        ConnectionTabPage[] tabs = AddTabs(3);
        Rectangle before = _strip.TabBounds(tabs[0]);

        Wheel(-5);

        Assert.That(_strip.TabBounds(tabs[0]), Is.EqualTo(before));
    }

    [Test]
    public void TheWheelTakesADraggedTabPastTheVisibleOnes()
    {
        ConnectionTabPage[] tabs = AddTabs(40);
        _window.Pages.SelectedTab = tabs[0];
        Point from = OnTheTitleOf(tabs[0]);
        Point to = OnTheTitleOf(tabs[2]);
        Send(WM_LBUTTONDOWN, MK_LBUTTON, from);
        Send(WM_MOUSEMOVE, MK_LBUTTON, to);
        int before = _window.Pages.IndexOf(tabs[0]);

        Wheel(-100, to);
        int after = _window.Pages.IndexOf(tabs[0]);
        Send(WM_LBUTTONUP, 0, to);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(2));
            Assert.That(after, Is.GreaterThan(_strip.VisibleCount));
            Assert.That(_window.Pages.SelectedTab, Is.SameAs(tabs[0]));
        });
    }

    [Test]
    public void TheOverflowMenuListsEveryTabAndSelectsTheOneClicked()
    {
        ConnectionTabPage[] tabs = AddTabs(40);
        tabs[3].Title = "R&D";

        ContextMenuStrip menu = _strip.FillOverflowMenu();
        Assert.Multiple(() =>
        {
            Assert.That(menu.Items, Has.Count.EqualTo(40));
            Assert.That(menu.Items[3].Text, Is.EqualTo("R&&D"));
            Assert.That(menu.Items.Cast<ToolStripMenuItem>().Single(item => item.Checked),
                        Is.SameAs(menu.Items[_window.Pages.IndexOf(_window.Pages.SelectedTab!)]));
        });

        menu.Items[7].PerformClick();

        Assert.That(_window.Pages.SelectedTab, Is.SameAs(tabs[7]));
    }

    [Test]
    public void DraggingATabMovesItWithoutTouchingItsWindow()
    {
        ConnectionTabPage[] tabs = AddTabs(3);
        nint window = tabs[0].Handle;
        Point from = OnTheTitleOf(tabs[0]);
        Point to = OnTheTitleOf(tabs[2]);

        Send(WM_LBUTTONDOWN, MK_LBUTTON, from);
        Send(WM_MOUSEMOVE, MK_LBUTTON, to);
        Send(WM_LBUTTONUP, 0, to);

        Assert.Multiple(() =>
        {
            Assert.That(_window.Pages.Tabs, Is.EqualTo(new[] { tabs[1], tabs[2], tabs[0] }));
            Assert.That(_window.Pages.SelectedTab, Is.SameAs(tabs[0]));
            Assert.That(tabs[0].Handle, Is.EqualTo(window));
        });
    }

    [Test]
    public void AClickThatTremblesDoesNotMoveATab()
    {
        ConnectionTabPage[] tabs = AddTabs(3);
        Point from = OnTheTitleOf(tabs[0]);

        Send(WM_LBUTTONDOWN, MK_LBUTTON, from);
        Send(WM_MOUSEMOVE, MK_LBUTTON, from + new Size(1, 1));
        Send(WM_LBUTTONUP, 0, from + new Size(1, 1));

        Assert.That(_window.Pages.Tabs, Is.EqualTo(tabs));
    }

    [Test]
    public void TheArrowsMoveTheFocusAndEnterSelects()
    {
        ConnectionTabPage[] tabs = AddTabs(3);
        _window.Pages.SelectedTab = tabs[0];

        Press(Keys.Right);
        Press(Keys.Right);
        Assert.Multiple(() =>
        {
            Assert.That(_strip.KeyboardTab, Is.SameAs(tabs[2]));
            Assert.That(_window.Pages.SelectedTab, Is.SameAs(tabs[0]), "An arrow selected a Tab.");
        });

        Press(Keys.Enter);

        Assert.That(_window.Pages.SelectedTab, Is.SameAs(tabs[2]));
    }

    /// <summary>A second Delete must not close the selected Session, which nobody went to.</summary>
    [Test]
    public void ClosingTheTabWithTheKeyboardMovesOnToItsNeighbour()
    {
        ConnectionTabPage[] tabs = AddTabs(4);
        _window.Pages.SelectedTab = tabs[0];
        Press(Keys.Right);
        Press(Keys.Right);

        _window.Pages.Remove(tabs[2]);
        MainTabPage? afterTheFirst = _strip.KeyboardTab;
        _window.Pages.Remove(tabs[3]);

        Assert.That((afterTheFirst, _strip.KeyboardTab), Is.EqualTo((tabs[3], tabs[1])));
        tabs[2].Dispose();
        tabs[3].Dispose();
    }

    [Test]
    public void ACutTitleIsRecognisedForItsTooltip()
    {
        ConnectionTabPage tab = AddTabs(1)[0];
        bool shortTitle = _strip.IsTitleCut(tab);

        tab.Title = new string('m', 200);

        Assert.That((shortTitle, _strip.IsTitleCut(tab)), Is.EqualTo((false, true)));
    }

    [Test]
    public void AScreenReaderFindsTheTabsTheMenuAndTheButtons()
    {
        ConnectionTabPage[] tabs = AddTabs(2);
        _window.Pages.SelectedTab = tabs[1];
        AccessibleObject strip = _strip.AccessibilityObject;
        AccessibleObject[] children = [.. Enumerable.Range(0, strip.GetChildCount()).Select(i => strip.GetChild(i)!)];

        Assert.Multiple(() =>
        {
            Assert.That(children.Select(child => child.Role), Is.EqualTo(new[]
            {
                AccessibleRole.PageTab, AccessibleRole.PageTab, AccessibleRole.MenuBar,
                AccessibleRole.PushButton, AccessibleRole.PushButton, AccessibleRole.PushButton
            }));
            Assert.That(children.Take(2).Select(child => child.Name), Is.EqualTo(tabs.Select(tab => tab.Title)));
            Assert.That(children.Where(child => child.State.HasFlag(AccessibleStates.Selected)),
                        Is.EqualTo(new[] { children[1] }));
            Assert.That(children[0].Bounds, Is.EqualTo(_strip.RectangleToScreen(_strip.TabBounds(tabs[0]))));
        });

        children[0].DoDefaultAction();

        Assert.That(_window.Pages.SelectedTab, Is.SameAs(tabs[0]));
    }

    /// <summary>The main window closes with Sessions open, so the strip must not outlive its window's Tabs.</summary>
    [Test]
    public void ADisposedStripNoLongerFollowsTheTabs()
    {
        _strip.Dispose();

        Assert.That(() => AddTabs(2), Throws.Nothing);
    }

    [Test]
    public void TheCloseButtonUnderTheMouseHasAColourOfItsOwn([Values(0, 1)] int index)
    {
        ConnectionTabPage[] tabs = AddTabs(2);
        _window.Pages.SelectedTab = tabs[0];
        Rectangle close = _strip.CloseBounds(tabs[index]);
        // Inside the button and beside the cross.
        var probe = new Point(close.Left + close.Width / 2, close.Top + 3);
        Color BackOfTheButton() => ColourAt(probe);

        Send(WM_MOUSEMOVE, 0, OnTheTitleOf(tabs[index]));
        Color onTheTitle = BackOfTheButton();
        Send(WM_MOUSEMOVE, 0, CentreOf(close));
        Color onTheButton = BackOfTheButton();
        Send(WM_MOUSEMOVE, 0, OnTheTitleOf(tabs[index]));

        Assert.Multiple(() =>
        {
            Assert.That(onTheButton, Is.Not.EqualTo(onTheTitle));
            Assert.That(BackOfTheButton(), Is.EqualTo(onTheTitle));
        });
    }

    [Test]
    public void TheTabUnderTheMouseHasAColourOfItsOwn()
    {
        ConnectionTabPage[] tabs = AddTabs(3);
        _window.Pages.SelectedTab = tabs[0];
        Color BackOf(ConnectionTabPage tab) => ColourAt(BesideTheTitleOf(tab));

        Color before = BackOf(tabs[1]);

        Send(WM_MOUSEMOVE, 0, OnTheTitleOf(tabs[1]));
        Color under = BackOf(tabs[1]);

        Assert.Multiple(() =>
        {
            Assert.That(under, Is.Not.EqualTo(before));
            Assert.That(under, Is.Not.EqualTo(BackOf(tabs[0])), "it would look selected");
            Assert.That(BackOf(tabs[2]), Is.EqualTo(before));
        });

        Send(WM_MOUSELEAVE, 0, Point.Empty);
        Assert.That(BackOf(tabs[1]), Is.EqualTo(before));
    }

    /// <summary>The tests above draw the strip themselves, so they do not see whether it draws again.</summary>
    [Test]
    public void AMouseThatMovesOnMakesTheStripDrawAgain()
    {
        ConnectionTabPage[] tabs = AddTabs(2);
        int drawn = 0;
        _strip.Invalidated += (_, _) => drawn++;
        int DrawnBy(Action action)
        {
            drawn = 0;
            action();
            return drawn;
        }

        Assert.Multiple(() =>
        {
            Assert.That(DrawnBy(() => Send(WM_MOUSEMOVE, 0, OnTheTitleOf(tabs[0]))), Is.Positive, "onto a Tab");
            Assert.That(DrawnBy(() => Send(WM_MOUSEMOVE, 0, OnTheTitleOf(tabs[0]))), Is.Zero, "within it");
            Assert.That(DrawnBy(() => Send(WM_MOUSEMOVE, 0, CentreOf(_strip.CloseBounds(tabs[0])))), Is.Positive,
                        "onto its close button");
            Assert.That(DrawnBy(() => Send(WM_MOUSELEAVE, 0, Point.Empty)), Is.Positive, "away");
        });
    }

    [Test]
    public void LeavingTheFrameLateKeepsTheTabUnderTheMouse()
    {
        ConnectionTabPage[] tabs = AddTabs(2);
        _window.Pages.SelectedTab = tabs[0];
        _strip.SetHotButton(TitleBarNative.HTMINBUTTON);
        Send(WM_MOUSEMOVE, 0, OnTheTitleOf(tabs[1]));

        _strip.LeaveButtons();

        Assert.That(ColourAt(BesideTheTitleOf(tabs[1])), Is.Not.EqualTo(ColourAt(new Point(1, _strip.Height / 2))));
    }

    [Test]
    public void AnotherTabClosingKeepsTheHighlightUnderTheMouse()
    {
        ConnectionTabPage[] tabs = AddTabs(3);
        _window.Pages.SelectedTab = tabs[0];
        Rectangle close = _strip.CloseBounds(tabs[1]);
        var probe = new Point(close.Left + close.Width / 2, close.Top + 3);
        Send(WM_MOUSEMOVE, 0, CentreOf(close));
        Color before = ColourAt(probe);

        tabs[1].Dispose();

        Assert.Multiple(() =>
        {
            Assert.That(_strip.CloseBounds(tabs[2]), Is.EqualTo(close), "The next Tab is not under the mouse.");
            Assert.That(ColourAt(probe), Is.EqualTo(before));
        });
    }

    [Test]
    public void AMiddleClickHasToStartOnTheTabItCloses()
    {
        ConnectionTabPage[] tabs = AddTabs(2);

        Send(WM_MBUTTONDOWN, MK_MBUTTON, OnTheTitleOf(tabs[0]));
        Send(WM_MBUTTONUP, 0, OnTheTitleOf(tabs[1]));

        Assert.That(_window.Pages.Tabs, Is.EqualTo(tabs));
    }

    [Test]
    public void TheTopEdgeAboveTheMenuButtonIsTheWindowsToo()
    {
        Control menu = _strip.Controls[0];

        Assert.Multiple(() =>
        {
            Assert.That(MenuHitAt(1), Is.EqualTo(TitleBarNative.HTTRANSPARENT));
            Assert.That(MenuHitAt(menu.Height / 2), Is.EqualTo(TitleBarNative.HTCLIENT));
        });

        int MenuHitAt(int y)
        {
            Point screen = menu.PointToScreen(new Point(menu.Width / 2, y));
            return (int)NativeMethods.SendMessage(menu.Handle, TitleBarNative.WM_NCHITTEST, 0,
                                                  (screen.Y << 16) | (screen.X & 0xFFFF));
        }
    }

    private Color ColourAt(Point point)
    {
        using var bitmap = new Bitmap(_strip.Width, _strip.Height);
        _strip.DrawToBitmap(bitmap, _strip.ClientRectangle);
        return bitmap.GetPixel(point.X, point.Y);
    }

    private Point BesideTheTitleOf(ConnectionTabPage tab) => new(_strip.TabBounds(tab).Left + 2, _strip.Height / 2);

    private ConnectionTabPage[] AddTabs(int count) =>
    [
        .. Enumerable.Range(0, count).Select(
            i => _window.AddConnectionTab(new ConnectionInfo { Name = $"server{i}" })
                 ?? throw new AssertionException("AddConnectionTab returned no tab page."))
    ];

    private void Wheel(int notches, Point? at = null)
    {
        // Unlike the other mouse messages, this one carries a screen position.
        Point screen = _strip.PointToScreen(at ?? new Point(50, _strip.Height / 2));
        NativeMethods.SendMessage(_strip.Handle, WM_MOUSEWHEEL,
                                  notches * SystemInformation.MouseWheelScrollDelta * 65536,
                                  (screen.Y << 16) | (screen.X & 0xFFFF));
    }

    private int HitAt(Point point) => _strip.HitTest(_strip.PointToScreen(point));

    private static Point CentreOf(Rectangle bounds) =>
        new(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);

    private Point OnTheTitleOf(ConnectionTabPage tab)
    {
        Rectangle bounds = _strip.TabBounds(tab);
        return new Point(bounds.Left + bounds.Width / 4, bounds.Top + bounds.Height / 2);
    }

    private void Press(Keys key) => NativeMethods.SendMessage(_strip.Handle, WM_KEYDOWN, (nint)key, 0);

    private void Send(int message, int keys, Point location) =>
        NativeMethods.SendMessage(_strip.Handle, message, keys, (location.Y << 16) | (location.X & 0xFFFF));
}
