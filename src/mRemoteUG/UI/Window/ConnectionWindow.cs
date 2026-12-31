using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;

using mRemoteUG.App;
using mRemoteUG.App.Info;
using mRemoteUG.Config;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Container;
using mRemoteUG.Messages;
using mRemoteUG.Tree;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.Forms.Input;
using mRemoteUG.UI.Layout;
using mRemoteUG.UI.TaskDialog;

using Message = System.Windows.Forms.Message;

namespace mRemoteUG.UI.Window;

public partial class ConnectionWindow : BaseWindow
{
    // Assigned by InitializeComponent in ConnectionWindow.Designer.cs, which the constructor runs
    // first; the designer file cannot say so with [MemberNotNull].
    /// <summary>The open Tabs. The title bar shows them and reports what is clicked back to here.</summary>
    public SessionPages Pages { get; private set; } = null!;
    private readonly ConnectionInitiator _connectionInitiator = new ConnectionInitiator();

    /// <summary>
    /// The Session Tab a new one goes to the right of: the last one that was selected or opened. The
    /// selected Tab does not say it, because opening from the tree starts from the connections Tab.
    /// </summary>
    private ConnectionTabPage? _lastSessionTab;

    #region Public Methods
    public ConnectionWindow()
    {
        InitializeComponent();
        AskToClose = AskToCloseInADialog;
        SetEventHandlers();
    }

    private void SetEventHandlers()
    {
        SetFormEventHandlers();
        SetPagesEventHandlers();
        SetContextMenuEventHandlers();
    }

    private void SetFormEventHandlers()
    {
        Load += Connection_Load;
        FormClosing += Connection_FormClosing;
        FormClosed += Connection_FormClosed;

        // This window is hosted in the main window, so its resize notifications come from there.
        FrmMain.Default.ResizeBegin += Connection_ResizeBegin;
        FrmMain.Default.ResizeEnd += Connection_ResizeEnd;

        // A window disposed without being closed, as in the tests, has to let go of the main
        // window as well. A second unsubscribe after FormClosed does nothing.
        Disposed += (_, _) => UnsubscribeFromMainWindow();
    }

    private void Connection_FormClosed(object? sender, FormClosedEventArgs e)
    {
        UnsubscribeFromMainWindow();
    }

    private void UnsubscribeFromMainWindow()
    {
        FrmMain.Default.ResizeBegin -= Connection_ResizeBegin;
        FrmMain.Default.ResizeEnd -= Connection_ResizeEnd;
    }

    private void SetPagesEventHandlers()
    {
        Pages.SelectedTabChanged += Pages_SelectedTabChanged;
    }

    private void SetContextMenuEventHandlers()
    {
        cmenTabFullscreen.Click += (sender, args) => ToggleFullscreen();
        cmenTabSmartSize.Click += (sender, args) => ToggleSmartSize();
        cmenTabRenameTab.Click += (sender, args) => RenameTab();
        cmenTabDuplicateTab.Click += (sender, args) => DuplicateTab();
        cmenTabReconnect.Click += (sender, args) => Reconnect();
        cmenTabDisconnect.Click += (sender, args) => CloseTabMenu();
        cmenTabCloseOtherTabs.Click += (sender, args) => CloseOtherTabs();

        cmenTabPuttySettings.Click += (sender, args) => ShowPuttySettingsDialog();

        // The items are shown or hidden for the right-clicked Tab before the menu opens
        // (PrepareTabMenu), so the separators are settled as it opens.
        ToolStripItems.HideRedundantSeparatorsOnOpening(cmenTab);
    }

