using System.ComponentModel;

using mRemoteUG.App;
using mRemoteUG.UI.Window;

namespace mRemoteUG.UI.Layout;

/// <summary>
/// The pages of the Tabs, one of them showing. It draws no Tabs: the title bar does, and
/// follows the two events here.
/// </summary>
/// <remarks>
/// <see cref="Tabs"/> are the Tabs with a Session. The connections Tab, <see cref="TreeTab"/>, comes
/// before them and is not among them, so whoever goes through the Sessions does not meet it (ADR-0067).
/// <para>
/// Not a <see cref="TabControl"/>, whose row of Tabs cannot be left out (#504). A page is shown and
/// hidden the way that control did it: the new one gets its bounds, then is shown, and only then is
/// the old one hidden. No page is ever given another parent while it is open, so the control of a
/// live Session keeps its window (ADR-0005).
/// </para>
/// <para>
/// Both events are raised once the list, the selection and the visible page agree, so a handler
/// may pump messages.
/// </para>
/// </remarks>
public class SessionPages : Panel
{
    private readonly List<ConnectionTabPage> _tabs = [];
    private MainTabPage? _selectedPage;

    /// <summary>A Tab was added, removed, moved, or has another title.</summary>
    public event EventHandler? TabsChanged;

    /// <summary>Another Tab is selected, or none is any more.</summary>
    public event EventHandler? SelectedTabChanged;

    /// <summary>The Tabs with a Session, in the order they are shown.</summary>
    public IReadOnlyList<ConnectionTabPage> Tabs => _tabs;

    /// <summary>The connections Tab, which is always the first; null until it is added.</summary>
    public TreeTabPage? TreeTab { get; private set; }

    /// <summary>Every Tab in the order shown: the connections Tab and then the Sessions'.</summary>
    public IReadOnlyList<MainTabPage> AllTabs => TreeTab is null ? _tabs : [TreeTab, .. _tabs];

    /// <summary>The Session Tab whose page is showing; null while it is the connections Tab's.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ConnectionTabPage? SelectedTab
    {
        get => _selectedPage as ConnectionTabPage;
        set => SelectedPage = value;
    }

