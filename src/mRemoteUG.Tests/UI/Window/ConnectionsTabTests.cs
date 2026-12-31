using System.Diagnostics.CodeAnalysis;
using System.Reflection;

using mRemoteUG.App;
using mRemoteUG.Config;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Container;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Controls;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.Menu;
using mRemoteUG.UI.Window;

using NSubstitute;

using NUnit.Framework;

using TextBox = System.Windows.Forms.TextBox;

namespace mRemoteUG.Tests.UI.Window;

/// <summary>
/// The connections Tab beside the Tabs with Sessions: when it is selected, what leaves it alone, who
/// has the keyboard, and that no Session changes its size for it (ADR-0067).
/// </summary>
/// <remarks>
/// With the real Tool Windows, embedded as in the main window. The Sessions are stand-ins that only
/// count; the real RDP control is measured by the self-test.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001", Justification = "[TearDown] disposes them after every test.")]
public class ConnectionsTabTests
{
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_MBUTTONDOWN = 0x0207;
    private const int WM_MBUTTONUP = 0x0208;
    private const int MK_MBUTTON = 0x0010;
    private const int HTCLIENT = 1;

    private sealed class CountingSession : ProtocolBase
    {
        public CountingSession() : base("counting")
        {
            Control = new TextBox { Multiline = true, Dock = DockStyle.Fill };
        }

        public int FocusCalls { get; private set; }

        public int CloseCalls { get; private set; }

        public override void Focus()
        {
            FocusCalls++;
            base.Focus();
        }

        public override void Close()
        {
            CloseCalls++;
            base.Close();
        }

        protected override void CleanupProtocolResources()
        {
        }
    }

    private SettingsSnapshot _settings = null!;
    private Form _form = null!;
    private ConnectionWindow _window = null!;
    private ConnectionTreeWindow _tree = null!;
    private ConfigWindow _config = null!;
    private TreeTabPage _treeTab = null!;
    private ConnectionWindow? _savedSessionWindow;

    [SetUp]
    public void SetUp()
    {
        MainWindowThread.RequireTheCallingThread();
        _settings = new SettingsSnapshot();
        Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseMode.Never;
        _savedSessionWindow = Runtime.SessionWindow;
        _form = new Form
        {
            ClientSize = new Size(900, 500),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ShowInTaskbar = false
        };
        _window = new ConnectionWindow();
        _window.EmbedIn(_form);
        _form.Show();
        _tree = new ConnectionTreeWindow();
        _config = new ConfigWindow();
        _treeTab = _window.Pages.AddTreeTab(_tree, _config);
        Runtime.SessionWindow = _window;
    }

    [TearDown]
    public void TearDown()
    {
        Runtime.SessionWindow = _savedSessionWindow;
        ConnectionWindowSessions.CloseAll(_window);
        _form.Dispose();
        _settings.Dispose();
    }

    private ConnectionTree Tree => _tree.ConnectionTree;

    #region Which Tab is selected

