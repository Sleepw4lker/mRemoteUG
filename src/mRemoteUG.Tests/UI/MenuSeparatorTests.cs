using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using mRemoteUG.App;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Container;
using mRemoteUG.Tools;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Controls;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.Menu;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI;

/// <summary>
/// Every menu, in every state that changes which items it shows, shows no separator first, none
/// last and never two in a row (#464).
/// </summary>
/// <remarks>
/// <para>
/// A <c>ToolStrip</c> draws a separator whether or not anything around it is shown, so a menu
/// that hides items, or one built with two separators side by side, shows doubled, leading or
/// trailing lines. #267 found it in the Tab menu; this scans all of them.
/// </para>
/// <para>
/// Each menu is opened through its real path - <c>Show</c> for a context menu,
/// <c>ShowDropDown</c> for a submenu or a menu bar's drop-down - so its own opening handlers
/// run. Opening is cancelled, so no window is shown and nothing takes the foreground (#436).
/// What it would have shown is then read from each item's <c>Available</c>: <c>Visible</c> also
/// needs the menu itself on screen and reads false while it is closed. Every submenu that would
/// show is opened the same way.
/// </para>
/// <para>
/// The menus covered, one case each per state: the connection tree's context menu, the
/// connection tree's own menu bar, the Tab menu, the main menu, the notification area icon's
/// menu and the Config window's property menu.
/// <see cref="EveryFileThatBuildsAMenuHasACase"/>
/// fails when a file builds a menu that is not in that list.
/// </para>
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes every control a test made. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class MenuSeparatorTests
{
    private const string SeparatorMark = "----";

    private const string ConnectionTreeMenu = "Connection tree menu";
    private const string ConnectionTreeBar = "Connection tree menu bar";
    private const string TabMenu = "Tab menu";
    private const string MainMenu = "Main menu";
    private const string NotificationAreaMenu = "Notification area menu";
    private const string ConfigWindowMenu = "Config window menu";

    /// <summary>
    /// Every file under <c>src/mRemoteUG</c> that builds a menu, and the case that opens it.
    /// </summary>
    private static readonly Dictionary<string, string> s_menuFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        [@"UI\Controls\ConnectionContextMenu.cs"] = ConnectionTreeMenu,
        [@"UI\Window\ConnectionTreeWindow.Designer.cs"] = ConnectionTreeBar,
        [@"UI\Window\ConnectionWindow.Designer.cs"] = TabMenu,
        [@"UI\TitleBar\TitleBarMenu.cs"] = MainMenu,
        [@"UI\Menu\AppMenu.cs"] = MainMenu,
        [@"Tools\NotificationAreaIcon.cs"] = NotificationAreaMenu,
        // Also builds the icon picker, CMenIcons: one item per Connection Icon, no separator.
        [@"UI\Window\ConfigWindow.cs"] = ConfigWindowMenu,
    };

    /// <summary>A menu built, or a type that is one.</summary>
    private static readonly Regex s_buildsAMenu = new(
        @"new\s+(System\.Windows\.Forms\.)?(ContextMenuStrip|MenuStrip|ToolStripDropDown|ToolStripDropDownMenu"
        + @"|ToolStripDropDownButton|ToolStripSplitButton)\s*\("
        + @"|class\s+\w+\s*:\s*(System\.Windows\.Forms\.)?(ContextMenuStrip|MenuStrip|ToolStripMenuItem"
        + @"|ToolStripDropDown\w*|ToolStripSplitButton|ToolStrip)\b",
        RegexOptions.Compiled);

    public enum Node
    {
        Nothing,
        Root,
        Folder,
        RdpConnection,
        SshConnection,
        PuttyRoot,
        PuttySession,
    }

    /// <summary>The connection tree the Connections menus are filled from.</summary>
    public enum Tree
    {
        None,
        Empty,
        Loaded,
    }

    public enum TabProtocol
    {
        Rdp,
        Putty,
        Other,
    }

    /// <summary>One menu in one state; <see cref="Open"/> opens it in a fresh fixture.</summary>
    public sealed record MenuCase(string Menu, string State, Action<MenuSeparatorTests, MenuScan> Open)
    {
        public override string ToString() => $"{Menu}, {State}";
    }

    private sealed class SessionlessProtocol : ProtocolBase
    {
        public SessionlessProtocol() : base("other")
        {
            Control = new Panel();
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

    private readonly List<IDisposable> _owned = [];
    private readonly List<Action> _restore = [];
    private bool _savedShowConfigHelpText;

    [SetUp]
    public void SetUp()
    {
        // Read by the Config window's menu as it opens, and written back through its CheckedChanged.
        _savedShowConfigHelpText = Settings.Default.ShowConfigHelpText;
        ConnectionTreeModel? savedModel = Runtime.ConnectionsService.ConnectionTreeModel;
        _restore.Add(() => Runtime.ConnectionsService.ConnectionTreeModel = savedModel);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (Action restore in Enumerable.Reverse(_restore))
        {
            restore();
        }

        foreach (IDisposable owned in Enumerable.Reverse(_owned))
        {
            owned.Dispose();
        }

        _restore.Clear();
        _owned.Clear();
        Settings.Default.ShowConfigHelpText = _savedShowConfigHelpText;
    }

    public static IEnumerable<TestCaseData> Menus()
    {
        // The menu does not open with nothing selected.
        foreach (Node node in Enum.GetValues<Node>().Where(n => n != Node.Nothing))
        {
            yield return Case(ConnectionTreeMenu, node.ToString(), (t, scan) => t.OpenConnectionTreeMenu(scan, node));
        }

        yield return Case(ConnectionTreeBar, "always", (t, scan) => t.OpenConnectionTreeBar(scan));

        foreach (TabProtocol protocol in Enum.GetValues<TabProtocol>())
        {
            yield return Case(TabMenu, protocol.ToString(), (t, scan) => t.OpenTabMenu(scan, [protocol]));
        }

        // A separator hidden for one Tab comes back for the next (#272).
        yield return Case(TabMenu, "PuTTY then RDP", (t, scan) =>
            t.OpenTabMenu(scan, [TabProtocol.Putty, TabProtocol.Rdp]));
        yield return Case(TabMenu, "RDP then PuTTY", (t, scan) =>
            t.OpenTabMenu(scan, [TabProtocol.Rdp, TabProtocol.Putty]));


        // Nothing selected is also how it looks with no connections file loaded.
        foreach (Node node in Enum.GetValues<Node>())
        {
            yield return Case(MainMenu, node == Node.Nothing ? "nothing selected" : node + " selected",
                              (t, scan) => t.OpenMainMenu(scan, node));
        }

        // An empty file, and "Start without connections", load a root with nothing in it. No
        // tree at all does not happen after startup; the Connections menu then stays shut (#467).
        foreach (Tree tree in Enum.GetValues<Tree>())
        {
            yield return Case(NotificationAreaMenu, Describe(tree),
                              (t, scan) => t.OpenNotificationAreaMenu(scan, tree));
        }

        yield return Case(ConfigWindowMenu, "property menu", (t, scan) => t.OpenConfigWindowMenu(scan));
    }

    private static TestCaseData Case(string menu, string state, Action<MenuSeparatorTests, MenuScan> open)
    {
        return new TestCaseData(new MenuCase(menu, state, open)).SetName($"{menu}, {state}");
    }

    [TestCaseSource(nameof(Menus))]
    public void TheMenuShowsNoRedundantSeparator(MenuCase menuCase)
    {
        var scan = new MenuScan();

        menuCase.Open(this, scan);

        string opened = string.Join(Environment.NewLine, scan.Opened);
        TestContext.Out.WriteLine(opened);
        Assert.That(scan.Opened, Is.Not.Empty, $"{menuCase} did not open.");
        Assert.That(scan.Defects, Is.Empty,
                    string.Join(Environment.NewLine, scan.Defects) + Environment.NewLine + "Opened:"
                    + Environment.NewLine + opened);
    }

    /// <summary>
    /// Every menu and submenu hides separators it does not need as it opens, not only those its
    /// own items leave: two extra at the top and one at the bottom are hidden too.
    /// </summary>
    /// <remarks>
    /// Most menus show no stray separator as built, so the test above would pass without the
    /// pass that settles separators as a menu opens. This shows that pass is wired to each one,
    /// so a menu that later starts hiding items is covered without further work.
    /// </remarks>
    [TestCaseSource(nameof(Menus))]
    public void TheMenuHidesSeparatorsItDoesNotNeedAsItOpens(MenuCase menuCase)
    {
        var scan = new MenuScan { AddsSeparators = true };

        menuCase.Open(this, scan);

        string opened = string.Join(Environment.NewLine, scan.Opened);
        TestContext.Out.WriteLine(opened);
        Assert.That(scan.Opened, Is.Not.Empty, $"{menuCase} did not open.");
        Assert.That(scan.Defects, Is.Empty,
                    string.Join(Environment.NewLine, scan.Defects) + Environment.NewLine + "Opened:"
                    + Environment.NewLine + opened);
    }

    /// <summary>
    /// A file that builds a menu has a case above, so a menu added later is not left out of
    /// the scan unnoticed.
    /// </summary>
    [Test]
    public void EveryFileThatBuildsAMenuHasACase()
    {
        string[] found = SourceFilesThatBuildAMenu();

        Assert.Multiple(() =>
        {
            Assert.That(found.Except(s_menuFiles.Keys, StringComparer.OrdinalIgnoreCase), Is.Empty,
                        "These files build a menu that MenuSeparatorTests has no case for.");
            Assert.That(s_menuFiles.Keys.Except(found, StringComparer.OrdinalIgnoreCase), Is.Empty,
                        "These files are listed as building a menu, and no longer do.");
        });
    }

    #region Opening each menu
    private void OpenConnectionTreeMenu(MenuScan scan, Node node)
    {
        (ConnectionTreeModel model, Dictionary<Node, ConnectionInfo> nodes) = BuildModel();
        ConnectionTree tree = Own(new ConnectionTree { ConnectionTreeModel = model });
        tree.SelectObject(nodes[node]);
        Assume.That(tree.SelectedConnection, Is.SameAs(nodes[node]));
        ContextMenuStrip menu = tree.ContextMenuStrip
                                ?? throw new AssertionException("The connection tree has no context menu.");

        scan.Walk(ConnectionTreeMenu, menu, () => menu.Show(Point.Empty));
    }

    private void OpenConnectionTreeBar(MenuScan scan)
    {
        ConnectionTreeWindow window = Own(new ConnectionTreeWindow());

        scan.WalkBar(ConnectionTreeBar, window.msMain);
    }

    private void OpenTabMenu(MenuScan scan, TabProtocol[] protocols)
    {
        ConnectionWindow window = Own(new ConnectionWindow());
        foreach (TabProtocol protocol in protocols)
        {
            ConnectionTabPage page = HostTab(window, protocol);
            // What the right-click on a Tab does before it shows the menu.
            window.PrepareTabMenu(page);

            scan.Walk($"{TabMenu} ({protocol})", window.cmenTab, () => window.cmenTab.Show(Point.Empty));
        }
    }

    private void OpenMainMenu(MenuScan scan, Node node)
    {
        // The main window's own menu bar, never shown. FrmMain wires the menus' dependencies in
        // its Load handler, which does not run here, so the test sets them and puts them back.
        FrmMain main = FrmMain.Default;
        AppMenu menu = main.mainMenu;
        ConnectionTreeWindow savedTreeWindow = menu.TreeWindow;
        _restore.Add(() => menu.TreeWindow = savedTreeWindow);

        ConnectionTreeWindow treeWindow = Own(new ConnectionTreeWindow());
        if (node != Node.Nothing)
        {
            (ConnectionTreeModel model, Dictionary<Node, ConnectionInfo> nodes) = BuildModel();
            treeWindow.ConnectionTree.ConnectionTreeModel = model;
            treeWindow.ConnectionTree.SelectObject(nodes[node]);
            Assume.That(treeWindow.SelectedConnection, Is.SameAs(nodes[node]));
        }

        menu.TreeWindow = treeWindow;

        scan.WalkBar(MainMenu, main.msMain);
    }

    private void OpenNotificationAreaMenu(MenuScan scan, Tree tree)
    {
        // The icon itself would put a real icon in the notification area; its menu is enough.
        var connections = new ToolStripMenuItem { Text = "Connections" };
        new ConnectionsTreeToMenuItemsConverter().Refill(connections.DropDownItems, ModelFor(tree));
        ContextMenuStrip menu = Own(NotificationAreaIcon.CreateMenu(connections, (_, _) => { }));

        scan.Walk(NotificationAreaMenu, menu, () => menu.Show(Point.Empty));
        AssertConnectionsOpened(scan, $"{NotificationAreaMenu} > Connections", tree);
    }

    /// <summary>
    /// A Connections menu opens, showing the placeholder for an empty tree, unless there is no
    /// tree at all (#467).
    /// </summary>
    private static void AssertConnectionsOpened(MenuScan scan, string path, Tree tree)
    {
        string[] connections = scan.Opened.Where(o => o.StartsWith(path + ":", StringComparison.Ordinal)).ToArray();
        if (tree == Tree.None)
        {
            Assert.That(connections, Is.Empty, "the Connections menu opened with no tree");
            return;
        }

        Assert.That(connections, Has.Length.EqualTo(1), "the Connections menu did not open");
        if (tree == Tree.Empty)
        {
            Assert.That(scan.Opened, Does.Contain($"{path} > Connections: {Language.strNoConnections}"));
        }
    }

    private static ConnectionTreeModel? ModelFor(Tree tree)
    {
        return tree switch
        {
            Tree.None => null,
            Tree.Empty => EmptyModel(),
            _ => BuildModel().Model,
        };
    }

    private static string Describe(Tree tree)
    {
        return tree switch
        {
            Tree.None => "no tree",
            Tree.Empty => "empty connections file",
            _ => "connections loaded",
        };
    }

    private void OpenConfigWindowMenu(MenuScan scan)
    {
        ConfigWindow window = Own(new ConfigWindow());
        ContextMenuStrip menu = window.PropertyGridContextMenu;

        scan.Walk(ConfigWindowMenu, menu, () => menu.Show(Point.Empty));
    }
    #endregion

    #region Helpers
    private T Own<T>(T disposable) where T : IDisposable
    {
        _owned.Add(disposable);
        return disposable;
    }

    /// <summary>An empty connections file, or "Start without connections": the root alone.</summary>
    private static ConnectionTreeModel EmptyModel()
    {
        var model = new ConnectionTreeModel();
        model.AddRootNode(new RootNodeInfo(RootNodeType.Connection) { Name = "Connections" });
        return model;
    }

    /// <summary>
    /// root, with a folder holding an RDP and an SSH connection; the PuTTY root, with a session.
    /// </summary>
    private static (ConnectionTreeModel Model, Dictionary<Node, ConnectionInfo> Nodes) BuildModel()
    {
        var model = new ConnectionTreeModel();
        var root = new RootNodeInfo(RootNodeType.Connection);
        var folder = new ContainerInfo { Name = "folder" };
        var rdp = new ConnectionInfo { Name = "rdp", Protocol = ProtocolType.RDP };
        var ssh = new ConnectionInfo { Name = "ssh", Protocol = ProtocolType.SSH2 };
        // DefaultConnectionInheritance.Instance is process-wide and other fixtures turn it on,
        // which would hand the folder's protocol down to these.
        rdp.Inheritance.TurnOffInheritanceCompletely();
        ssh.Inheritance.TurnOffInheritanceCompletely();
        folder.AddChildRange([rdp, ssh]);
        root.AddChild(folder);
        var puttyRoot = new RootPuttySessionsNodeInfo();
        var puttySession = new PuttySessionInfo { Name = "session" };
        puttyRoot.AddChild(puttySession);
        model.AddRootNode(root);
        model.AddRootNode(puttyRoot);
        return (model, new Dictionary<Node, ConnectionInfo>
        {
            [Node.Root] = root,
            [Node.Folder] = folder,
            [Node.RdpConnection] = rdp,
            [Node.SshConnection] = ssh,
            [Node.PuttyRoot] = puttyRoot,
            [Node.PuttySession] = puttySession,
        });
    }

    /// <summary>
    /// A Tab as far as the menu can tell: the protocol is not initialized, so no session, no
    /// ActiveX control and no process is started.
    /// </summary>
    private static ConnectionTabPage HostTab(ConnectionWindow window, TabProtocol protocol)
    {
        var connectionInfo = new ConnectionInfo { Name = protocol.ToString() };
        ConnectionTabPage tabPage = window.AddConnectionTab(connectionInfo)
                          ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        ProtocolBase session = protocol switch
        {
            TabProtocol.Rdp => new RdpProtocol(),
            TabProtocol.Putty => new IdlePutty(),
            _ => new SessionlessProtocol(),
        };
        session.InterfaceControl = new InterfaceControl(tabPage, session, connectionInfo);
        // What ProtocolBase.Initialize does first, and all the menu reads.
        tabPage.Tag = session.InterfaceControl;
        return tabPage;
    }

    /// <summary>
    /// Every file under <c>src/mRemoteUG</c>, designer files included, that builds a menu, as a
    /// path relative to it.
    /// </summary>
    private static string[] SourceFilesThatBuildAMenu([CallerFilePath] string sourceFilePath = "")
    {
        string testsDirectory = Path.GetDirectoryName(sourceFilePath)
                                ?? throw new InvalidOperationException("Could not locate the test source.");
        string project = Path.GetFullPath(Path.Combine(testsDirectory, "..", "..", "mRemoteUG"));
        Assert.That(Directory.Exists(project), Is.True, $"Could not find the project at {project}.");

        string obj = $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}";
        string bin = $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}";
        return Directory.GetFiles(project, "*.cs", SearchOption.AllDirectories)
                        .Where(f => !f.Contains(obj, StringComparison.Ordinal)
                                    && !f.Contains(bin, StringComparison.Ordinal))
                        .Where(f => s_buildsAMenu.IsMatch(File.ReadAllText(f)))
                        .Select(f => Path.GetRelativePath(project, f))
                        .ToArray();
    }
    #endregion

    /// <summary>
    /// Opens menus without showing them, and records what each would have shown.
    /// </summary>
    public sealed class MenuScan
    {
        /// <summary>Each menu opened, with the items it would show.</summary>
        public List<string> Opened { get; } = [];

        public List<string> Defects { get; } = [];

        /// <summary>
        /// Adds two separators to the top of each menu and one to the bottom before it opens,
        /// and takes them out again afterwards.
        /// </summary>
        public bool AddsSeparators { get; init; }

        /// <summary>
        /// Opens <paramref name="dropDown"/> through <paramref name="open"/>, cancelled before it
        /// shows, and then every submenu it would show.
        /// </summary>
        public void Walk(string path, ToolStripDropDown dropDown, Action open)
        {
            ToolStripSeparator[] added = AddsSeparators && dropDown.Items.Count > 0 ? AddTo(dropDown.Items) : [];
            try
            {
                if (!Opens(dropDown, open))
                {
                    return;
                }

                string[] shown = Shown(dropDown.Items);
                Opened.Add($"{path}: {string.Join(", ", shown)}");
                Check(path, shown);

                foreach (ToolStripItem item in dropDown.Items.Cast<ToolStripItem>().ToArray())
                {
                    if (item.Available && item is ToolStripDropDownItem { HasDropDownItems: true } owner)
                    {
                        Walk($"{path} > {Label(item)}", owner.DropDown, owner.ShowDropDown);
                    }
                }
            }
            finally
            {
                // A menu rebuilt as it opened has disposed them already.
                foreach (ToolStripSeparator separator in added)
                {
                    dropDown.Items.Remove(separator);
                    separator.Dispose();
                }
            }
        }

        /// <summary>Opens each drop-down of a menu bar or toolbar.</summary>
        public void WalkBar(string path, ToolStrip bar)
        {
            foreach (ToolStripDropDownItem owner in bar.Items.OfType<ToolStripDropDownItem>().ToArray())
            {
                // A plain button on a menu bar has no drop-down. A drop-down button may fill its
                // drop-down as it opens, so an empty one is still tried.
                if (owner is ToolStripMenuItem && !owner.HasDropDownItems)
                {
                    continue;
                }

                Walk($"{path} > {Label(owner)}", owner.DropDown, owner.ShowDropDown);
            }
        }

        private static ToolStripSeparator[] AddTo(ToolStripItemCollection items)
        {
            ToolStripSeparator[] added = [new(), new(), new()];
            items.Insert(0, added[0]);
            items.Insert(1, added[1]);
            items.Add(added[2]);
            return added;
        }

        private static bool Opens(ToolStripDropDown dropDown, Action open)
        {
            bool opening = false;
            CancelEventHandler cancel = (_, e) =>
            {
                // Already cancelled is a menu that would not show: the framework cancels an
                // empty one before any handler runs, and a menu may cancel itself.
                opening = !e.Cancel;
                e.Cancel = true;
            };
            dropDown.Opening += cancel;
            try
            {
                open();
            }
            finally
            {
                dropDown.Opening -= cancel;
            }

            return opening;
        }

        private static string[] Shown(ToolStripItemCollection items)
        {
            return items.Cast<ToolStripItem>()
                        .Where(item => item.Available)
                        .Select(item => item is ToolStripSeparator ? SeparatorMark : Label(item))
                        .ToArray();
        }

        private static string Label(ToolStripItem item)
        {
            return string.IsNullOrEmpty(item.Name) ? item.Text ?? "" : item.Name;
        }

        private void Check(string path, string[] shown)
        {
            string layout = string.Join(", ", shown);
            if (shown.FirstOrDefault() == SeparatorMark)
            {
                Defects.Add($"{path} starts with a separator: {layout}");
            }

            if (shown.Length > 1 && shown[^1] == SeparatorMark)
            {
                Defects.Add($"{path} ends with a separator: {layout}");
            }

            if (shown.Zip(shown.Skip(1)).Any(pair => pair.First == SeparatorMark && pair.Second == SeparatorMark))
            {
                Defects.Add($"{path} shows two separators in a row: {layout}");
            }
        }
    }
}
