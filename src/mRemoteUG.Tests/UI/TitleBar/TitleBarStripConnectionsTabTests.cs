using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.Connection;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI;
using mRemoteUG.UI.TitleBar;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.TitleBar;

/// <summary>The connections Tab in the title bar: always there, always first, and nothing closes it.</summary>
/// <remarks>Mouse and keys are real messages, sent to the strip's window.</remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001", Justification = "[TearDown] disposes them after every test.")]
public class TitleBarStripConnectionsTabTests
{
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_MBUTTONDOWN = 0x0207;
    private const int WM_MBUTTONUP = 0x0208;
    private const int MK_LBUTTON = 0x0001;

    private SettingsSnapshot _settings = null!;
    private Form _form = null!;
    private TitleBarStrip _strip = null!;
    private ConnectionWindow _window = null!;
    private TreeTabPage _treeTab = null!;
    private int _menus;

    [SetUp]
    public void SetUp()
    {
        MainWindowThread.RequireTheCallingThread();
        _settings = new SettingsSnapshot();
        Settings.Default.ConfirmCloseConnection = (int)mRemoteUG.Config.ConfirmCloseMode.Never;
        Settings.Default.DoubleClickOnTabClosesIt = true;
        _window = new ConnectionWindow();
        _treeTab = _window.Pages.AddTreeTab(new BaseWindow(), new BaseWindow());
        _strip = new TitleBarStrip { Dock = DockStyle.Top };
        _strip.Controls.Add(new TitleBarMenu { Dock = DockStyle.None, Items = { "..." } });
        _form = new Form { ClientSize = new Size(1500, 200) };
        _form.Controls.Add(_strip);
        _form.Show();
        _strip.ShowTabsOf(_window);
        _menus = 0;
        _window.cmenTab.Opening += (_, e) =>
        {
            _menus++;
            e.Cancel = true;
        };
    }

    [TearDown]
    public void TearDown()
    {
        _form.Dispose();
        _window.Dispose();
        _settings.Dispose();
    }

    [Test]
    public void ItIsNarrowAndLeftOfTheOthers()
    {
        ConnectionTabPage session = AddTabs(1)[0];
        Rectangle tree = _strip.TabBounds(_treeTab);

        Assert.Multiple(() =>
        {
            Assert.That(tree.Width, Is.LessThan(DpiScaling.Scale(TitleBarStrip.LogicalMinTabWidth, _strip.DeviceDpi)));
            Assert.That(tree.Right, Is.EqualTo(_strip.TabBounds(session).Left));
            Assert.That(_strip.CloseBounds(_treeTab).IsEmpty, Is.True);
        });
    }

    [Test]
    public void HoweverManyTabsThereAreItStaysInView()
    {
        ConnectionTabPage[] tabs = AddTabs(60);
        Rectangle before = _strip.TabBounds(_treeTab);
        _window.Pages.SelectedTab = tabs[0];
        _window.Pages.SelectedTab = tabs[59];
        Assume.That(_strip.Overflows, Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(_strip.TabBounds(tabs[0]).IsEmpty, Is.True);
            Assert.That(_strip.TabBounds(_treeTab), Is.EqualTo(before));
            Assert.That(_strip.FillOverflowMenu().Items, Has.Count.EqualTo(60));
        });

        _window.SelectTab(_treeTab);