    /// <summary>The Tab whose page is showing, whichever kind it is; null only while there are none.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MainTabPage? SelectedPage
    {
        get => _selectedPage;
        set
        {
            // A Tab is always showing, so null and a Tab that has closed are ignored.
            if (value is null || value == _selectedPage || !AllTabs.Contains(value))
            {
                return;
            }

            ShowPage(value);
            SelectedTabChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Adds the connections Tab with its two Tool Windows. Call once; nothing removes it.</summary>
    public TreeTabPage AddTreeTab(BaseWindow tree, BaseWindow config)
    {
        if (TreeTab != null)
        {
            throw new InvalidOperationException("The connections Tab is there already.");
        }

        var page = new TreeTabPage();
        TreeTab = page;
        AddPage(page);
        page.Host(tree, config);
        return page;
    }

    public int IndexOf(ConnectionTabPage tab) => _tabs.IndexOf(tab);

    public void Add(ConnectionTabPage tab) => Insert(_tabs.Count, tab);

    /// <summary>Adds a Tab. The first one is selected; a later one only when asked to.</summary>
    public void Insert(int index, ConnectionTabPage tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (_tabs.Contains(tab))
        {
            throw new ArgumentException("The Tab is open already.", nameof(tab));
        }

        _tabs.Insert(index, tab);
        AddPage(tab);
    }

    private void AddPage(MainTabPage tab)
    {
        tab.Visible = false;
        tab.Dock = DockStyle.Fill;
        tab.TitleChanged += Tab_TitleChanged;
        Controls.Add(tab);

        bool first = _selectedPage is null;
        if (first)
        {
            ShowPage(tab);
        }

        TabsChanged?.Invoke(this, EventArgs.Empty);
        if (first)
        {
            SelectedTabChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Takes a Tab out, without disposing its page. If it was selected, the Tab to its right is
    /// selected next, or the one to its left if it was the last. The connections Tab is selected only
    /// when no Session is left.
    /// </summary>
    public void Remove(ConnectionTabPage tab)
    {
        // OnControlRemoved does the rest, so that a page that is disposed goes the same way.
        if (_tabs.Contains(tab))
        {
            Controls.Remove(tab);
        }
    }

    /// <summary>Changes the order only: neither the page nor the selection is touched.</summary>
    public void MoveTab(ConnectionTabPage tab, int index)
    {
        int from = _tabs.IndexOf(tab);
        if (from < 0 || from == index)
        {
            return;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _tabs.Count);
        _tabs.RemoveAt(from);
        _tabs.Insert(index, tab);
        TabsChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnControlRemoved(ControlEventArgs e)
    {
        base.OnControlRemoved(e);
        if (e.Control is not ConnectionTabPage tab || !_tabs.Contains(tab))
        {
            return;
        }

        int index = _tabs.IndexOf(tab);
        _tabs.RemoveAt(index);
        tab.TitleChanged -= Tab_TitleChanged;

        // Disposing removes the pages one by one, and none of them is to be shown for that.
        if (Disposing || IsDisposed)
        {
            _selectedPage = null;
            return;
        }

        bool wasSelected = tab == _selectedPage;
        if (wasSelected)
        {
            _selectedPage = null;
            if ((_tabs.Count > 0 ? _tabs[Math.Min(index, _tabs.Count - 1)] : (MainTabPage?)TreeTab) is { } next)
            {
                ShowPage(next);
            }
        }

        TabsChanged?.Invoke(this, EventArgs.Empty);
        if (wasSelected)
        {
            SelectedTabChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Shows a page behind the selected one, where nobody sees it, until <see cref="HideBehind"/>.
    /// </summary>
    /// <remarks>
    /// For a Session that opens in the background. A page that is not shown has neither its final size
    /// nor window handles for what is put on it, and an RDP control needs both before it connects.
    /// </remarks>
    internal void ShowBehind(ConnectionTabPage tab)
    {
        if (tab == _selectedPage || !_tabs.Contains(tab))
        {
            return;
        }

        tab.SendToBack();
        tab.Bounds = DisplayRectangle;
        tab.Visible = true;
    }

    /// <summary>Hides a page shown behind the selected one, unless it has been selected or closed since.</summary>
    internal void HideBehind(ConnectionTabPage tab)
    {
        if (tab != _selectedPage && _tabs.Contains(tab))
        {
            tab.Hide();
        }
    }

    private void ShowPage(MainTabPage tab)
    {
        MainTabPage? previous = _selectedPage;
        _selectedPage = tab;

        // A hidden page is left out of the layout, so it still has the size it was hidden with.
        tab.Bounds = DisplayRectangle;
        tab.Visible = true;
        tab.BringToFront();
        if (previous?.ContainsFocus == true)
        {
            // Windows leaves the keyboard on a window that is hidden, and a tree nobody sees would
            // still take the Delete key. Whoever selected the page may move it on from here.
            tab.Focus();
        }

        previous?.Hide();
    }

    private void Tab_TitleChanged(object? sender, EventArgs e) => TabsChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Ctrl+Tab and Ctrl+Page Down select the next Tab, with Shift or Page Up the one before.</summary>
    /// <returns>False when the keys are none of these.</returns>
    internal bool SelectByKey(Keys keyData)
    {
        int step = keyData switch
        {
            Keys.Control | Keys.Tab or Keys.Control | Keys.PageDown => 1,
            Keys.Control | Keys.Shift | Keys.Tab or Keys.Control | Keys.PageUp => -1,
            _ => 0
        };
        if (step == 0 || _selectedPage is null)
        {
            return false;
        }

        MainTabPage[] all = [.. AllTabs];

        SelectedPage = all[(Array.IndexOf(all, _selectedPage) + step + all.Length) % all.Length];
        return true;
    }

    /// <remarks>
    /// The way a <see cref="TabControl"/> hears the keys of a control in one of its pages. Not
    /// <c>ProcessCmdKey</c>: that is asked first, and would take the keys from an RDP Session.
    /// </remarks>
    protected override bool ProcessKeyPreview(ref Message m) =>
        (m.Msg == NativeMethods.WM_KEYDOWN && SelectByKey((Keys)(int)m.WParam | ModifierKeys))
        || base.ProcessKeyPreview(ref m);
}