    [Test]
    public void ItIsSelectedAtFirstAndIsNoneOfTheSessions()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_window.Pages.SelectedPage, Is.SameAs(_treeTab));
            Assert.That(_treeTab.Bounds, Is.EqualTo(_window.Pages.ClientRectangle));
            Assert.That(_tree.Right, Is.LessThan(_treeTab.Width));
            Assert.That(ScreenLeft(_config), Is.GreaterThan(ScreenLeft(_tree)));
            Assert.That(_window.Pages.Tabs, Is.Empty);
            Assert.That(_window.Pages.SelectedTab, Is.Null);
        });

        static int ScreenLeft(Control control) => control.PointToScreen(Point.Empty).X;
    }

    [Test]
    public void ItComesUpOnlyWhenTheLastSessionCloses()
    {
        CountingSession first = Open("first");
        CountingSession second = Open("second");

        second.Close();
        MainTabPage? afterOne = _window.Pages.SelectedPage;
        first.Close();

        Assert.Multiple(() =>
        {
            Assert.That(afterOne, Is.InstanceOf<ConnectionTabPage>(), "A Session was left to go to.");
            Assert.That(_window.Pages.SelectedPage, Is.SameAs(_treeTab));
            Assert.That(_treeTab.Visible, Is.True);
        });
    }

    [Test]
    public void ASessionThatClosesBehindItLeavesItSelected()
    {
        Open("other");
        CountingSession closing = Open("closing");
        _window.SelectTab(_treeTab);

        closing.Close();

        Assert.That(_window.Pages.SelectedPage, Is.SameAs(_treeTab));
    }

    [Test]
    public void ItHasNoConnectionForTheCaption()
    {
        ConnectionInfo? saved = FrmMain.Default.SelectedConnection;
        try
        {
            CountingSession session = Open("session");
            _window.UpdateSelectedConnection();
            ConnectionInfo? onTheSession = FrmMain.Default.SelectedConnection;

            _window.SelectTab(_treeTab);

            Assert.That((onTheSession, FrmMain.Default.SelectedConnection),
                        Is.EqualTo((session.InterfaceControl!.Info, (ConnectionInfo?)null)));
        }
        finally
        {
            FrmMain.Default.SelectedConnection = saved;
        }
    }

    [TestCase(Keys.Control | Keys.Tab, 2, TestName = "Ctrl+Tab goes from the last Session to the connections Tab")]
    [TestCase(Keys.Control | Keys.PageUp, 1,
              TestName = "Ctrl+Page Up goes from the first Session to the connections Tab")]
    public void TheKeysThatSwitchTabsIncludeIt(Keys keys, int from)
    {
        Open("first");
        Open("second");
        _window.Pages.SelectedPage = _window.Pages.AllTabs[from];

        _window.Pages.SelectByKey(keys);

        Assert.That(_window.Pages.SelectedPage, Is.SameAs(_treeTab));
    }

    #endregion

    #region Not a Session

    [Test]
    public void ClosingEverySessionLeavesIt()
    {
        CountingSession[] sessions = [Open("first"), Open("second")];

        _window.CloseSessions();

        Assert.Multiple(() =>
        {
            Assert.That(sessions.Select(session => session.CloseCalls), Is.All.EqualTo(1));
            Assert.That(_window.Pages.AllTabs, Is.EqualTo(new[] { _treeTab }));
            Assert.That(_treeTab.IsDisposed || _tree.IsDisposed || _config.IsDisposed, Is.False);
        });
    }

    [Test]
    public void WithOneSessionThereIsNoOtherTabToClose()
    {
        CountingSession only = Open("only");

        _window.PrepareTabMenu(TabOf(only));

        Assert.That(_window.cmenTab.Items["cmenTabCloseOtherTabs"]!.Enabled, Is.False);
    }

    [Test]
    public void CloseOtherTabsNeitherCountsNorClosesIt()
    {
        CountingSession kept = Open("kept");
        Open("other");
        // Asks only for more than one Tab.
        Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseMode.Multiple;
        int questions = 0;
        _window.AskToClose = _ =>
        {
            questions++;
            return true;
        };
        _window.PrepareTabMenu(TabOf(kept));

        _window.cmenTab.Items["cmenTabCloseOtherTabs"]!.PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(questions, Is.Zero, "The connections Tab was counted as one more.");
            Assert.That(_window.Pages.AllTabs, Is.EqualTo(new MainTabPage[] { _treeTab, TabOf(kept) }));
        });
    }

    [Test]
    public void ItCannotBeAddedTwice()
    {
        using var tree = new BaseWindow();
        using var config = new BaseWindow();

        Assert.That(() => _window.Pages.AddTreeTab(tree, config), Throws.InvalidOperationException);
    }

    #endregion

    #region Opening

    /// <summary>With "open new Tabs to the right", from the tree means right of the Session used last.</summary>
    [Test]
    public void ASessionOpenedFromTheTreeGoesRightOfTheLastOneUsed([Values] bool inBackground)
    {
        Settings.Default.OpenTabsRightOfSelected = true;
        ConnectionTabPage first = TabOf(Open("first"));
        ConnectionTabPage last = TabOf(Open("last"));
        _window.SelectTab(first);
        _window.SelectTab(_treeTab);

        ConnectionTabPage one = TabOf(Open("one", inBackground));
        _window.SelectTab(_treeTab);
        ConnectionTabPage two = TabOf(Open("two", inBackground));

        Assert.That(_window.Pages.Tabs, Is.EqualTo(new[] { first, one, two, last }));
    }

    /// <summary>The Session reads its size and creates its control before it connects.</summary>
    [Test]
    public void ASessionInTheBackgroundHasItsFinalSizeBeforeItConnects()
    {
        Open("another size").Close();
        _form.ClientSize = new Size(1100, 640);

        ConnectionTabPage tab = _window.AddConnectionTab(new ConnectionInfo { Name = "session" }, inBackground: true)!;
        var session = new CountingSession();
        session.InterfaceControl = new InterfaceControl(tab, session, new ConnectionInfo { Name = "session" });
        bool initialized = session.Initialize();
        Size beforeConnecting = session.InterfaceControl.Size;
        bool hasItsWindow = session.InterfaceControl.Controls[0].Created;
        MainTabPage? selected = _window.Pages.SelectedPage;
        int frontIndex = _window.Pages.Controls.GetChildIndex(_treeTab);
        _window.FinishBackgroundOpen(tab, session);

        Assert.Multiple(() =>
        {
            Assert.That(initialized, Is.True);
            Assert.That(beforeConnecting, Is.EqualTo(_window.Pages.ClientSize));
            Assert.That(hasItsWindow, Is.True, "An RDP control would never be created.");
            Assert.That(selected, Is.SameAs(_treeTab));
            Assert.That(frontIndex, Is.Zero, "The Session showed in front of the tree.");
            Assert.That(tab.Visible, Is.False, "The page stayed behind the tree.");
        });
    }

    [Test]
    public void SwitchingToItAndBackDoesNotResizeASession()
    {
        CountingSession session = Open("session", inBackground: true);
        InterfaceControl control = session.InterfaceControl!;
        int resizes = 0;
        control.SizeChanged += (_, _) => resizes++;
        nint handle = control.Handle;

        _window.SelectTab(TabOf(session));
        _window.SelectTab(_treeTab);
        _window.SelectTab(TabOf(session));

        Assert.Multiple(() =>
        {
            Assert.That(resizes, Is.Zero);
            Assert.That(control.Size, Is.EqualTo(_window.Pages.ClientSize));
            Assert.That(control.Handle, Is.EqualTo(handle), "The Session got another window.");
        });
    }

    /// <summary>The user can select the Tab while the Session is still starting.</summary>
    [Test]
    public void ABackgroundTabSelectedWhileItOpensStaysInFront()
    {
        ConnectionTabPage tab = _window.AddConnectionTab(new ConnectionInfo { Name = "session" }, inBackground: true)!;
        _window.SelectTab(tab);

        _window.FinishBackgroundOpen(tab, new CountingSession());

        Assert.That(tab.Visible, Is.True);
    }

    /// <summary>A PuTTY that is not there refuses to connect once the Tab is open, and starts nothing.</summary>
    [Test]
    public void TheInitiatorOpensInTheBackgroundOnlyWhenAsked([Values] bool inBackground)
    {
        Settings.Default.CustomPuttyPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "putty.exe");
        int added = 0;
        int selections = 0;
        _window.Pages.TabsChanged += (_, _) => added = Math.Max(added, _window.Pages.Tabs.Count);
        _window.Pages.SelectedTabChanged += (_, _) => selections++;
        using var recorder = new MessageRecorder();

        new ConnectionInitiator().OpenConnection(
            new ConnectionInfo { Hostname = "127.0.0.5", Protocol = ProtocolType.SSH2 },
            inBackground ? ConnectionInfo.Force.InBackground : ConnectionInfo.Force.None);
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(added, Is.EqualTo(1), "No Tab was opened.");
            Assert.That(selections, Is.EqualTo(inBackground ? 0 : 2), "To the Session's Tab and back.");
            Assert.That(_window.Pages.AllTabs, Is.EqualTo(new[] { _treeTab }));
        });
    }

    /// <summary>In the background, one that is open already stays where it is.</summary>
    [Test]
    public void AnOpenConnectionIsSwitchedToOnlyInTheForeground([Values] bool inBackground)
    {
        CountingSession session = Open("session");
        ConnectionInfo info = session.InterfaceControl!.Info;
        info.Hostname = "127.0.0.5";
        info.OpenConnections.Add(session);
        _window.SelectTab(_treeTab);

        new ConnectionInitiator().OpenConnection(
            info, inBackground ? ConnectionInfo.Force.InBackground : ConnectionInfo.Force.None);

        Assert.Multiple(() =>
        {
            Assert.That(_window.Pages.SelectedPage, Is.SameAs(inBackground ? (MainTabPage)_treeTab : TabOf(session)));
            Assert.That(_window.Pages.Tabs, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void AMiddleClickInTheTreeOpensTheConnectionUnderIt()
    {
        (TreeNode connection, TreeNode folder) = FillTheTree();
        ITreeNodeClickHandler<ConnectionInfo> handler = Substitute.For<ITreeNodeClickHandler<ConnectionInfo>>();
        ITreeNodeClickHandler<ConnectionInfo> real = Tree.MiddleClickHandler;
        Tree.MiddleClickHandler = handler;

        MiddleClick(connection, folder);
        int afterTwoNodes = handler.ReceivedCalls().Count();
        MiddleClick(connection, connection);

        Assert.That(afterTwoNodes, Is.Zero, "The button went down on one node and up on another.");
        handler.Received(1).Execute((ConnectionInfo)connection.Tag!);
        Assert.That(real, Is.InstanceOf<OpenConnectionClickHandler>());
    }

    #endregion

    #region Keyboard

    [Test]
    public void CtrlAltCGoesToTheTreeThenToTheConfigGridAndBack()
    {
        RequireAVisibleWindow();
        CountingSession session = Open("session");
        RequireTheKeyboardIn(session);

        _window.FocusTreeOrConfig();
        bool treeFirst = Tree.Focused;
        _window.FocusTreeOrConfig();
        // On the window itself, as it was before anything in it had the focus, no key does anything.
        bool gridSecond = _config.ContainsFocus && !_config.Focused;
        _window.FocusTreeOrConfig();

        Assert.Multiple(() =>
        {
            Assert.That(_window.Pages.SelectedPage, Is.SameAs(_treeTab));
            Assert.That(treeFirst, Is.True, "The keyboard is not in the tree.");
            Assert.That(gridSecond, Is.True, "The second press did not go to the config grid.");
            Assert.That(Tree.Focused, Is.True, "The third press did not go back to the tree.");
        });
    }

    [Test]
    public void FromTheSearchBoxCtrlAltCOnASessionStillGoesToTheTree()
    {
        RequireAVisibleWindow();
        CountingSession session = Open("session");
        _window.FocusTreeOrConfig();
        _tree.txtSearch.Focus();
        Assume.That(_tree.txtSearch.Focused, Is.True, "The test window could not be given the keyboard.");
        _window.SelectTab(TabOf(session));

        _window.FocusTreeOrConfig();

        Assert.That(Tree.Focused, Is.True);
    }

    [Test]
    public void SelectingItGivesTheTreeTheKeyboardAndSelectingItAgainTakesItFromNobody()
    {
        RequireAVisibleWindow();
        CountingSession session = Open("session");
        RequireTheKeyboardIn(session);

        _window.SelectTab(_treeTab);
        bool inTheTree = Tree.Focused;
        _window.FocusTreeOrConfig();
        _window.SelectTab(_treeTab);

        Assert.Multiple(() =>
        {
            Assert.That(inTheTree, Is.True);
            Assert.That(_config.ContainsFocus, Is.True, "A second click took the keyboard out of the grid.");
        });
    }

    /// <summary>A Session that is still starting has nothing to focus, and the tree is hidden.</summary>
    [Test]
    public void AHiddenTreeDoesNotKeepTheKeyboard()
    {
        RequireAVisibleWindow();
        _window.FocusTreeOrConfig();
        Assume.That(Tree.Focused, Is.True, "The test window could not be given the keyboard.");

        ConnectionTabPage tab = _window.AddConnectionTab(new ConnectionInfo { Name = "starting" })!;

        Assert.Multiple(() =>
        {
            Assert.That(_treeTab.ContainsFocus, Is.False);
            Assert.That(tab.ContainsFocus, Is.True, "Ctrl+Alt+C needs the keyboard somewhere in the window.");
        });
    }

    [Test]
    public void ASessionInTheBackgroundLeavesTheKeyboardInTheTree()
    {
        RequireAVisibleWindow();
        _window.FocusTreeOrConfig();
        Assume.That(Tree.Focused, Is.True, "The test window could not be given the keyboard.");

        CountingSession session = Open("session", inBackground: true);

        Assert.That((Tree.Focused, session.FocusCalls), Is.EqualTo((true, 0)));
    }

    /// <summary>The grid takes the Tab key for its own rows, and took it with Ctrl as well.</summary>
    [Test]
    public void TheConfigGridLeavesCtrlTabToTheTabs()
    {
        _config.SelectedTreeNode = new ConnectionInfo { Name = "connection" };
        MethodInfo processCmdKey = typeof(ConfigWindow).GetMethod(
            "ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;

        bool Taken(Keys keys) => (bool)processCmdKey.Invoke(
            _config, [Message.Create(_config.Handle, WM_KEYDOWN, (nint)(keys & Keys.KeyCode), 0), keys])!;

        Assert.That((Taken(Keys.Tab), Taken(Keys.Control | Keys.Tab), Taken(Keys.Control | Keys.Shift | Keys.Tab)),
                    Is.EqualTo((true, false, false)));
    }

    /// <summary>Swallowed here, a click that activates the main window did not count as one.</summary>
    [Test]
    public void AClickOnItThatActivatesTheMainWindowIsAnOrdinaryOne()
    {
        nint answer = NativeMethods.SendMessage(_window.Handle, WM_MOUSEACTIVATE, _form.Handle,
                                                (0x0201 << 16) | HTCLIENT);

        // Compared as a number: NUnit holds a zero nint for "not zero".
        Assert.That((int)answer, Is.Not.Zero);
    }

    #endregion

    #region The rest of the page

    [Test]
    public void TheSplitterKeepsItsShareWhenTheWindowChangesItsSize()
    {
        _treeTab.TreeSharePermille = 300;

        _form.ClientSize = new Size(1500, 700);
        int wider = _treeTab.TreeSharePermille;
        _form.ClientSize = new Size(900, 500);

        Assert.That((wider, _treeTab.TreeSharePermille), Is.EqualTo((300, 300)).Using<(int, int)>(
            (a, b) => Math.Abs(a.Item1 - b.Item1) <= 3 && Math.Abs(a.Item2 - b.Item2) <= 3));
    }

    [TestCase(1)]
    [TestCase(999)]
    [TestCase(-400)]
    [TestCase(5000)]
    public void AShareThatDoesNotFitLeavesBothToolWindowsInView(int share)
    {
        _treeTab.TreeSharePermille = share;

        Assert.That(new[] { _tree.Width, _config.Width }, Is.All.GreaterThanOrEqualTo(100));
    }

    [Test]
    public void AShareIsIgnoredWhileThePageHasNoRoom()
    {
        using var page = new TreeTabPage { Size = new Size(50, 50) };

        Assert.That(() => page.TreeSharePermille = 300, Throws.Nothing);
        Assert.That(page.TreeSharePermille, Is.Zero);
    }

    /// <summary>Clicked as a shortcut does it, with the menu closed.</summary>
    [TestCase("mMenFileNewConnection")]
    [TestCase("mMenFileNewFolder")]
    [TestCase("mMenFileDuplicate")]
    public void AMenuCommandChangesTheTreeOnlyWhileItIsShowing(string command)
    {
        (TreeNode connection, _) = FillTheTree();
        Tree.SelectedNode = connection;
        using var menu = new AppMenu { TreeWindow = _tree };
        int before = Tree.GetNodeCount(includeSubTrees: true);

        Open("session");
        MainTabPage? sessionTab = _window.Pages.SelectedPage;
        menu.DropDownItems[command]!.PerformClick();
        int onTheSession = Tree.GetNodeCount(includeSubTrees: true);
        MainTabPage? stillSelected = _window.Pages.SelectedPage;

        _window.SelectTab(_treeTab);
        menu.DropDownItems[command]!.PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(onTheSession, Is.EqualTo(before));
            Assert.That(stillSelected, Is.SameAs(sessionTab));
            Assert.That(Tree.GetNodeCount(includeSubTrees: true), Is.EqualTo(before + 1));
        });
    }

    [Test]
    public void RenameEditsTheNameOnlyWhileTheTreeIsShowing()
    {
        (TreeNode connection, _) = FillTheTree();
        Tree.SelectedNode = connection;
        using var menu = new AppMenu { TreeWindow = _tree };

        Open("session");
        menu.DropDownItems["mMenFileRename"]!.PerformClick();
        bool onTheSession = connection.IsEditing;
        _window.SelectTab(_treeTab);
        menu.DropDownItems["mMenFileRename"]!.PerformClick();
        bool onTheTree = connection.IsEditing;
        connection.EndEdit(cancel: true);

        Assert.That((onTheSession, onTheTree), Is.EqualTo((false, true)));
    }

    #endregion

    private (TreeNode Connection, TreeNode Folder) FillTheTree()
    {
        var model = new ConnectionTreeModel();
        var root = new RootNodeInfo(RootNodeType.Connection) { IsExpanded = true };
        root.AddChildRange([new ContainerInfo { Name = "folder" }, new ConnectionInfo { Name = "connection" }]);
        model.AddRootNode(root);
        Tree.ConnectionTreeModel = model;
        Tree.Nodes[0].Expand();
        TreeNode[] nodes = [.. Tree.Nodes[0].Nodes.Cast<TreeNode>()];
        return (nodes.Single(node => node.Tag is not ContainerInfo), nodes.Single(node => node.Tag is ContainerInfo));
    }

    private void MiddleClick(TreeNode down, TreeNode up)
    {
        Send(WM_MBUTTONDOWN, MK_MBUTTON, down);
        Send(WM_MBUTTONUP, 0, up);

        void Send(int message, int keys, TreeNode node) =>
            NativeMethods.SendMessage(Tree.Handle, message, keys,
                                      ((node.Bounds.Top + 2) << 16) | (node.Bounds.Left + 2));
    }

    /// <summary>
    /// For every test that follows the keyboard. Where windows are not shown, as on the build server,
    /// one control can get the focus and the next one not, so checking the focus alone is not enough.
    /// </summary>
    private void RequireAVisibleWindow() =>
        Assume.That(NativeMethods.IsWindowVisible(_form.Handle), Is.True,
                    "This session does not show windows, so the keyboard cannot be followed.");

    private static void RequireTheKeyboardIn(CountingSession session)
    {
        session.Focus();
        Assume.That(session.InterfaceControl!.ContainsFocus, Is.True,
                    "The test window could not be given the keyboard.");
    }

    private static ConnectionTabPage TabOf(CountingSession session) =>
        (ConnectionTabPage)session.InterfaceControl!.Parent!;

    /// <summary>Opens a Session the way the initiator does.</summary>
    private CountingSession Open(string name, bool inBackground = false)
    {
        var info = new ConnectionInfo { Name = name };
        ConnectionTabPage tab = _window.AddConnectionTab(info, inBackground)
                                ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        var session = new CountingSession();
        session.Closed += _window.OnProtocolClosed;
        session.InterfaceControl = new InterfaceControl(tab, session, info);
        Assume.That(session.Initialize(), Is.True);
        if (inBackground)
        {
            _window.FinishBackgroundOpen(tab, session);
        }

        return session;
    }
}