    /// <summary>Adds a Tab for a Session of this Connection and selects it, unless it is for the background.</summary>
    public ConnectionTabPage? AddConnectionTab(ConnectionInfo connectionInfo, bool inBackground = false)
    {
        try
        {
            string title = "";
            if (Settings.Default.ShowProtocolOnTabs)
            {
                title = connectionInfo.Protocol + @": ";
            }

            title += connectionInfo.Name;

            if (Settings.Default.ShowLogonInfoOnTabs)
            {
                title += @" (";
                if (connectionInfo.Domain != "")
                {
                    title += connectionInfo.Domain;
                }

                if (connectionInfo.Username != "")
                {
                    if (connectionInfo.Domain != "")
                    {
                        title += @"\";
                    }

                    title += connectionInfo.Username;
                }

                title += @")";
            }

            var nTab = new ConnectionTabPage { Title = title, IconName = connectionInfo.Icon };
            int last = Settings.Default.OpenTabsRightOfSelected && _lastSessionTab != null
                ? Pages.IndexOf(_lastSessionTab)
                : -1;
            Pages.Insert(last >= 0 ? last + 1 : Pages.Tabs.Count, nTab);
            if (inBackground)
            {
                Pages.ShowBehind(nTab);
            }
            else
            {
                Pages.SelectedTab = nTab;
            }

            _lastSessionTab = nTab;

            return nTab;
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("AddConnectionTab (UI.Window.ConnectionWindow) failed", ex);
        }

        return null;
    }

    /// <summary>
    /// The Session of this Tab has started in the background: hides its page, and takes the keyboard
    /// back if the Session took it.
    /// </summary>
    internal void FinishBackgroundOpen(ConnectionTabPage tab, ProtocolBase protocol)
    {
        nint foreground = NativeMethods.GetForegroundWindow();
        // PuTTY starts as a program of its own, whose window Windows brings to the front. Not when
        // the user has gone to another program meanwhile. Before the page is hidden, or Windows
        // picks the next window to come to the front itself.
        if (tab != Pages.SelectedPage && protocol is PuttyBase { PuttyHandle: not 0 } putty
            && (foreground == putty.PuttyHandle || foreground == TopLevelControl?.Handle))
        {
            NativeMethods.SetForegroundWindow(Handle);
            FocusInterfaceController();
        }

        Pages.HideBehind(tab);
    }

    public void UpdateSelectedConnection()
    {
        FrmMain.Default.SelectedConnection = (Pages.SelectedTab?.Tag as InterfaceControl)?.Info;
    }
    #endregion

    #region Form
    private void Connection_Load(object? sender, EventArgs e)
    {
        ApplyLanguage();
    }


    private void ApplyLanguage()
    {
        // Not drawn, but it is what a screen reader has for the window.
        Text = Language.strConnections;
        cmenTabFullscreen.Text = Language.strMenuFullScreenRDP;
        cmenTabSmartSize.Text = Language.strMenuSmartSize;
        cmenTabRenameTab.Text = Language.strMenuRenameTab;
        cmenTabDuplicateTab.Text = Language.strMenuDuplicateTab;
        cmenTabReconnect.Text = Language.strMenuReconnect;
        cmenTabDisconnect.Text = Language.strMenuDisconnect;
        cmenTabCloseOtherTabs.Text = Language.strMenuCloseOtherTabs;
        cmenTabPuttySettings.Text = Language.strPuttySettings;
    }

    private void Connection_FormClosing(object? sender, FormClosingEventArgs e)
    {
        CloseSessions();
    }