        Assert.That(_strip.TabBounds(tabs[59]).IsEmpty, Is.False, "Selecting it scrolled the row.");
    }

    [Test]
    public void AClickSelectsIt()
    {
        AddTabs(1);

        Click(WM_LBUTTONDOWN, WM_LBUTTONUP);

        Assert.That(_window.Pages.SelectedPage, Is.SameAs(_treeTab));
    }

    [Test]
    public void NoOtherClickDoesAnything()
    {
        ConnectionTabPage[] tabs = AddTabs(2);

        Click(WM_MBUTTONDOWN, WM_MBUTTONUP);
        Click(WM_RBUTTONDOWN, WM_RBUTTONUP);
        MainTabPage? selected = _window.Pages.SelectedPage;
        Click(WM_LBUTTONDOWN, WM_LBUTTONUP);
        Click(WM_LBUTTONDOWN, WM_LBUTTONUP);

        Assert.Multiple(() =>
        {
            Assert.That(selected, Is.SameAs(tabs[1]));
            Assert.That(_menus, Is.Zero, "It got a Tab menu.");
            Assert.That(_window.Pages.AllTabs, Is.EqualTo(new MainTabPage[] { _treeTab, tabs[0], tabs[1] }));
        });
    }

    [Test]
    public void NoTabIsDraggedInFrontOfItAndItIsNotDragged()
    {
        ConnectionTabPage[] tabs = AddTabs(3);

        Drag(CentreOf(tabs[2]), new Point(0, _strip.Height / 2));
        IReadOnlyList<MainTabPage> afterASession = [.. _window.Pages.AllTabs];
        Drag(CentreOf(_treeTab), CentreOf(tabs[1]));

        Assert.Multiple(() =>
        {
            Assert.That(afterASession, Is.EqualTo(new MainTabPage[] { _treeTab, tabs[2], tabs[0], tabs[1] }));
            Assert.That(_window.Pages.AllTabs, Is.EqualTo(afterASession));
        });
    }

    [Test]
    public void TheKeysOfTheStripReachItAndDoNotCloseOrMoveIt()
    {
        ConnectionTabPage[] tabs = AddTabs(2);
        Press(Keys.Home);
        MainTabPage? focused = _strip.KeyboardTab;

        Press(Keys.Delete);
        Press(Keys.Apps);
        Press(Keys.Enter);

        Assert.Multiple(() =>
        {
            Assert.That(focused, Is.SameAs(_treeTab));
            Assert.That(_menus, Is.Zero);
            Assert.That(_window.Pages.AllTabs, Is.EqualTo(new MainTabPage[] { _treeTab, tabs[0], tabs[1] }));
            Assert.That(_window.Pages.SelectedPage, Is.SameAs(_treeTab));
        });
    }

    [Test]
    public void AScreenReaderFindsItFirstByName()
    {
        AddTabs(1);
        AccessibleObject strip = _strip.AccessibilityObject;
        AccessibleObject tab = strip.GetChild(0)!;

        tab.DoDefaultAction();

        Assert.Multiple(() =>
        {
            Assert.That(tab.Role, Is.EqualTo(AccessibleRole.PageTab));
            Assert.That(tab.Name, Is.EqualTo(Language.strConnections));
            Assert.That(tab.Bounds, Is.EqualTo(_strip.RectangleToScreen(_strip.TabBounds(_treeTab))));
            Assert.That(tab.State.HasFlag(AccessibleStates.Selected), Is.True);
            Assert.That(_window.Pages.SelectedPage, Is.SameAs(_treeTab));
            Assert.That(strip.GetSelected()?.Name, Is.EqualTo(Language.strConnections));
        });
    }

    [Test]
    public void ItsToolTipSaysWhatItIsAndNamesTheKey()
    {
        Assert.That(_strip.ToolTipOf(_treeTab), Is.EqualTo(Language.strConnectionsTabToolTip));
    }

    [TestCase(16)]
    [TestCase(24)]
    [TestCase(32)]
    public void TheIconIsTheApplicationsAtTheSizeItIsDrawn(int size)
    {
        _ = _strip.TreeTabIcon(48);

        Assert.That(_strip.TreeTabIcon(size).Size, Is.EqualTo(new Size(size, size)));
    }

    [Test]
    public void TheIconIsDrawnInTheMiddleOfIt()
    {
        AddTabs(1);
        using var bitmap = new Bitmap(_strip.Width, _strip.Height);
        _strip.DrawToBitmap(bitmap, _strip.ClientRectangle);
        Rectangle bounds = _strip.TabBounds(_treeTab);
        Color back = bitmap.GetPixel(bounds.Left + 2, bounds.Top + 2);
        int[] drawn =
        [
            .. Enumerable.Range(bounds.Left, bounds.Width)
                .Where(x => Enumerable.Range(bounds.Top, bounds.Height).Any(y => bitmap.GetPixel(x, y) != back))
        ];

        Assert.That(drawn, Is.Not.Empty);
        Assert.That((drawn[0] + drawn[^1]) / 2.0, Is.EqualTo(bounds.Left + bounds.Width / 2.0).Within(2));
    }

    private ConnectionTabPage[] AddTabs(int count) =>
    [
        .. Enumerable.Range(0, count).Select(
            i => _window.AddConnectionTab(new ConnectionInfo { Name = $"server{i}" })
                 ?? throw new AssertionException("AddConnectionTab returned no tab page."))
    ];

    private Point CentreOf(MainTabPage tab)
    {
        Rectangle bounds = _strip.TabBounds(tab);
        return new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
    }

    private void Click(int down, int up)
    {
        Send(down, 0, CentreOf(_treeTab));
        Send(up, 0, CentreOf(_treeTab));
    }

    private void Drag(Point from, Point to)
    {
        Send(WM_LBUTTONDOWN, MK_LBUTTON, from);
        Send(WM_MOUSEMOVE, MK_LBUTTON, to);
        Send(WM_LBUTTONUP, 0, to);
    }

    private void Press(Keys key) => NativeMethods.SendMessage(_strip.Handle, WM_KEYDOWN, (nint)key, 0);

    private void Send(int message, int keys, Point location) =>
        NativeMethods.SendMessage(_strip.Handle, message, keys, (location.Y << 16) | (location.X & 0xFFFF));
}
