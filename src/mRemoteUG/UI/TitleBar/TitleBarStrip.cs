using System.ComponentModel;

using mRemoteUG.App;
using mRemoteUG.Connection;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.Window;

using Message = System.Windows.Forms.Message;

namespace mRemoteUG.UI.TitleBar;

/// <summary>
/// The row at the top of the main window: the Tabs, the "..." menu and the window buttons (ADR-0063).
/// </summary>
/// <remarks>
/// It draws the Tabs of a <see cref="ConnectionWindow"/> and tells that window what was clicked. The
/// pages, and the Sessions in them, are not its business.
/// <para>
/// The connections Tab stands left of the row of Session Tabs, in a place of its own: the row shares
/// its width, scrolls, overflows and is reordered without it (ADR-0067).
/// </para>
/// <para>
/// Everything that is not a Tab or the menu belongs to the frame of the form: the strip answers
/// <c>HTTRANSPARENT</c> there, and the form gets the click as one on its title bar. That is why the
/// window buttons are driven by <see cref="TitleBarFrame"/> and not by the mouse events here.
/// </para>
/// </remarks>
internal sealed class TitleBarStrip : Control
{
    internal const int LogicalHeight = 40;
    internal const int LogicalMaxTabWidth = 240;
    internal const int LogicalMinTabWidth = 100;
    internal const int LogicalTreeTabWidth = 40;
    private const int LogicalTabTop = 8;
    private const int LogicalButtonWidth = 46;
    private const int LogicalOverflowWidth = 28;
    private const int LogicalMinDragWidth = 48;
    private const int LogicalPadding = 8;
    private const int LogicalIconSize = 16;
    private const int LogicalCloseSize = 22;
    private const int LogicalCloseMargin = 5;
    private const int LogicalGlyphSize = 10;

    /// <summary>The red Windows gives a close button under the mouse.</summary>
    private static readonly Color s_closeHot = Color.FromArgb(0xC4, 0x2B, 0x1C);

    private static readonly int[] s_windowButtons =
        [TitleBarNative.HTMINBUTTON, TitleBarNative.HTMAXBUTTON, TitleBarNative.HTCLOSE];

    private readonly ToolTip _toolTip = new();
    private readonly ContextMenuStrip _overflowMenu = new();
    private ConnectionWindow? _window;
    private Control? _menu;
    private int _firstVisible;
    private int _hotButton;
    private int _pressedButton;
    private MainTabPage? _hotTab;
    private bool _hotClose;
    private Point _mouse;
    private ConnectionTabPage? _pressedClose;
    private ConnectionTabPage? _pressedMiddle;
    private ConnectionTabPage? _dragged;
    private Point _dragStart;
    private bool _dragging;
    private ConnectionTabPage? _lastClickedTab;
    private long _lastClickTicks;
    private Point _lastClick;
    private MainTabPage? _keyboardTab;
    private int _keyboardIndex;
    private int _wheelDelta;
    private Icon? _treeTabIcon;

