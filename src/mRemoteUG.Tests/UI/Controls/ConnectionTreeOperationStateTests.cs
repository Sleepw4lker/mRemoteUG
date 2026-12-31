using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Config.Putty;
using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Controls;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Controls;

/// <summary>
/// Pins what a recursive sort, a rename and a load leave behind: which folders are open, what
/// is selected and the order of the rows. #385 narrowed the work each of them does (the sort
/// re-applies expansion below the rebuilt folder only, a rename rebuilds nothing unless a filter
/// has to be re-applied, and a load builds the tree once), and none of that may show.
/// </summary>
/// <remarks>
/// The tree sits on a form that is shown where the session allows it, so it has a handle:
/// <see cref="TreeNode.IsExpanded"/> and the selection are then the native control's, which is
/// what the user sees.
/// </remarks>
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _form, and with it the tree, after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ConnectionTreeOperationStateTests
{
    // Rebuilt by [SetUp] before each test.
    private Form _form = null!;
    private RenamingConnectionTree _tree = null!;
    private ConnectionTreeModel _model = null!;
    private RootNodeInfo _root = null!;
    private ContainerInfo _folderA = null!;
    private ContainerInfo _subfolder = null!;
    private ContainerInfo _folderB = null!;
    private ConnectionInfo _bravo = null!;
    private ConnectionInfo _charlie = null!;
    private ConnectionInfo _alpha = null!;
    private RootPuttySessionsNodeInfo _puttyRoot = null!;
    private bool _puttyRootExpandedSetting;

    [SetUp]
    public void Setup()
    {
        _puttyRootExpandedSetting = Settings.Default.PuttySavedSessionsExpanded;

        // root
        // |- folder-a (open)
        // |  |- charlie
        // |  |- subfolder (closed)
        // |  |  |- zulu
        // |  |  |- yankee
        // |  |- bravo
        // |  |- alpha
        // |- folder-b (closed)
        // |  |- delta
        // |- echo
        // PuTTY root (closed)
        // |- session
        _model = new ConnectionTreeModel();
        _root = new RootNodeInfo(RootNodeType.Connection) { IsExpanded = true };
        _folderA = new ContainerInfo { Name = "folder-a", IsExpanded = true };
        _subfolder = new ContainerInfo { Name = "subfolder", IsExpanded = false };
        _folderB = new ContainerInfo { Name = "folder-b", IsExpanded = false };
        _charlie = new ConnectionInfo { Name = "charlie" };
        _bravo = new ConnectionInfo { Name = "bravo" };
        _alpha = new ConnectionInfo { Name = "alpha" };
        _subfolder.AddChildRange([new ConnectionInfo { Name = "zulu" }, new ConnectionInfo { Name = "yankee" }]);
        _folderA.AddChildRange([_charlie, _subfolder, _bravo, _alpha]);
        _folderB.AddChild(new ConnectionInfo { Name = "delta" });
        _root.AddChildRange([_folderA, _folderB, new ConnectionInfo { Name = "echo" }]);
        _puttyRoot = new RootPuttySessionsNodeInfo { IsExpanded = false };
        _puttyRoot.AddChild(new PuttySessionInfo { Name = "session" });
        _model.AddRootNode(_root);
        _model.AddRootNode(_puttyRoot);

        _form = new Form
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(0, 0, 300, 400)
        };
        // What ConnectionTreeWindow gives the tree, less the session opener.
        _tree = new RenamingConnectionTree
        {
            Dock = DockStyle.Fill,
            LabelEdit = true,
            PostSetupActions = [new RootNodeExpander()]
        };
        _form.Controls.Add(_tree);
        _form.Show();
        Application.DoEvents();
    }

    [TearDown]
    public void TearDown()
    {
        _form.Dispose();
        Settings.Default.PuttySavedSessionsExpanded = _puttyRootExpandedSetting;
    }

    [Test]
    public void ALoadOpensTheFoldersTheModelSaysWereOpen()
    {
        _root.IsExpanded = false;

        _tree.ConnectionTreeModel = _model;

        Assert.Multiple(() =>
        {
            // RootNodeExpander opens the connection root whatever it remembered.
            Assert.That(NodeOf(_root).IsExpanded, Is.True, "the connection root");
            AssertExpansionFollowsTheModel();
            Assert.That(TreeOrder(), Is.EqualTo(ModelOrder()));
            Assert.That(_tree.SelectedConnection, Is.Null);
        });
    }

    [Test]
    public void ALoadOpensAnOpenPuttySessionsRoot()
    {
        _puttyRoot.IsExpanded = true;

        _tree.ConnectionTreeModel = _model;

        Assert.That(NodeOf(_puttyRoot).IsExpanded, Is.True);
    }

    [Test]
    public void ARecursiveSortKeepsExpansionAndSelectionAndOrdersEveryFolder()
    {
        _tree.ConnectionTreeModel = _model;
        _tree.SelectObject(_bravo);
        Dictionary<ContainerInfo, bool> expandedBefore = ModelExpansion();

        _root.SortRecursive(ListSortDirection.Ascending);

        Assert.Multiple(() =>
        {
            Assert.That(ModelExpansion(), Is.EqualTo(expandedBefore), "the model's expansion changed");
            AssertExpansionFollowsTheModel();
            Assert.That(TreeOrder(), Is.EqualTo(ModelOrder()));
            Assert.That(ChildNames(_folderA), Is.EqualTo("alpha, bravo, charlie, subfolder"));
            Assert.That(ChildNames(_subfolder), Is.EqualTo("yankee, zulu"));
            Assert.That(_tree.SelectedConnection, Is.SameAs(_bravo));
        });
    }

    [Test]
    public void SortingOneFolderLeavesTheRestOfTheTreeAlone()
    {
        _tree.ConnectionTreeModel = _model;
        TreeNode folderBNode = NodeOf(_folderB);
        _tree.SelectObject(_bravo);

        _subfolder.Sort(ListSortDirection.Ascending);

        Assert.Multiple(() =>
        {
            Assert.That(NodeOf(_folderB), Is.SameAs(folderBNode));
            AssertExpansionFollowsTheModel();
            Assert.That(TreeOrder(), Is.EqualTo(ModelOrder()));
            Assert.That(_tree.SelectedConnection, Is.SameAs(_bravo));
        });
    }

    [Test]
    public void ARenameUpdatesTheRowWithoutRebuildingTheTree()
    {
        _tree.ConnectionTreeModel = _model;
        var nodesBefore = AllNodes().ToDictionary(node => (ConnectionInfo)node.Tag!);
        List<ConnectionInfo> orderBefore = TreeOrder();

        Rename(_bravo, "bravo-renamed");
        Application.DoEvents();

        Assert.Multiple(() =>
        {
            Assert.That(_bravo.Name, Is.EqualTo("bravo-renamed"));
            Assert.That(NodeOf(_bravo).Text, Is.EqualTo("bravo-renamed"));
            Assert.That(AllNodes().ToDictionary(node => (ConnectionInfo)node.Tag!), Is.EqualTo(nodesBefore),
                        "a rename rebuilt nodes");
            Assert.That(TreeOrder(), Is.EqualTo(orderBefore));
            AssertExpansionFollowsTheModel();
            Assert.That(_tree.SelectedConnection, Is.SameAs(_bravo));
        });
    }

    [Test]
    public void ARenameUnderAFilterReappliesItAfterTheEditHasEnded()
    {
        _tree.ConnectionTreeModel = _model;
        // matches alpha and charlie
        _tree.ApplyFilter("ha");
        Assert.That(_tree.FilteredObjects, Does.Contain(_alpha).And.Not.Contain(_bravo));

        Rename(_alpha, "omega");

        // Not from inside the label edit's notification: the rebuild waits for the message loop.
        Assert.That(_tree.FilteredObjects, Does.Contain(_alpha), "the filter was re-applied inside the edit");

        Application.DoEvents();

        Assert.That(_tree.FilteredObjects, Does.Not.Contain(_alpha));
    }

    [Test]
    public void ARenameUnderAFilterKeepsExpansionSelectionAndOrder()
    {
        _tree.ConnectionTreeModel = _model;
        _tree.ApplyFilter("ha");

        Rename(_charlie, "charlie-renamed");
        Application.DoEvents();

        Assert.Multiple(() =>
        {
            Assert.That(_tree.FilteredObjects, Does.Contain(_charlie));
            Assert.That(NodeOf(_charlie).Text, Is.EqualTo("charlie-renamed"));
            // Under a filter every folder holding a match is open, whatever the model says.
            Assert.That(NodeOf(_folderA).IsExpanded, Is.True);
            Assert.That(TreeOrder(), Is.EqualTo(new ConnectionInfo[] { _root, _folderA, _charlie, _alpha }));
            Assert.That(_tree.SelectedConnection, Is.SameAs(_charlie));
            Assert.That(_folderB.IsExpanded, Is.False, "the filter wrote its expansion to the model");
        });
    }

    [Test]
    public void TwoRenamesInARowUnderAFilterEachReapplyIt()
    {
        _tree.ConnectionTreeModel = _model;
        // matches alpha and charlie
        _tree.ApplyFilter("ha");

        Rename(_alpha, "omega");
        Application.DoEvents();
        Rename(_charlie, "victor");
        Application.DoEvents();

        Assert.That(_tree.FilteredObjects, Does.Not.Contain(_alpha).And.Not.Contain(_charlie));
    }

    private static readonly Keys[] s_menuShortcuts =
    [
        Keys.Control | Keys.Shift | Keys.C,
        Keys.Control | Keys.D,
        Keys.F2,
        Keys.Delete,
        Keys.Control | Keys.Up,
        Keys.Control | Keys.Down,
    ];

    // The context menu's shortcut keys would otherwise act on the node while its name is being
    // typed: Delete would delete it rather than a character. They come back once the rename is
    // over, also after a second rename.
    [Test]
    public void TheMenuShortcutsAreOffOnlyWhileARenameIsUnderWay()
    {
        _tree.ConnectionTreeModel = _model;
        Assert.That(ShortcutKeys(), Is.EqualTo(s_menuShortcuts), "shortcuts before any rename");

        for (int rename = 1; rename <= 2; rename++)
        {
            ConnectionInfo renamed = rename == 1 ? _bravo : _charlie;
            _tree.SelectObject(renamed);
            _tree.RenameSelectedNode();
            Assert.That(_tree.SelectedNode?.IsEditing, Is.True, $"rename {rename} did not begin");
            Keys[] during = ShortcutKeys();
            _tree.PressKey(Keys.Delete);
            bool keptDuring = _folderA.Children.Contains(renamed);

            _tree.CommitLabelEdit($"renamed-{rename}");
            _tree.SelectedNode?.EndEdit(true);
            Keys[] after = ShortcutKeys();
            _tree.PressKey(Keys.Delete);

            Assert.Multiple(() =>
            {
                Assert.That(during, Is.All.EqualTo(Keys.None), $"shortcuts during rename {rename}");
                Assert.That(keptDuring, Is.True, $"Delete during rename {rename} deleted the node");
                Assert.That(after, Is.EqualTo(s_menuShortcuts), $"shortcuts after rename {rename}");
                Assert.That(_folderA.Children, Does.Not.Contain(renamed), $"Delete after rename {rename}");
            });
        }
    }

    // Label editing is on for the tree, so a click on a selected node's label would begin an
    // edit natively. Only Rename may begin one, and only for the rename it began.
    [Test]
    public void ALabelEditNotBegunByRenameIsCancelled()
    {
        _tree.ConnectionTreeModel = _model;
        _tree.SelectObject(_bravo);
        _tree.SelectedNode!.BeginEdit();
        bool editingBeforeARename = _tree.SelectedNode.IsEditing;

        Rename(_alpha, "omega");
        _tree.SelectedNode!.BeginEdit();

        Assert.Multiple(() =>
        {
            Assert.That(editingBeforeARename, Is.False, "before any rename");
            Assert.That(_tree.SelectedNode.IsEditing, Is.False, "after a rename");
        });
    }

    // Esc ends the edit without a label.
    [Test]
    public void EscapeEndsARenameWithTheNameUnchanged()
    {
        _tree.ConnectionTreeModel = _model;
        _tree.SelectObject(_bravo);
        _tree.RenameSelectedNode();
        Assert.That(_tree.SelectedNode?.IsEditing, Is.True, "The rename did not begin.");

        _tree.SelectedNode!.EndEdit(true);

        Assert.Multiple(() =>
        {
            Assert.That(_bravo.Name, Is.EqualTo("bravo"));
            Assert.That(NodeOf(_bravo).Text, Is.EqualTo("bravo"));
        });
    }

    // A new connection stays visible under a search while it is named, and is filtered like any
    // other once it has its name.
    [Test]
    public void ANewConnectionNamedUnderASearchItDoesNotMatchIsHiddenAfterwards()
    {
        _tree.ConnectionTreeModel = _model;
        // matches alpha and charlie
        _tree.ApplyFilter("ha");
        _tree.SelectObject(_folderA);

        _tree.AddConnection();
        ConnectionInfo added = _tree.SelectedConnection!;
        bool shownWhileNamed = _tree.FilteredObjects.Contains(added);
        _tree.CommitLabelEdit("zulu-2");
        _tree.SelectedNode?.EndEdit(true);
        Application.DoEvents();

        Assert.Multiple(() =>
        {
            Assert.That(added.Name, Is.EqualTo("zulu-2"));
            Assert.That(shownWhileNamed, Is.True, "shown while being named");
            Assert.That(_tree.FilteredObjects, Does.Not.Contain(added), "shown after");
        });
    }

    private Keys[] ShortcutKeys()
    {
        var menu = (ConnectionContextMenu)_tree.ContextMenuStrip!;
        return
        [
            menu.ConnectItem.ShortcutKeys,
            menu.DuplicateItem.ShortcutKeys,
            menu.RenameItem.ShortcutKeys,
            menu.DeleteItem.ShortcutKeys,
            menu.MoveUpItem.ShortcutKeys,
            menu.MoveDownItem.ShortcutKeys,
        ];
    }

    /// <summary>
    /// Renames as F2, typing and Enter would. The edit is begun natively, so the tree's own
    /// BeforeLabelEdit runs; the commit is raised directly, because the native edit box hands
    /// back its text only while it is visible, and the CI session shows no windows.
    /// </summary>
    private void Rename(ConnectionInfo model, string newName)
    {
        _tree.SelectObject(model);
        _tree.RenameSelectedNode();
        Assert.That(_tree.SelectedNode?.IsEditing, Is.True, "The rename did not begin.");

        _tree.CommitLabelEdit(newName);
        // Closes the native edit box. The rename is over, so the tree ignores this cancel.
        _tree.SelectedNode?.EndEdit(true);
    }

    /// <summary>Raises what TVN_ENDLABELEDIT raises once the edit box has closed.</summary>
    private sealed class RenamingConnectionTree : ConnectionTree
    {
        private const int WM_KEYDOWN = 0x0100;

        public RenamingConnectionTree()
            : base(new PuttySessionsManager())
        {
        }

        public void CommitLabelEdit(string label)
        {
            OnAfterLabelEdit(new NodeLabelEditEventArgs(SelectedNode!, label));
        }

        /// <summary>
        /// Offers a key to the tree's command keys, as the message loop does for a key pressed in
        /// the tree or in its label edit box, before the box sees it.
        /// </summary>
        public void PressKey(Keys key)
        {
            var message = Message.Create(Handle, WM_KEYDOWN, (IntPtr)key, IntPtr.Zero);
            _ = ProcessCmdKey(ref message, key);
        }
    }

    private void AssertExpansionFollowsTheModel()
    {
        foreach (TreeNode node in AllNodes())
        {
            if (node.Tag is ContainerInfo container && node.Nodes.Count > 0)
            {
                Assert.That(node.IsExpanded, Is.EqualTo(container.IsExpanded), container.Name);
            }
        }
    }

    private Dictionary<ContainerInfo, bool> ModelExpansion()
    {
        return _model.GetRecursiveChildList()
            .OfType<ContainerInfo>()
            .Concat(_model.RootNodes)
            .ToDictionary(container => container, container => container.IsExpanded);
    }

    private static string ChildNames(ContainerInfo container)
    {
        return string.Join(", ", container.Children.Select(child => child.Name));
    }

    private List<ConnectionInfo> ModelOrder()
    {
        return _model.RootNodes.SelectMany(root => new ConnectionInfo[] { root }.Concat(root.GetRecursiveChildList()))
            .ToList();
    }

    private List<ConnectionInfo> TreeOrder()
    {
        return AllNodes().Select(node => (ConnectionInfo)node.Tag!).ToList();
    }

    private TreeNode NodeOf(ConnectionInfo model)
    {
        return AllNodes().Single(node => node.Tag == model);
    }

    /// <summary>Every node, parents before children, in display order.</summary>
    private IEnumerable<TreeNode> AllNodes()
    {
        return _tree.Nodes.Cast<TreeNode>().SelectMany(Flatten);
    }

    private static IEnumerable<TreeNode> Flatten(TreeNode node)
    {
        return new[] { node }.Concat(node.Nodes.Cast<TreeNode>().SelectMany(Flatten));
    }
}
