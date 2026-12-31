using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Controls;
using mRemoteUG.UI.Window;

using NUnit.Framework;


namespace mRemoteUG.Tests.UI.Window;

[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _connectionTreeWindow after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
public class ConnectionTreeWindowTests
{
    // Rebuilt by [SetUp] before each test, so null! rather than an initializer here;
    // see ADR-0022 on when that is the right answer.
    private ConnectionTreeWindow _connectionTreeWindow = null!;
    private bool _useFilterSearch;

    // root
    // |- folder (closed)
    // |  |- subfolder (closed)
    // |     |- needle
    // |- other
    private ConnectionTreeModel _model = null!;
    private RootNodeInfo _root = null!;
    private ContainerInfo _folder = null!;
    private ContainerInfo _subfolder = null!;
    private ConnectionInfo _needle = null!;
    private ConnectionInfo _other = null!;

    [SetUp]
    public void Setup()
    {
        _useFilterSearch = Settings.Default.UseFilterSearch;
        _connectionTreeWindow = new ConnectionTreeWindow();

        _model = new ConnectionTreeModel();
        _root = new RootNodeInfo(RootNodeType.Connection);
        _folder = new ContainerInfo { Name = "folder", IsExpanded = false };
        _needle = new ConnectionInfo { Name = "needle" };
        _other = new ConnectionInfo { Name = "other" };
        _subfolder = new ContainerInfo { Name = "subfolder", IsExpanded = false };
        _subfolder.AddChild(_needle);
        _folder.AddChild(_subfolder);
        _root.AddChildRange([_folder, _other]);
        _model.AddRootNode(_root);
    }

    [TearDown]
    public void Teardown()
    {
        _connectionTreeWindow.Close();
        _connectionTreeWindow.Dispose();
        Settings.Default.UseFilterSearch = _useFilterSearch;
    }

    private ConnectionTree Tree => _connectionTreeWindow.ConnectionTree;

    /// <summary>Loads the model and creates the tree's handle, so the native tree raises its events.</summary>
    private void Bind()
    {
        Tree.ConnectionTreeModel = _model;
        _ = Tree.Handle;
    }

    /// <summary>Types into the search box and lets the debounce settle.</summary>
    private void Search(string text)
    {
        _connectionTreeWindow.txtSearch.Text = text;
        _connectionTreeWindow.SearchDebounce_Tick(null, EventArgs.Empty);
    }

    [Test]
    public void CanShowWindow()
    {
        _connectionTreeWindow.Show();
        Assert.That(_connectionTreeWindow.Visible);
    }

    // Jump mode opens the folders above a match on screen only: a search must not change
    // the connections file, which is what filter mode already guarantees (#481).
    [Test]
    public void AJumpModeSearchOpensTheMatchesFolderWithoutSavingThatItIsOpen()
    {
        Settings.Default.UseFilterSearch = false;
        Bind();

        Search("needle");

        Assert.Multiple(() =>
        {
            Assert.That(Tree.SelectedConnection, Is.SameAs(_needle), "selected");
            Assert.That(NodeOf(_folder).IsExpanded, Is.True, "folder open on screen");
            Assert.That(NodeOf(_subfolder).IsExpanded, Is.True, "subfolder open on screen");
            Assert.That(_folder.IsExpanded, Is.False, "folder saved state");
            Assert.That(_subfolder.IsExpanded, Is.False, "subfolder saved state");
        });
    }

    // Only the search itself is kept out of the file: what the user opens afterwards is saved.
    [Test]
    public void AFolderOpenedAfterAJumpModeSearchIsSavedOpen()
    {
        var closed = new ContainerInfo { Name = "closed", IsExpanded = false };
        closed.AddChild(new ConnectionInfo { Name = "inside" });
        _root.AddChild(closed);
        Settings.Default.UseFilterSearch = false;
        Bind();
        Search("needle");

        NodeOf(closed).Expand();

        Assert.That(closed.IsExpanded, Is.True);
    }

    [Test]
    public void AJumpModeSearchWithoutAMatchClearsTheSelection()
    {
        Settings.Default.UseFilterSearch = false;
        Bind();
        Tree.SelectObject(_other);

        Search("matches-nothing");

        Assert.That(Tree.SelectedConnection, Is.Null);
    }

    // An empty box is not a search: the selection stays where it was.
    [Test]
    public void AJumpModeSearchForNothingKeepsTheSelection()
    {
        Settings.Default.UseFilterSearch = false;
        Bind();
        Tree.SelectObject(_other);

        Search("");

        Assert.That(Tree.SelectedConnection, Is.SameAs(_other));
    }

    // The box shows the prompt when it is empty and does not have the focus.
    [TestCase(false)]
    [TestCase(true)]
    public void EmptyingTheSearchBoxRemovesTheFilter(bool showsThePrompt)
    {
        Settings.Default.UseFilterSearch = true;
        Bind();
        Search("needle");
        bool filteredBefore = Tree.IsFiltering;

        Search(showsThePrompt ? Language.strSearchPrompt : "");

        Assert.Multiple(() =>
        {
            Assert.That(filteredBefore, Is.True, "filtered by the search");
            Assert.That(Tree.IsFiltering, Is.False, "filtered after emptying the box");
            Assert.That(Tree.FilteredObjects,
                        Is.SupersetOf(new ConnectionInfo[] { _root, _folder, _subfolder, _needle, _other }));
        });
    }

    // What a single click on a connection does follows the two Options settings; a double-click
    // opens or closes a folder and opens a connection.
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void TheClickHandlersFollowTheSettings(bool singleClickOpens, bool singleClickSwitches)
    {
        bool savedOpens = Settings.Default.SingleClickOnConnectionOpensIt;
        bool savedSwitches = Settings.Default.SingleClickSwitchesToOpenConnection;
        try
        {
            Settings.Default.SingleClickOnConnectionOpensIt = singleClickOpens;
            Settings.Default.SingleClickSwitchesToOpenConnection = singleClickSwitches;
            using var window = new ConnectionTreeWindow();

            var expectedSingle = new List<Type>();
            if (singleClickOpens)
            {
                expectedSingle.Add(typeof(OpenConnectionClickHandler));
            }

            if (singleClickSwitches)
            {
                expectedSingle.Add(typeof(SwitchToConnectionClickHandler));
            }

            Assert.Multiple(() =>
            {
                Assert.That(HandlerTypes(window.ConnectionTree.SingleClickHandler), Is.EqualTo(expectedSingle),
                            "single click");
                Assert.That(HandlerTypes(window.ConnectionTree.DoubleClickHandler),
                            Is.EqualTo(new[] { typeof(ExpandNodeClickHandler), typeof(OpenConnectionClickHandler) }),
                            "double click");
            });
        }
        finally
        {
            Settings.Default.SingleClickOnConnectionOpensIt = savedOpens;
            Settings.Default.SingleClickSwitchesToOpenConnection = savedSwitches;
        }
    }

    // "Reconnect to previously opened sessions on startup", unless the /noreconnect argument
    // turned it off for this start.
    [TestCase(false, false, false)]
    [TestCase(true, false, true)]
    [TestCase(true, true, false)]
    [TestCase(false, true, false)]
    public void TheLastSessionsAreReopenedOnlyWhenTheSettingIsOnAndNotOverridden(
        bool openFromLastSession, bool noReconnect, bool reopens)
    {
        bool savedOpen = Settings.Default.OpenConsFromLastSession;
        bool savedNoReconnect = Settings.Default.NoReconnect;
        try
        {
            Settings.Default.OpenConsFromLastSession = openFromLastSession;
            Settings.Default.NoReconnect = noReconnect;
            using var window = new ConnectionTreeWindow();

            Type[] actions = window.ConnectionTree.PostSetupActions.Select(action => action.GetType()).ToArray();

            Assert.That(actions, reopens
                ? Is.EqualTo(new[] { typeof(RootNodeExpander), typeof(PreviousSessionOpener) })
                : Is.EqualTo(new[] { typeof(RootNodeExpander) }));
        }
        finally
        {
            Settings.Default.OpenConsFromLastSession = savedOpen;
            Settings.Default.NoReconnect = savedNoReconnect;
        }
    }

    [Test]
    public void CollapseAllFoldersLeavesOnlyTheRootOpen()
    {
        _folder.IsExpanded = true;
        Bind();

        _connectionTreeWindow.mMenViewCollapseAllFolders.PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(NodeOf(_root).IsExpanded, Is.True, "root on screen");
            Assert.That(_root.IsExpanded, Is.True, "root saved");
            Assert.That(NodeOf(_folder).IsExpanded, Is.False, "folder on screen");
            Assert.That(_folder.IsExpanded, Is.False, "folder saved");
        });
    }

    [Test]
    public void ExpandAllFoldersOpensEveryFolder()
    {
        _root.IsExpanded = false;
        Bind();

        _connectionTreeWindow.mMenViewExpandAllFolders.PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(NodeOf(_folder).IsExpanded, Is.True, "folder on screen");
            Assert.That(_folder.IsExpanded, Is.True, "folder saved");
            Assert.That(_root.IsExpanded, Is.True, "root saved");
        });
    }

    [Test]
    public void SortAscendingSortsTheWholeTree()
    {
        var bravo = new ConnectionInfo { Name = "bravo" };
        var alpha = new ConnectionInfo { Name = "alpha" };
        _folder.AddChildRange([bravo, alpha]);
        _other.Name = "another";
        Bind();

        _connectionTreeWindow.mMenSortAscending.PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(_root.Children, Is.EqualTo(new[] { _other, _folder }));
            Assert.That(_folder.Children, Is.EqualTo(new ConnectionInfo[] { alpha, bravo, _subfolder }));
        });
    }

    private static Type[] HandlerTypes(ITreeNodeClickHandler<ConnectionInfo> handler)
    {
        return ((TreeNodeCompositeClickHandler)handler).ClickHandlers.Select(h => h.GetType()).ToArray();
    }

    private TreeNode NodeOf(ConnectionInfo model)
    {
        return Find(Tree.Nodes, model) ?? throw new InvalidOperationException($"No node for {model.Name}.");
    }

    private static TreeNode? Find(TreeNodeCollection nodes, ConnectionInfo model)
    {
        foreach (TreeNode node in nodes)
        {
            if (ReferenceEquals(node.Tag, model))
            {
                return node;
            }

            TreeNode? found = Find(node.Nodes, model);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }
}