    /// <summary>Ends every Session and leaves the window open.</summary>
    /// <remarks>
    /// The main window calls this on the way out, rather than closing this window: another program
    /// can still cancel a Windows shutdown, and the main window then stays open and needs this one
    /// for the next Session (ADR-0061).
    /// </remarks>
    internal void CloseSessions()
    {
        try
        {
            // Snapshot: Protocol.Close() now completes synchronously when called on the UI
            // thread, and it removes the Tab.
            ConnectionTabPage[] tabs = [.. Pages.Tabs];
            var stopwatch = Stopwatch.StartNew();
            Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg,
                $"Close: closing {tabs.Length} tab(s)");

            foreach (InterfaceControl interfaceControl in tabs.Select(tab => tab.Tag).OfType<InterfaceControl>())
            {
                interfaceControl.Protocol.Close();
            }

            // Teardowns triggered by a disconnect wait for an idle turn, and on the way out no
            // idle turn is coming. Anything still queued runs now or never.
            Connection.Protocol.ProtocolBase.DrainQueuedTeardownsNow();

            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg,
                $"Close: finished {tabs.Length} tab(s) in {stopwatch.ElapsedMilliseconds} ms");
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("UI.Window.Connection.CloseSessions() failed", ex);
        }
    }

    public new event EventHandler? ResizeBegin;
    private void Connection_ResizeBegin(object? sender, EventArgs e)
    {
        ResizeBegin?.Invoke(this, e);
    }

    public new event EventHandler? ResizeEnd;
    private void Connection_ResizeEnd(object? sender, EventArgs e)
    {
        ResizeEnd?.Invoke(sender, e);
    }
    #endregion

    #region Tabs of the title bar
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal void CloseConnectionTab(ConnectionTabPage? tabToClose)
    {
        try
        {
            if (tabToClose == null)
            {
                return;
            }

            if (!MayClose(
                    openTabs: 1,
                    string.Format(
                        CultureInfo.CurrentCulture,
                        Language.strConfirmCloseConnectionMainInstruction,
                        tabToClose.Title)))
            {
                return;
            }

            CloseWithoutAsking(tabToClose);
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("UI.Window.Connection.CloseConnectionTab() failed", ex);
        }

        UpdateSelectedConnection();
    }

    /// <summary>Puts a yes/no question to the user; the tests answer it without a dialog.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, bool> AskToClose { get; set; }

    /// <summary>
    /// Whether <paramref name="openTabs"/> Tabs may be closed: asks <paramref name="question"/> if
    /// the "confirm closing connections" setting says so.
    /// </summary>
    private bool MayClose(int openTabs, string question)
    {
        return !ConfirmClosePolicy.ShouldConfirmClose(
                   (ConfirmCloseMode)Settings.Default.ConfirmCloseConnection, openTabs, CloseScope.Tab)
               || AskToClose(question);
    }

    private bool AskToCloseInADialog(string question)
    {
        DialogResult result = CTaskDialog.MessageBox(
            this,
            GeneralAppInfo.ProductName,
            question,
            "",
            "",
            "",
            Language.strCheckboxDoNotShowThisMessageAgain,
            ETaskDialogButtons.YesNo,
            ESysIcons.Question,
            ESysIcons.Question);
        if (CTaskDialog.VerificationChecked)
        {
            Settings.Default.ConfirmCloseConnection = (int)ConfirmClosePolicy.Relaxed(
                (ConfirmCloseMode)Settings.Default.ConfirmCloseConnection);
        }

        return result != DialogResult.No;
    }

    private void CloseWithoutAsking(ConnectionTabPage tab)
    {
        if (tab.Tag is InterfaceControl interfaceControl)
        {
            interfaceControl.Protocol.Close();
        }
        else
        {
            CloseTab(tab);
        }
    }

    #region Drag and Drop
    internal void DropConnections(DragEventArgs e)
    {
        if (!ConnectionInfoDataObject.TryGetConnections(e.Data, out IList<ConnectionInfo>? modelObjects))
        {
            return;
        }

        using IDisposable oneBox = Runtime.MessageCollector.HoldMessageBoxes();
        foreach (ConnectionInfo model in modelObjects)
        {
            var modelAsContainer = model as ContainerInfo;
            var modelAsConnection = model as ConnectionInfo;
            if (modelAsContainer != null)
            {
                _connectionInitiator.OpenConnection(modelAsContainer);
            }
            else if (modelAsConnection != null)
            {
                _connectionInitiator.OpenConnection(modelAsConnection);
            }
        }
    }

    internal static void DragConnectionsOver(DragEventArgs e)
    {
        e.Effect = DragDropEffects.None;
        if (!ConnectionInfoDataObject.TryGetConnections(e.Data, out IList<ConnectionInfo>? modelObjects))
        {
            return;
        }

        if (!modelObjects.OfType<ConnectionInfo>().Any())
        {
            return;
        }

        e.Effect = DragDropEffects.Move;
    }
    #endregion

    #endregion

    #region Tab Menu
    /// <summary>
    /// The Tab the Tab menu was last opened on, which its item states and every item on it
    /// refer to. Not necessarily the selected Tab: a right-click leaves an inactive Tab inactive.
    /// </summary>
    /// <remarks>
    /// Set on every right-click that opens the menu, and cleared when that Tab is closed rather
    /// than when the menu closes, so the item handlers do not depend on whether the menu's
    /// <c>Closed</c> event comes before or after their <c>Click</c>.
    /// </remarks>
    internal ConnectionTabPage? MenuTargetTab { get; private set; }

    private InterfaceControl? MenuTargetControl => MenuTargetTab?.Tag as InterfaceControl;

    /// <summary>
    /// Makes the menu's target the active Tab, for an item that needs its session in front.
    /// </summary>
    private InterfaceControl? BringMenuTargetToFront()
    {
        Pages.SelectedTab = MenuTargetTab;
        return MenuTargetControl;
    }

    // Switches to the target first: PuTTY's own settings dialog is posted to a PuTTY window that
    // is hidden with its Tab, and SetForegroundWindow on it is unmeasured there.
    private void ShowPuttySettingsDialog()
    {
        try
        {
            InterfaceControl? interfaceControl = BringMenuTargetToFront();
            var puttyBase = interfaceControl?.Protocol as PuttyBase;
            puttyBase?.ShowSettingsDialog();
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(
                "ShowPuttySettingsDialog (UI.Window.ConnectionWindow) failed",
                ex);
        }
    }

    /// <summary>
    /// Makes <paramref name="tab"/> the Tab menu's target and shows the items that fit it.
    /// </summary>
    /// <remarks>
    /// The menu acts on the Tab it was opened on, which stays inactive if it was: the selection,
    /// the focus and the selected connection are left alone.
    /// </remarks>
    internal void PrepareTabMenu(ConnectionTabPage tab)
    {
        MenuTargetTab = tab;
        cmenTabCloseOtherTabs.Enabled = Pages.Tabs.Count > 1;
        ShowHideMenuButtons();
    }

    /// <summary>Opens the Tab menu for a right-clicked Tab, which need not be the selected one.</summary>
    internal void ShowTabMenu(ConnectionTabPage tab, Control owner, Point location)
    {
        if (tab.Tag == null)
        {
            return;
        }

        PrepareTabMenu(tab);
        // A menu closes on a click elsewhere only while its program has the foreground.
        NativeMethods.SetForegroundWindow(Handle);
        cmenTab.Show(owner, location);
    }

    private void ShowHideMenuButtons()
    {
        try
        {
            InterfaceControl? interfaceControl = MenuTargetControl;
            if (interfaceControl == null)
            {
                return;
            }

            var rdp = interfaceControl.Protocol as RdpProtocol;
            if (rdp != null)
            {
                cmenTabFullscreen.Visible = true;
                cmenTabFullscreen.Checked = rdp.Fullscreen;
                cmenTabSmartSize.Visible = true;
                cmenTabSmartSize.Checked = rdp.SmartSize;
            }
            else
            {
                cmenTabFullscreen.Visible = false;
                cmenTabSmartSize.Visible = false;
            }

            cmenTabPuttySettings.Visible = interfaceControl.Protocol is PuttyBase;
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("ShowHideMenuButtons (UI.Window.ConnectionWindow) failed", ex);
        }
    }
    #endregion

    #region Tab Actions
    // Smart Size and Full Screen switch to the target first: both change the mstscax control's
    // display, and what it does with that while its Tab is hidden is unmeasured. Full Screen
    // also takes over the screen, which a user expects to show the Tab they chose.
    private void ToggleSmartSize()
    {
        try
        {
            if (BringMenuTargetToFront() is not InterfaceControl interfaceControl)
            {
                return;
            }

            var protocol = interfaceControl.Protocol as RdpProtocol;
            protocol?.ToggleSmartSize();
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("ToggleSmartSize (UI.Window.ConnectionWindow) failed", ex);
        }
    }

    private void ToggleFullscreen()
    {
        try
        {
            var rdp = BringMenuTargetToFront()?.Protocol as RdpProtocol;
            rdp?.ToggleFullscreen();
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("ToggleFullscreen (UI.Window.ConnectionWindow) failed", ex);
        }
    }

    // Disconnect, Duplicate, Reconnect and Rename act on the target where it is. Closing an
    // inactive Tab's session is what middle-click already does; Duplicate and Reconnect open a
    // new Session, which becomes the active Tab as every newly opened Session does.
    private void CloseTabMenu()
    {
        try
        {
            MenuTargetControl?.Protocol.Close();
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("CloseTabMenu (UI.Window.ConnectionWindow) failed", ex);
        }
    }

    private void CloseOtherTabs()
    {
        ConnectionTabPage? tabToKeep = MenuTargetTab;
        if (tabToKeep == null)
        {
            return;
        }

        // The Tabs there are now: one that opens while the question is on screen is not part of it.
        ConnectionTabPage[] others = [.. Pages.Tabs.Where(tab => tab != tabToKeep)];
        if (others.Length == 0 || !MayClose(others.Length, Language.strConfirmCloseOtherTabsMainInstruction))
        {
            return;
        }

        // Its Session can drop while the question is on screen. "All but this one" then no longer
        // means what was asked, so nothing is closed.
        if (!Pages.Tabs.Contains(tabToKeep))
        {
            return;
        }

        // First, so that closing the selected Tab does not show the others one after another.
        SelectTab(tabToKeep);
        foreach (ConnectionTabPage tab in others.Where(tab => !tab.IsDisposed))
        {
            try
            {
                CloseWithoutAsking(tab);
            }
            catch (Exception ex)
            {
                // The remaining ones are still to be closed.
                Runtime.MessageCollector.AddExceptionMessage(
                    "CloseOtherTabs (UI.Window.ConnectionWindow) failed", ex);
            }
        }
    }

    private void DuplicateTab()
    {
        try
        {
            InterfaceControl? interfaceControl = MenuTargetControl;
            if (interfaceControl == null)
            {
                return;
            }

            _connectionInitiator.OpenConnection(interfaceControl.Info, ConnectionInfo.Force.DoNotJump);
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("DuplicateTab (UI.Window.ConnectionWindow) failed", ex);
        }
    }

    private void Reconnect()
    {
        try
        {
            InterfaceControl? interfaceControl = MenuTargetControl;
            if (interfaceControl == null)
            {
                return;
            }

            interfaceControl.Protocol.Close();
            _connectionInitiator.OpenConnection(interfaceControl.Info, ConnectionInfo.Force.DoNotJump);
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("Reconnect (UI.Window.ConnectionWindow) failed", ex);
        }
    }

    private void RenameTab()
    {
        try
        {
            // Held in a local: the target's session can still drop while the dialog is open,
            // which closes the Tab and clears MenuTargetTab.
            ConnectionTabPage? targetTab = MenuTargetTab;
            if (targetTab == null)
            {
                return;
            }

            string newTitle = targetTab.Title;
            if (InputDialog.InputBox(Language.strNewTitle, Language.strNewTitle + ":", ref newTitle) == DialogResult.OK
                && !string.IsNullOrEmpty(newTitle)
                && !targetTab.IsDisposed)
            {
                targetTab.Title = newTitle;
            }
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("RenameTab (UI.Window.ConnectionWindow) failed", ex);
        }
    }

    #endregion

    #region Protocols
    public void OnProtocolClosed(object sender)
    {
        var protocolBase = sender as ProtocolBase;
        var tabPage = protocolBase?.InterfaceControl?.Parent as ConnectionTabPage;
        if (tabPage != null)
        {
            CloseTab(tabPage);
        }
    }
    #endregion

    #region Tabs
    private delegate void CloseTabDelegate(ConnectionTabPage tabToBeClosed, int retriesLeft);

    private void CloseTab(ConnectionTabPage tabToBeClosed)
    {
        CloseTab(tabToBeClosed, 1);
    }

    // retriesLeft bounds the COMException retry. The RDP ActiveX can briefly leave the tab
    // control in a state where Remove() throws; retrying once clears it. Retrying forever
    // (as this used to) turns that into an uncatchable StackOverflowException.
    private void CloseTab(ConnectionTabPage tabToBeClosed, int retriesLeft)
    {
        if (tabToBeClosed.Disposing || tabToBeClosed.IsDisposed)
        {
            return;
        }

        if (Pages.InvokeRequired)
        {
            CloseTabDelegate s = CloseTab;

            try
            {
                Pages.Invoke(s, tabToBeClosed, retriesLeft);
            }
            catch (COMException ex)
            {
                if (retriesLeft > 0)
                {
                    CloseTab(tabToBeClosed, retriesLeft - 1);
                }
                else
                {
                    Runtime.MessageCollector.AddExceptionMessage("Couldn't close tab - out of COM retries", ex);
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage("Couldn't close tab", ex);
            }
        }
        else
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                Pages.Remove(tabToBeClosed);
                // Remove does not dispose: WinForms reparents the page's live window handle to
                // the thread's parking window, where it waits for a finalizer. One window handle
                // per Session closed, for the life of the process.
                //
                // What makes this safe is stage 3 of the teardown, not stage 5. The hosted control
                // has already left the page by the time the Closed event brings us here - disposed
                // if its session was down, moved to the holding form if it was parked - so the
                // cascade below reaches only the InterfaceControl, which stage 5 then disposes
                // again harmlessly. Disposing the page while an ActiveX control was still inside it
                // is the ordering ADR-0005 exists to avoid.
                tabToBeClosed.Dispose();
                if (MenuTargetTab == tabToBeClosed)
                {
                    MenuTargetTab = null;
                }

                if (_lastSessionTab == tabToBeClosed)
                {
                    _lastSessionTab = null;
                }

                Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg,
                    $"Close timing: tab page removed and disposed in {stopwatch.ElapsedMilliseconds} ms");
            }
            catch (COMException ex)
            {
                if (retriesLeft > 0)
                {
                    CloseTab(tabToBeClosed, retriesLeft - 1);
                }
                else
                {
                    Runtime.MessageCollector.AddExceptionMessage("Couldn't close tab - out of COM retries", ex);
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage("Couldn't close tab", ex);
            }
        }
    }

    private void Pages_SelectedTabChanged(object? sender, EventArgs e)
    {
        _lastSessionTab = Pages.SelectedTab ?? _lastSessionTab;
        UpdateSelectedConnection();
        FocusInterfaceController();
    }

    /// <summary>Selects a Tab that was clicked, and gives what is on it the keyboard either way.</summary>
    internal void SelectTab(MainTabPage tab)
    {
        if (Pages.SelectedPage == tab)
        {
            FocusInterfaceController();
        }
        else
        {
            Pages.SelectedPage = tab;
        }
    }

    /// <summary>
    /// Shows the connections Tab with the keyboard in the tree, or in the config grid when the tree
    /// has it already: Ctrl+Alt+C.
    /// </summary>
    internal void FocusTreeOrConfig()
    {
        if (Pages.TreeTab is not TreeTabPage treeTab)
        {
            return;
        }

        bool treeHasIt = Pages.SelectedPage == treeTab && treeTab.TreeHasFocus;
        Pages.SelectedPage = treeTab;
        if (treeHasIt)
        {
            treeTab.FocusConfig();
        }
        else
        {
            treeTab.FocusTree();
        }
    }

    /// <summary>Gives the keyboard to the selected Session, or to the tree on the connections Tab.</summary>
    internal void FocusInterfaceController()
    {
        try
        {
            if (Pages.SelectedPage is TreeTabPage treeTab)
            {
                treeTab.FocusContent();
                return;
            }

            var interfaceControl = Pages.SelectedTab?.Tag as InterfaceControl;
            interfaceControl?.Protocol?.Focus();
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("FocusIC (UI.Window.ConnectionWindow) failed", ex);
        }
    }
    #endregion

    #region Window Overrides
    protected override void WndProc(ref Message m)
    {
        try
        {
            if (m.Msg == NativeMethods.WM_MOUSEACTIVATE)
            {
                // Only for a Session: a click on the connections Tab is an ordinary one.
                if (Pages.SelectedTab is ConnectionTabPage selectedTab)
                {
                    Rectangle tabClientRectangle = selectedTab.RectangleToScreen(selectedTab.ClientRectangle);
                    if (tabClientRectangle.Contains(MousePosition))
                    {
                        var interfaceControl = selectedTab.Tag as InterfaceControl;
                        if (interfaceControl?.Info != null && ProtocolTypes.IsSupported(interfaceControl.Info.Protocol))
                        {
                            // Answered here, so the message goes no further up: the main window
                            // does not see it and decides the activating button another way.
                            FrmMain.LogActivation(
                                "WM_MOUSEACTIVATE at the session window: "
                                + $"0x{NativeMethods.HIWORD(m.LParam):X} inside the session of Tab "
                                + $"'{selectedTab.Title}', "
                                + $"focusing its {interfaceControl.Protocol.GetType().Name}, answered 0 "
                                + "without passing it on");
                            interfaceControl.Protocol.Focus();
                            return; // Do not pass to base class
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("UI.Window.Connection.WndProc() failed.", ex);
        }

        base.WndProc(ref m);
    }
    #endregion
}