    public TitleBarStrip()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                 | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        // Double-clicks are counted below. Without UserMouse a click does not take the keyboard
        // from the Session, while the Tab key still reaches the strip.
        SetStyle(ControlStyles.StandardDoubleClick | ControlStyles.UserMouse, false);
        TabStop = true;
        AllowDrop = true;
        AccessibleRole = AccessibleRole.PageTabList;
        AccessibleName = Language.strTabs;
        _overflowMenu.Closed += (_, e) =>
        {
            // Not after a click elsewhere, which has a target of its own.
            if (e.CloseReason == ToolStripDropDownCloseReason.Keyboard)
            {
                _window?.FocusInterfaceController();
            }
        };
    }

    /// <summary>The frame that runs the window buttons for a screen reader; set by the main window.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal TitleBarFrame? Frame { get; set; }

    /// <summary>The row: the Tabs with a Session.</summary>
    private IReadOnlyList<ConnectionTabPage> Tabs => _window?.Pages.Tabs ?? [];

    /// <summary>The Tabs the keyboard and a screen reader go through: the connections Tab and the row.</summary>
    private MainTabPage[] AllTabs => [.. _window?.Pages.AllTabs ?? []];

    private MainTabPage? SelectedTab => _window?.Pages.SelectedPage;

    /// <summary>Shows the Tabs of this window from now on.</summary>
    internal void ShowTabsOf(ConnectionWindow window)
    {
        LetGoOfWindow();
        _window = window;
        window.Pages.TabsChanged += Pages_TabsChanged;
        window.Pages.SelectedTabChanged += Pages_SelectedTabChanged;
        ScrollToSelectedTab();
        Invalidate();
    }

    private void LetGoOfWindow()
    {
        if (_window != null)
        {
            _window.Pages.TabsChanged -= Pages_TabsChanged;
            _window.Pages.SelectedTabChanged -= Pages_SelectedTabChanged;
            _window = null;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            LetGoOfWindow();
            _toolTip.Dispose();
            _treeTabIcon?.Dispose();
            _overflowMenu.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Pages_TabsChanged(object? sender, EventArgs e)
    {
        // A Tab that closed, by itself or not, must not be what a mouse-up or a key acts on.
        _pressedClose = StillOpen(_pressedClose);
        _pressedMiddle = StillOpen(_pressedMiddle);
        _dragged = StillOpen(_dragged);
        _lastClickedTab = StillOpen(_lastClickedTab);
        if (_keyboardTab != null)
        {
            int index = Array.IndexOf(AllTabs, _keyboardTab);
            if (index >= 0)
            {
                _keyboardIndex = index;
            }
            else if (AllTabs.Length == 0)
            {
                _keyboardTab = null;
            }
            else
            {
                // On to its neighbour. Falling back to the selected Tab would make a second Delete
                // close a Session nobody went to.
                FocusTab(_keyboardIndex);
            }
        }

        ScrollToSelectedTab();
        RefreshHotTab();
        Invalidate();
        if (IsHandleCreated)
        {
            AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
        }
    }

    private T? StillOpen<T>(T? tab) where T : MainTabPage => tab != null && AllTabs.Contains(tab) ? tab : null;

    private void Pages_SelectedTabChanged(object? sender, EventArgs e)
    {
        _keyboardTab = null;
        ScrollToSelectedTab();
        RefreshHotTab();
        Invalidate();
        if (IsHandleCreated && SelectedTab is MainTabPage tab)
        {
            AccessibilityNotifyClients(AccessibleEvents.Selection, Array.IndexOf(AllTabs, tab));
        }
    }

    #region Metrics

    private int Scaled(int logical) => DpiScaling.Scale(logical, DeviceDpi);

    private bool IsFullScreen => FindForm()?.FormBorderStyle == FormBorderStyle.None;

    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        // The auto-scale pass scales by the font, which is not what a title bar's height follows.
        base.SetBoundsCore(x, y, width, Scaled(LogicalHeight), specified);
    }

    /// <summary>Takes its size again after a DPI change.</summary>
    internal void RefreshMetrics()
    {
        Height = Scaled(LogicalHeight);
        PerformLayout();
        ScrollToSelectedTab();
        Invalidate();
    }

    /// <summary>The menu is the one child control; it sits left of the window buttons.</summary>
    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        _menu = e.Control;
        if (_menu is ToolStrip strip)
        {
            strip.Renderer = new MenuRenderer();
        }

        if (_menu != null)
        {
            _menu.SizeChanged += (_, _) => PerformLayout();
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        SizeMenuButton();
        if (_menu != null)
        {
            _menu.Location = new Point(ButtonsLeft - _menu.Width, (Height - _menu.Height) / 2);
        }

        ScrollToSelectedTab();
    }

    /// <summary>The menu's button takes the size of a window button, on every monitor.</summary>
    private void SizeMenuButton()
    {
        if (_menu is not MenuStrip menu)
        {
            return;
        }

        var size = new Size(Scaled(LogicalButtonWidth), Height);
        menu.Padding = Padding.Empty;
        // Its own idea of its width is a little more than its one item needs.
        menu.AutoSize = false;
        menu.Size = size;
        foreach (ToolStripItem item in menu.Items)
        {
            item.AutoSize = false;
            item.Margin = Padding.Empty;
            item.Size = size;
        }
    }

    private int ButtonsLeft => Width - (IsFullScreen ? 0 : s_windowButtons.Length * Scaled(LogicalButtonWidth));

    internal Rectangle ButtonBounds(int button)
    {
        int width = Scaled(LogicalButtonWidth);
        int fromRight = s_windowButtons.Length - Array.IndexOf(s_windowButtons, button);
        return new Rectangle(Width - fromRight * width, 0, width, Height);
    }

    /// <summary>Where the row starts: after the connections Tab, which so never gives way to it.</summary>
    private int TabsLeft =>
        Scaled(LogicalPadding) + (_window?.Pages.TreeTab is null ? 0 : Scaled(LogicalTreeTabWidth));

    /// <summary>Where the Tabs end at the latest: some caption always stays free to drag the window by.</summary>
    private int TabsRight => Math.Max(TabsLeft, (_menu?.Left ?? ButtonsLeft) - Scaled(LogicalMinDragWidth));

    /// <summary>Whether not even the narrowest Tabs all fit, so that some are only in the overflow menu.</summary>
    internal bool Overflows => Tabs.Count * Scaled(LogicalMinTabWidth) > TabsRight - TabsLeft;

    /// <summary>How many Tabs fit; at least one, however narrow the window is.</summary>
    internal int VisibleCount => Overflows
        ? Math.Max(1, (TabsRight - TabsLeft - Scaled(LogicalOverflowWidth)) / Scaled(LogicalMinTabWidth))
        : Tabs.Count;

    internal Rectangle OverflowBounds =>
        Overflows
            ? new Rectangle(TabsLeft + VisibleCount * TabWidth, Scaled(LogicalTabTop),
                            Scaled(LogicalOverflowWidth), Height - Scaled(LogicalTabTop))
            : Rectangle.Empty;

    private int TabWidth =>
        Math.Clamp((TabsRight - TabsLeft) / Math.Max(1, Tabs.Count), Scaled(LogicalMinTabWidth),
                   Scaled(LogicalMaxTabWidth));

    /// <summary>Where a Tab is drawn; empty while it is only in the overflow menu.</summary>
    internal Rectangle TabBounds(MainTabPage tab)
    {
        int top = Scaled(LogicalTabTop);
        if (tab is not ConnectionTabPage session)
        {
            return new Rectangle(Scaled(LogicalPadding), top, Scaled(LogicalTreeTabWidth), Height - top);
        }

        int position = (_window?.Pages.IndexOf(session) ?? -1) - _firstVisible;
        if (position < 0 || position >= VisibleCount)
        {
            return Rectangle.Empty;
        }

        return new Rectangle(TabsLeft + position * TabWidth, top, TabWidth, Height - top);
    }

    internal Rectangle CloseBounds(MainTabPage tab)
    {
        Rectangle bounds = TabBounds(tab);
        int size = Scaled(LogicalCloseSize);
        return bounds.IsEmpty || !ShowsCloseButton(tab)
            ? Rectangle.Empty
            : new Rectangle(bounds.Right - size - Scaled(LogicalCloseMargin), bounds.Top + (bounds.Height - size) / 2,
                            size, size);
    }

    /// <summary>
    /// On a narrow Tab the close button leaves no room for the title, so only the selected one has it.
    /// </summary>
    private bool ShowsCloseButton(MainTabPage tab) =>
        tab is ConnectionTabPage && (tab == SelectedTab || TabWidth >= Scaled(LogicalMinTabWidth) * 3 / 2);

    private void ScrollToSelectedTab() => ScrollTo(_keyboardTab ?? SelectedTab);

    /// <remarks>The connections Tab is always in view, so for that one the row stays where it is.</remarks>
    private void ScrollTo(MainTabPage? tab)
    {
        int visible = Math.Max(1, VisibleCount);
        if (tab is ConnectionTabPage session)
        {
            int index = Math.Max(0, _window?.Pages.IndexOf(session) ?? 0);
            _firstVisible = Math.Clamp(_firstVisible, Math.Max(0, index - visible + 1), index);
        }

        _firstVisible = Math.Clamp(_firstVisible, 0, Math.Max(0, Tabs.Count - visible));
    }

    #endregion

    #region Hit-testing

    internal static bool IsWindowButton(int hit) => Array.IndexOf(s_windowButtons, hit) >= 0;

    /// <summary>What the point, in screen coordinates, is to Windows.</summary>
    internal int HitTest(Point screenPoint)
    {
        Point point = PointToClient(screenPoint);
        if (IsFullScreen || !ClientRectangle.Contains(point))
        {
            return TitleBarNative.HTCLIENT;
        }

        int band = TitleBarNative.FrameHeight(DeviceDpi);
        if (FindForm()?.WindowState == FormWindowState.Normal && point.Y < band)
        {
            return point.X < band ? TitleBarNative.HTTOPLEFT
                : point.X >= Width - band ? TitleBarNative.HTTOPRIGHT
                : TitleBarNative.HTTOP;
        }

        foreach (int button in s_windowButtons)
        {
            if (ButtonBounds(button).Contains(point))
            {
                return button;
            }
        }

        return TabAt(point) != null || IsOnOverflow(point) || _menu?.Bounds.Contains(point) == true
            ? TitleBarNative.HTCLIENT
            : TitleBarNative.HTCAPTION;
    }

    /// <remarks>
    /// Up to the top edge, so that a Tab of a maximised window can be hit by pushing the mouse
    /// against the edge of the screen.
    /// </remarks>
    private MainTabPage? TabAt(Point point) =>
        AllTabs.FirstOrDefault(tab => TabBounds(tab) is { IsEmpty: false } bounds
                                      && point.X >= bounds.Left && point.X < bounds.Right
                                      && point.Y >= 0 && point.Y < bounds.Bottom);

    private bool IsOnOverflow(Point point) =>
        OverflowBounds is { IsEmpty: false } bounds && point.X >= bounds.Left && point.X < bounds.Right;

    protected override void WndProc(ref Message m)
    {
        // Everything but the Tabs belongs to the form's frame. HTTRANSPARENT makes Windows ask
        // the window underneath, which is the form.
        if (m.Msg == TitleBarNative.WM_NCHITTEST)
        {
            int hit = HitTest(TitleBarNative.PointFrom(m.LParam));
            m.Result = hit == TitleBarNative.HTCLIENT ? hit : TitleBarNative.HTTRANSPARENT;
            return;
        }

        base.WndProc(ref m);
    }

    #endregion

    #region Window buttons, driven by the form's non-client messages

    /// <summary>For a mouse that is on the frame, so on no Tab.</summary>
    internal void SetHotButton(int hit)
    {
        SetHotTab(null);
        LightButton(IsWindowButton(hit) ? hit : TitleBarNative.HTNOWHERE);
    }

    /// <summary>
    /// The mouse left the frame. It may be on a Tab by now: Windows can say so after the first move there.
    /// </summary>
    internal void LeaveButtons() => LightButton(TitleBarNative.HTNOWHERE);

    private void LightButton(int button)
    {
        if (_hotButton == button)
        {
            return;
        }

        _hotButton = button;
        _pressedButton = TitleBarNative.HTNOWHERE;
        Invalidate();
    }

    internal void PressButton(int button)
    {
        _pressedButton = button;
        Invalidate();
    }

    /// <returns>True when the button was pressed here too, so the release is a click.</returns>
    internal bool ReleaseButton(int button)
    {
        bool clicked = _pressedButton == button;
        _pressedButton = TitleBarNative.HTNOWHERE;
        Invalidate();
        return clicked;
    }

    #endregion

    #region Mouse

    /// <summary>The Tabs changed under a mouse that did not move.</summary>
    private void RefreshHotTab()
    {
        if (_hotTab != null)
        {
            SetHotTabAt(_mouse);
        }
    }

    private void SetHotTabAt(Point point)
    {
        _mouse = point;
        MainTabPage? tab = TabAt(point);
        SetHotTab(tab, tab != null && CloseBounds(tab).Contains(point));
    }

    private void SetHotTab(MainTabPage? tab, bool onClose = false)
    {
        if (_hotClose != onClose)
        {
            _hotClose = onClose;
            Invalidate();
        }

        if (_hotTab == tab)
        {
            return;
        }

        _hotTab = tab;
        FrmMain.LogActivation("title bar: mouse " + (tab is null ? "off the Tabs" : $"on Tab '{tab.Title}'"));
        _toolTip.SetToolTip(this, ToolTipOf(tab));
        Invalidate();
    }

    internal string ToolTipOf(MainTabPage? tab) => tab switch
    {
        TreeTabPage => Language.strConnectionsTabToolTip,
        ConnectionTabPage session when IsTitleCut(session) =>
            session.Title.Replace("&", "&&", StringComparison.Ordinal),
        _ => ""
    };

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragged != null)
        {
            Drag(_dragged, e.Location);
            return;
        }

        LightButton(TitleBarNative.HTNOWHERE);
        SetHotTabAt(e.Location);
    }

    /// <summary>Puts the dragged Tab where the mouse is; it is only the order that changes.</summary>
    private void Drag(ConnectionTabPage tab, Point point)
    {
        Size threshold = SystemInformation.DragSize;
        if (!_dragging
            && Math.Abs(point.X - _dragStart.X) < threshold.Width
            && Math.Abs(point.Y - _dragStart.Y) < threshold.Height)
        {
            return;
        }

        _dragging = true;
        Cursor = Cursors.SizeWE;
        int position = Math.Clamp((point.X - TabsLeft) / TabWidth, 0, VisibleCount - 1);
        _window?.Pages.MoveTab(tab, Math.Min(_firstVisible + position, Tabs.Count - 1));
    }

    /// <summary>
    /// Scrolls the row and leaves the selected Tab selected, also when that takes it out of view. A
    /// Tab being dragged comes along.
    /// </summary>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        // A touchpad sends many small steps, which only add up to a notch.
        _wheelDelta += e.Delta;
        int notches = _wheelDelta / SystemInformation.MouseWheelScrollDelta;
        _wheelDelta -= notches * SystemInformation.MouseWheelScrollDelta;

        int perNotch = SystemInformation.MouseWheelScrollLines;
        // -1 is the Windows setting for one screen at a time.
        int step = perNotch < 0 ? VisibleCount : perNotch;
        int first = Math.Clamp(_firstVisible - notches * step, 0, Math.Max(0, Tabs.Count - VisibleCount));
        if (first == _firstVisible)
        {
            return;
        }

        _firstVisible = first;
        Invalidate();
        if (_dragged != null)
        {
            Drag(_dragged, e.Location);
        }
        else
        {
            SetHotTabAt(e.Location);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHotTab(null);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        _dragged = null;
        if (_dragging)
        {
            _dragging = false;
            Cursor = Cursors.Default;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        MainTabPage? tab = TabAt(e.Location);
        FrmMain.LogActivation($"title bar: {e.Button} down on "
                              + (tab is null ? "no Tab" : $"Tab '{tab.Title}'") + ", foreground "
                              + FrmMain.DescribeWindow(NativeMethods.GetForegroundWindow()));
        _pressedMiddle = e.Button == MouseButtons.Middle ? tab as ConnectionTabPage : null;
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (tab is null)
        {
            if (IsOnOverflow(e.Location))
            {
                ShowOverflowMenu();
            }

            return;
        }

        if (CloseBounds(tab).Contains(e.Location))
        {
            _pressedClose = tab as ConnectionTabPage;
            return;
        }

        _window?.SelectTab(tab);
        if (tab is not ConnectionTabPage session)
        {
            // The connections Tab stays where it is.
            return;
        }

        // After the selection, which gives a Session the keyboard and may end a capture.
        Capture = true;
        _dragged = session;
        _dragStart = e.Location;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        ConnectionTabPage? pressedClose = _pressedClose;
        bool wasDragging = _dragging;
        ConnectionTabPage? pressedMiddle = _pressedMiddle;
        _pressedClose = null;
        _pressedMiddle = null;
        _dragged = null;
        Capture = false;
        MainTabPage? tab = TabAt(e.Location);
        FrmMain.LogActivation($"title bar: {e.Button} up on "
                              + (tab is null ? "no Tab" : $"Tab '{tab.Title}'") + ", foreground "
                              + FrmMain.DescribeWindow(NativeMethods.GetForegroundWindow()));
        if (_window is null)
        {
            return;
        }

        if (wasDragging)
        {
            _window.FocusInterfaceController();
            return;
        }

        if (e.Button == MouseButtons.Left && pressedClose != null)
        {
            if (pressedClose == tab && CloseBounds(pressedClose).Contains(e.Location))
            {
                _window.CloseConnectionTab(pressedClose);
            }

            // The click may have taken the foreground from a hosted PuTTY, and selected nothing that
            // would give the keyboard back.
            _window.FocusInterfaceController();
            return;
        }

        if (tab is null)
        {
            if (e.Button == MouseButtons.Left && !IsOnOverflow(e.Location))
            {
                _window.FocusInterfaceController();
            }

            return;
        }

        if (tab is not ConnectionTabPage session)
        {
            // The connections Tab cannot be closed and has no menu. The click may still have taken
            // the foreground from a hosted PuTTY.
            _window.FocusInterfaceController();
            return;
        }

        switch (e.Button)
        {
            case MouseButtons.Left:
                if (IsSecondClick(session, e.Location) && Settings.Default.DoubleClickOnTabClosesIt)
                {
                    _window.CloseConnectionTab(session);
                }

                break;
            // Closes the Tab under the mouse, selected or not, without switching to it.
            case MouseButtons.Middle when pressedMiddle == session:
                _window.CloseConnectionTab(session);
                _window.FocusInterfaceController();
                break;
            // Opens the menu of the Tab under the mouse, and leaves the selected one selected.
            case MouseButtons.Right:
                _window.ShowTabMenu(session, this, e.Location);
                break;
        }
    }

    /// <summary>Whether this click makes a double-click with the one before; a third starts over.</summary>
    /// <remarks>
    /// Counted here because Windows does not: the first click gives the Session the keyboard, and
    /// a hosted PuTTY takes the foreground with it, so the second one may be an activating click.
    /// </remarks>
    private bool IsSecondClick(ConnectionTabPage tab, Point location)
    {
        long now = Environment.TickCount64;
        Size area = SystemInformation.DoubleClickSize;
        bool second = tab == _lastClickedTab
                      && now - _lastClickTicks <= SystemInformation.DoubleClickTime
                      && Math.Abs(location.X - _lastClick.X) <= area.Width / 2
                      && Math.Abs(location.Y - _lastClick.Y) <= area.Height / 2;
        _lastClickedTab = second ? null : tab;
        _lastClickTicks = now;
        _lastClick = location;
        return second;
    }

    protected override void OnDragOver(DragEventArgs drgevent)
    {
        base.OnDragOver(drgevent);
        ConnectionWindow.DragConnectionsOver(drgevent);
    }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        _window?.DropConnections(drgevent);
    }

    #endregion

    #region Overflow

    private void ShowOverflowMenu()
    {
        FillOverflowMenu();
        _overflowMenu.Show(this, new Point(OverflowBounds.Left, Height));
    }

    /// <summary>
    /// Every Session Tab, not only the ones that do not fit, so that the list stays in one order. The
    /// connections Tab is always in view and needs no entry.
    /// </summary>
    internal ContextMenuStrip FillOverflowMenu()
    {
        ToolStripItem[] old = [.. _overflowMenu.Items.Cast<ToolStripItem>()];
        _overflowMenu.Items.Clear();
        foreach (ToolStripItem item in old)
        {
            item.Dispose();
        }

        foreach (ConnectionTabPage tab in Tabs)
        {
            var item = new ToolStripMenuItem(tab.Title.Replace("&", "&&", StringComparison.Ordinal))
            {
                Checked = tab == SelectedTab
            };
            item.Click += (_, _) =>
            {
                if (StillOpen(tab) != null)
                {
                    _window?.SelectTab(tab);
                }
            };
            _overflowMenu.Items.Add(item);
        }

        return _overflowMenu;
    }

    #endregion

    #region Keyboard

    /// <summary>The Tab the keys act on while the strip has the keyboard.</summary>
    internal MainTabPage? KeyboardTab => _keyboardTab ?? SelectedTab;

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    /// <remarks>
    /// The arrows only move the focus. Selecting a Tab gives its Session the keyboard, so selecting
    /// on every arrow would leave the strip after the first one.
    /// </remarks>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _window is null || KeyboardTab is not MainTabPage tab)
        {
            return;
        }

        int index = Array.IndexOf(AllTabs, tab);
        // Null for the connections Tab, which can be neither moved nor closed.
        var session = tab as ConnectionTabPage;
        int place = session is null ? -1 : _window.Pages.IndexOf(session);
        e.Handled = true;
        switch (e.KeyData)
        {
            case Keys.Left:
                FocusTab(index - 1);
                break;
            case Keys.Right:
                FocusTab(index + 1);
                break;
            case Keys.Home:
                FocusTab(0);
                break;
            case Keys.End:
                FocusTab(AllTabs.Length - 1);
                break;
            case Keys.Control | Keys.Left when session != null && place > 0:
                _window.Pages.MoveTab(session, place - 1);
                break;
            case Keys.Control | Keys.Right when session != null && place < Tabs.Count - 1:
                _window.Pages.MoveTab(session, place + 1);
                break;
            case Keys.Enter or Keys.Space:
                _window.SelectTab(tab);
                break;
            case var keys when _window.Pages.SelectByKey(keys):
                break;
            case Keys.Delete when session != null:
                _window.CloseConnectionTab(session);
                break;
            case Keys.Apps or (Keys.Shift | Keys.F10) when session != null:
                Rectangle bounds = TabBounds(session);
                _window.ShowTabMenu(session, this, new Point(bounds.Left, bounds.Bottom));
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    private void FocusTab(int index)
    {
        MainTabPage[] all = AllTabs;
        _keyboardIndex = Math.Clamp(index, 0, all.Length - 1);
        _keyboardTab = all[_keyboardIndex];
        ScrollTo(_keyboardTab);
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.Focus, _keyboardIndex);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        _keyboardTab = null;
        ScrollToSelectedTab();
        Invalidate();
    }

    #endregion

    #region Painting

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        Invalidate();
    }

    /// <remarks>
    /// The titles look the same whether or not the window has the foreground. A hosted PuTTY takes
    /// it whenever its Session has the keyboard, and grey titles then looked disabled.
    /// </remarks>
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(RowColour);
        foreach (MainTabPage tab in AllTabs)
        {
            if (!TabBounds(tab).IsEmpty)
            {
                DrawTab(e.Graphics, tab);
            }
        }

        if (Overflows)
        {
            DrawOverflowButton(e.Graphics);
        }

        if (!IsFullScreen)
        {
            foreach (int button in s_windowButtons)
            {
                DrawWindowButton(e.Graphics, button);
            }
        }
    }

    private void DrawTab(Graphics graphics, MainTabPage tab)
    {
        Rectangle bounds = TabBounds(tab);
        bool selected = tab == SelectedTab;
        bool highlight = selected && SystemInformation.HighContrast;
        Color text = highlight ? SystemColors.HighlightText : SystemColors.ControlText;
        if (selected)
        {
            using var back = new SolidBrush(highlight ? SystemColors.Highlight : SystemColors.Control);
            graphics.FillRectangle(back, bounds);
        }
        else if (tab == _hotTab)
        {
            DrawHot(graphics, bounds, SystemColors.ControlDark);
        }

        if (tab is ConnectionTabPage session)
        {
            DrawSessionTab(graphics, session, bounds, text);
        }
        else
        {
            int size = Scaled(LogicalIconSize);
            graphics.DrawIcon(TreeTabIcon(size), Centred(bounds, size));
        }

        if (Focused && ShowFocusCues && tab == KeyboardTab)
        {
            ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(bounds, -2, -2));
        }
    }

    private void DrawSessionTab(Graphics graphics, ConnectionTabPage tab, Rectangle bounds, Color text)
    {
        int iconSize = Scaled(LogicalIconSize);
        if (ConnectionIcon.TabIconFor(tab.IconName, iconSize) is Icon icon)
        {
            graphics.DrawIcon(icon, new Rectangle(bounds.Left + Scaled(LogicalPadding),
                                                  bounds.Top + (bounds.Height - iconSize) / 2, iconSize, iconSize));
        }

        TextRenderer.DrawText(graphics, tab.Title, Font, TitleBounds(tab), text, TitleFlags);

        Rectangle close = CloseBounds(tab);
        if (!close.IsEmpty)
        {
            if (tab == _hotTab && _hotClose)
            {
                DrawCloseHighlight(graphics, close, text);
            }

            DrawCross(graphics, Centred(close, Scaled(LogicalGlyphSize) * 4 / 5), text);
        }
    }

    /// <summary>The application's icon, taken from the file at the size it is drawn at.</summary>
    internal Icon TreeTabIcon(int size)
    {
        if (_treeTabIcon?.Width != size)
        {
            _treeTabIcon?.Dispose();
            _treeTabIcon = new Icon(Resources.App_Icon, size, size);
        }

        return _treeTabIcon;
    }

    /// <remarks>A veil of the text colour, which shows on every colour a Tab can have, light or dark.</remarks>
    private void DrawCloseHighlight(Graphics graphics, Rectangle bounds, Color text)
    {
        System.Drawing.Drawing2D.SmoothingMode before = graphics.SmoothingMode;
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var back = new SolidBrush(Color.FromArgb(0x30, text));
        int corner = Scaled(LogicalPadding);
        graphics.FillRoundedRectangle(back, bounds, new Size(corner, corner));
        graphics.SmoothingMode = before;
    }

    private const TextFormatFlags TitleFlags =
        TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix
        | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

    private Rectangle TitleBounds(ConnectionTabPage tab)
    {
        Rectangle bounds = TabBounds(tab);
        int padding = Scaled(LogicalPadding);
        int left = bounds.Left + padding + Scaled(LogicalIconSize) + padding / 2;
        Rectangle close = CloseBounds(tab);
        int right = close.IsEmpty ? bounds.Right - padding : close.Left - padding / 2;
        return Rectangle.FromLTRB(left, bounds.Top, Math.Max(left, right), bounds.Bottom);
    }

    internal bool IsTitleCut(ConnectionTabPage tab) =>
        TextRenderer.MeasureText(tab.Title, Font, Size.Empty, TitleFlags & ~TextFormatFlags.EndEllipsis).Width
        > TitleBounds(tab).Width;

    private void DrawOverflowButton(Graphics graphics)
    {
        Rectangle glyph = Centred(OverflowBounds, Scaled(LogicalGlyphSize));
        using Pen pen = GlyphPen(SystemColors.ControlText);
        int middle = glyph.Top + glyph.Height / 2;
        int depth = glyph.Width / 4;
        graphics.DrawLines(pen, [
            new Point(glyph.Left, middle - depth),
            new Point(glyph.Left + glyph.Width / 2, middle + depth),
            new Point(glyph.Left + glyph.Width / 2 * 2, middle - depth)]);
    }

    /// <summary>Drawn rather than taken from a symbol font, which differs between Windows 10 and 11.</summary>
    private void DrawWindowButton(Graphics graphics, int button)
    {
        Rectangle bounds = ButtonBounds(button);
        Color colour = SystemColors.ControlText;
        if (_hotButton == button)
        {
            bool close = button == TitleBarNative.HTCLOSE && !SystemInformation.HighContrast;
            DrawHot(graphics, bounds, close ? s_closeHot : HotColour(_pressedButton == button));
            colour = close ? Color.White : colour;
        }

        Rectangle glyph = Centred(bounds, Scaled(LogicalGlyphSize));
        using Pen pen = GlyphPen(colour);
        switch (button)
        {
            case TitleBarNative.HTCLOSE:
                DrawCross(graphics, glyph, colour);
                break;
            case TitleBarNative.HTMINBUTTON:
                int middle = glyph.Top + glyph.Height / 2;
                graphics.DrawLine(pen, glyph.Left, middle, glyph.Right, middle);
                break;
            case TitleBarNative.HTMAXBUTTON when FindForm()?.WindowState == FormWindowState.Maximized:
                int offset = glyph.Width / 5;
                graphics.DrawRectangle(pen, glyph.Left, glyph.Top + offset, glyph.Width - offset,
                                       glyph.Height - offset);
                graphics.DrawLines(pen, [
                    new Point(glyph.Left + offset, glyph.Top + offset),
                    new Point(glyph.Left + offset, glyph.Top),
                    new Point(glyph.Right, glyph.Top),
                    new Point(glyph.Right, glyph.Bottom - offset),
                    new Point(glyph.Right - offset, glyph.Bottom - offset)]);
                break;
            default:
                graphics.DrawRectangle(pen, glyph);
                break;
        }
    }

    /// <remarks>
    /// The dark contrast themes make <c>ControlLight</c> white, and so is their text or nearly so.
    /// </remarks>
    private static Color RowColour =>
        SystemInformation.HighContrast ? SystemColors.Control : SystemColors.ControlLight;

    /// <summary>
    /// What is under the mouse: filled, or framed in a contrast theme, where text and glyphs only
    /// go with the colour they already stand on.
    /// </summary>
    private static void DrawHot(Graphics graphics, Rectangle bounds, Color colour)
    {
        if (SystemInformation.HighContrast)
        {
            ControlPaint.DrawBorder(graphics, bounds,
                                    SystemColors.Highlight, 2, ButtonBorderStyle.Solid,
                                    SystemColors.Highlight, 2, ButtonBorderStyle.Solid,
                                    SystemColors.Highlight, 2, ButtonBorderStyle.Solid,
                                    SystemColors.Highlight, 2, ButtonBorderStyle.Solid);
            return;
        }

        using var back = new SolidBrush(colour);
        graphics.FillRectangle(back, bounds);
    }

    private static Color HotColour(bool pressed) =>
        pressed ? SystemColors.ControlDarkDark : SystemColors.ControlDark;

    private void DrawCross(Graphics graphics, Rectangle glyph, Color colour)
    {
        System.Drawing.Drawing2D.SmoothingMode before = graphics.SmoothingMode;
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using Pen pen = GlyphPen(colour);
        graphics.DrawLine(pen, glyph.Left, glyph.Top, glyph.Right, glyph.Bottom);
        graphics.DrawLine(pen, glyph.Left, glyph.Bottom, glyph.Right, glyph.Top);
        graphics.SmoothingMode = before;
    }

    private Pen GlyphPen(Color colour) => new(colour, Math.Max(1, DeviceDpi / DpiScaling.DefaultDpi));

    private static Rectangle Centred(Rectangle within, int size) =>
        new(within.Left + (within.Width - size) / 2, within.Top + (within.Height - size) / 2, size, size);

    #endregion

    /// <summary>Draws the menu's button as if it were one of the window buttons.</summary>
    /// <remarks>Everything else is the system renderer's, which is the one with a dark variant (ADR-0009).</remarks>
    private sealed class MenuRenderer : ToolStripSystemRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is MenuStrip)
            {
                e.Graphics.Clear(RowColour);
            }
            else
            {
                base.OnRenderToolStripBackground(e);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.ToolStrip is not MenuStrip)
            {
                base.OnRenderMenuItemBackground(e);
            }
            else if (e.Item.Selected || e.Item.Pressed)
            {
                DrawHot(e.Graphics, new Rectangle(Point.Empty, e.Item.Size), HotColour(e.Item.Pressed));
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is not MenuStrip)
            {
                base.OnRenderToolStripBorder(e);
            }
        }
    }

    #region Accessibility

    protected override AccessibleObject CreateAccessibilityInstance() => new StripAccessibleObject(this);

    private string ButtonName(int button) => button switch
    {
        TitleBarNative.HTMINBUTTON => Language.strMinimizeWindow,
        TitleBarNative.HTMAXBUTTON => FindForm()?.WindowState == FormWindowState.Maximized
            ? Language.strRestoreWindow
            : Language.strMaximizeWindow,
        _ => Language.strButtonClose
    };

    /// <summary>The Tabs, then the overflow button if there is one, then the menu, then the window buttons.</summary>
    private sealed class StripAccessibleObject(TitleBarStrip strip) : ControlAccessibleObject(strip)
    {
        public override AccessibleRole Role => AccessibleRole.PageTabList;

        public override int GetChildCount() => Children().Count;

        public override AccessibleObject? GetChild(int index)
        {
            List<AccessibleObject> children = Children();
            return index >= 0 && index < children.Count ? children[index] : null;
        }

        public override AccessibleObject? GetSelected() =>
            strip.SelectedTab is MainTabPage tab ? new TabAccessibleObject(strip, tab) : null;

        public override AccessibleObject? GetFocused() =>
            strip.Focused && strip.KeyboardTab is MainTabPage tab ? new TabAccessibleObject(strip, tab) : null;

        private List<AccessibleObject> Children()
        {
            List<AccessibleObject> children = [.. strip.AllTabs.Select(tab => new TabAccessibleObject(strip, tab))];
            if (strip.Overflows)
            {
                children.Add(new ButtonAccessibleObject(strip, () => Language.strAllTabs, () => strip.OverflowBounds,
                                                        strip.ShowOverflowMenu));
            }

            if (strip._menu != null)
            {
                children.Add(strip._menu.AccessibilityObject);
            }

            if (!strip.IsFullScreen)
            {
                children.AddRange(s_windowButtons.Select(button => new ButtonAccessibleObject(
                    strip, () => strip.ButtonName(button), () => strip.ButtonBounds(button),
                    () => strip.Frame?.RunButton(button))));
            }

            return children;
        }
    }

    private sealed class TabAccessibleObject(TitleBarStrip strip, MainTabPage tab) : AccessibleObject
    {
        public override AccessibleObject Parent => strip.AccessibilityObject;

        public override AccessibleRole Role => AccessibleRole.PageTab;

        public override string Name => tab.Title;

        public override Rectangle Bounds => strip.RectangleToScreen(strip.TabBounds(tab));

        public override string DefaultAction => Language.strSwitchToTab;

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates state = AccessibleStates.Selectable | AccessibleStates.Focusable;
                state |= tab == strip.SelectedTab ? AccessibleStates.Selected : AccessibleStates.None;
                state |= strip.Focused && tab == strip.KeyboardTab ? AccessibleStates.Focused : AccessibleStates.None;
                state |= strip.TabBounds(tab).IsEmpty ? AccessibleStates.Offscreen : AccessibleStates.None;
                return state;
            }
        }

        public override void DoDefaultAction()
        {
            if (strip.StillOpen(tab) != null)
            {
                strip._window?.SelectTab(tab);
            }
        }

        public override void Select(AccessibleSelection flags)
        {
            if (flags.HasFlag(AccessibleSelection.TakeSelection))
            {
                DoDefaultAction();
            }
        }
    }

    private sealed class ButtonAccessibleObject(TitleBarStrip strip, Func<string> name, Func<Rectangle> bounds,
                                                Action click) : AccessibleObject
    {
        public override AccessibleObject Parent => strip.AccessibilityObject;

        public override AccessibleRole Role => AccessibleRole.PushButton;

        public override string Name => name();

        public override Rectangle Bounds => strip.RectangleToScreen(bounds());

        public override string DefaultAction => name();

        public override void DoDefaultAction() => click();
    }

    #endregion
}
