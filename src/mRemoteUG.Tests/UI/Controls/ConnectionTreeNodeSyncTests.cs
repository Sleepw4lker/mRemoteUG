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
/// The tree patches its TreeNodes in place as the model changes, rather than rebuilding them,
/// so each change has to land at the model's index, under the model's parent, with the
/// selection and expansion the model says. Also the tree's own commands that change the model:
/// Duplicate, Delete, Expand All and Collapse All.
/// </summary>
/// <remarks>
/// The handle is created, as in <see cref="ConnectionTreeRebuildSelectionTests"/>: without it
/// <see cref="TreeView.SelectedNode"/> and <see cref="TreeNode.IsExpanded"/> are managed fields
/// only. The window is never shown.
/// </remarks>
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _connectionTree after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ConnectionTreeNodeSyncTests
{
    private ConnectionTreeModel _model = null!;
    private ConnectionTree _connectionTree = null!;
    private RootNodeInfo _root = null!;
    private ContainerInfo _folderA = null!;
    private ContainerInfo _folderB = null!;
    private ConnectionInfo _c1 = null!;
    private ConnectionInfo _c2 = null!;
    private ConnectionInfo _c3 = null!;
    private RootPuttySessionsNodeInfo _puttyRoot = null!;
    private PuttySessionInfo _puttySession = null!;

    [SetUp]
    public void Setup()
    {
        // root
        // |- folderA
        // |  |- c1
        // |  |- c2
        // |  |- c3
        // |- folderB
        // PuTTY root
        // |- session
        _model = new ConnectionTreeModel();
        _root = new RootNodeInfo(RootNodeType.Connection);
        _folderA = new ContainerInfo { Name = "folderA" };
        _folderB = new ContainerInfo { Name = "folderB" };
        _c1 = new ConnectionInfo { Name = "c1", Hostname = "host1" };
        _c2 = new ConnectionInfo { Name = "c2" };
        _c3 = new ConnectionInfo { Name = "c3" };
        _folderA.AddChildRange([_c1, _c2, _c3]);
        _root.AddChildRange([_folderA, _folderB]);
        _puttyRoot = new RootPuttySessionsNodeInfo();
        _puttySession = new PuttySessionInfo { Name = "session" };
        _puttyRoot.AddChild(_puttySession);
        _model.AddRootNode(_root);
        _model.AddRootNode(_puttyRoot);

        // A manager of its own, so the application's PuTTY roots stay out of this tree.
        _connectionTree = new ConnectionTree(new PuttySessionsManager());
    }

    [TearDown]
    public void TearDown()
    {
        _connectionTree.Dispose();
    }

    private void Bind()
    {
        _connectionTree.ConnectionTreeModel = _model;
        _ = _connectionTree.Handle;
    }

    [Test]
    public void AConnectionAddedBesideAnotherGetsItsNodeAtTheModelsIndex()
    {
        Bind();
        var added = new ConnectionInfo { Name = "added" };

        _folderA.AddChildBelow(added, _c1);

        Assert.That(TagsUnder(_folderA), Is.EqualTo(new[] { _c1, added, _c2, _c3 }));
    }

    [Test]
    public void AConnectionMovedToAnotherFolderHasOneNodeUnderThatFolder()
    {
        Bind();

        _folderB.AddChild(_c2);

        Assert.Multiple(() =>
        {
            Assert.That(NodesTagged(_c2), Has.Count.EqualTo(1));
            Assert.That(NodesTagged(_c2).Single().Parent?.Tag, Is.SameAs(_folderB));
            Assert.That(TagsUnder(_folderA), Is.EqualTo(new[] { _c1, _c3 }));
        });
    }

    // Rebuilding the moved node drops the selection, so the tree puts it back, but only when
    // the moved node was the one selected.
    [TestCase(true)]
    [TestCase(false)]
    public void MovingAConnectionReordersItsNodeAndKeepsTheSelection(bool movedIsSelected)
    {
        Bind();
        ConnectionInfo selected = movedIsSelected ? _c3 : _c1;
        _connectionTree.SelectObject(selected);
        Assert.That(_connectionTree.SelectedConnection, Is.SameAs(selected));

        _folderA.SetChildPosition(_c3, 0);

        Assert.Multiple(() =>
        {
            Assert.That(TagsUnder(_folderA), Is.EqualTo(new[] { _c3, _c1, _c2 }));
            Assert.That(_connectionTree.SelectedConnection, Is.SameAs(selected));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public void AMovedFolderKeepsItsExpansion(bool expanded)
    {
        Bind();
        _connectionTree.ExpandAll();
        if (!expanded)
        {
            _connectionTree.Collapse(_folderA);
        }

        _root.SetChildPosition(_folderA, 1);

        TreeNode folderNode = NodesTagged(_folderA).Single();
        Assert.Multiple(() =>
        {
            Assert.That(TagsUnder(_root), Is.EqualTo(new ConnectionInfo[] { _folderB, _folderA }));
            Assert.That(folderNode.IsExpanded, Is.EqualTo(expanded));
            Assert.That(_folderA.IsExpanded, Is.EqualTo(expanded));
        });
    }

    [Test]
    public void DuplicatingAConnectionPutsTheCopyDirectlyBelowIt()
    {
        Bind();
        _connectionTree.SelectObject(_c1);

        _connectionTree.DuplicateSelectedNode();

        ConnectionInfo copy = _folderA.Children[1];
        Assert.Multiple(() =>
        {
            Assert.That(_folderA.Children, Has.Count.EqualTo(4));
            Assert.That(copy, Is.Not.SameAs(_c1));
            Assert.That(copy.Name, Is.EqualTo(_c1.Name));
            Assert.That(copy.Hostname, Is.EqualTo(_c1.Hostname));
            Assert.That(TagsUnder(_folderA), Is.EqualTo(new[] { _c1, copy, _c2, _c3 }));
        });
    }

    [Test]
    public void DuplicatingAFolderPutsTheCopyDirectlyBelowIt()
    {
        Bind();
        _connectionTree.SelectObject(_folderA);

        _connectionTree.DuplicateSelectedNode();

        Assert.Multiple(() =>
        {
            Assert.That(_root.Children, Has.Count.EqualTo(3));
            Assert.That(_root.Children[1], Is.Not.SameAs(_folderA));
            Assert.That(_root.Children[1].Name, Is.EqualTo(_folderA.Name));
            Assert.That(_root.Children[2], Is.SameAs(_folderB));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public void AFolderMovedIntoAnotherFolderKeepsItsExpansion(bool expanded)
    {
        Bind();
        _connectionTree.ExpandAll();
        if (!expanded)
        {
            _connectionTree.Collapse(_folderA);
        }

        _folderB.AddChild(_folderA);

        TreeNode folderNode = NodesTagged(_folderA).Single();
        Assert.Multiple(() =>
        {
            Assert.That(folderNode.Parent?.Tag, Is.SameAs(_folderB));
            Assert.That(folderNode.IsExpanded, Is.EqualTo(expanded));
            Assert.That(TagsUnder(_folderA), Is.EqualTo(new[] { _c1, _c2, _c3 }));
        });
    }

    // The tree's guards against deleting or duplicating a root or a PuTTY session only matter
    // for the session: DeleteNode refuses a root on its own, and a root has no parent to hold a
    // copy. Without them a session would be taken out of the PuTTY root, or copied into it.
    [TestCase(true)]
    [TestCase(false)]
    public void ASelectedPuttySessionIsNeitherDeletedNorDuplicated(bool delete)
    {
        Bind();
        _connectionTree.SelectObject(_puttySession);
        Assert.That(_connectionTree.SelectedConnection, Is.SameAs(_puttySession));

        if (delete)
        {
            _connectionTree.DeleteSelectedNode();
        }
        else
        {
            _connectionTree.DuplicateSelectedNode();
        }

        Assert.Multiple(() =>
        {
            Assert.That(_puttyRoot.Children, Is.EqualTo(new[] { _puttySession }));
            Assert.That(NodesTagged(_puttySession), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void DeletingASelectedConnectionRemovesIt()
    {
        Bind();
        _connectionTree.SelectObject(_c2);

        _connectionTree.DeleteSelectedNode();

        Assert.Multiple(() =>
        {
            Assert.That(_folderA.Children, Is.EqualTo(new[] { _c1, _c3 }));
            Assert.That(NodesTagged(_c2), Is.Empty);
        });
    }

    // Without a handle the native tree raises no AfterExpand or AfterCollapse, so the
    // explicit write-back is the only thing that keeps the model in step.
    [TestCase(true)]
    [TestCase(false)]
    public void ExpandAllAndCollapseAllWriteTheExpansionToEveryFolder(bool expand)
    {
        foreach (ContainerInfo container in AllContainers())
        {
            container.IsExpanded = !expand;
        }

        _connectionTree.ConnectionTreeModel = _model;
        Assert.That(_connectionTree.IsHandleCreated, Is.False);

        if (expand)
        {
            _connectionTree.ExpandAll();
        }
        else
        {
            _connectionTree.CollapseAll();
        }

        Assert.That(AllContainers().Select(container => container.IsExpanded), Is.All.EqualTo(expand));
    }

    public enum Rebuild
    {
        All,
        OneFolder,
        Insert,
        Move,
    }

    // Each way the tree rebuilds nodes switches the saving of expansion off while it applies the
    // model's own, and has to switch it back on: a folder the user opens afterwards is saved open.
    [TestCase(Rebuild.All)]
    [TestCase(Rebuild.OneFolder)]
    [TestCase(Rebuild.Insert)]
    [TestCase(Rebuild.Move)]
    public void AFolderOpenedAfterARebuildIsSavedOpen(Rebuild rebuild)
    {
        _folderA.IsExpanded = false;
        Bind();

        switch (rebuild)
        {
            case Rebuild.All:
                _connectionTree.InvokeRebuildAll(true);
                break;
            case Rebuild.OneFolder:
                _folderA.Sort(ListSortDirection.Descending);
                break;
            case Rebuild.Insert:
                _folderA.AddChild(new ConnectionInfo { Name = "added" });
                break;
            case Rebuild.Move:
                _folderA.SetChildPosition(_c3, 0);
                break;
        }

        NodesTagged(_folderA).Single().Expand();

        Assert.That(_folderA.IsExpanded, Is.True);
    }

    // A search opens every folder holding a match, also one the user left closed; that is for
    // the screen only, and the connections file keeps the folder closed.
    [Test]
    public void ASearchShowsAMatchInAClosedFolderAndLeavesTheFolderSavedClosed()
    {
        _folderA.IsExpanded = false;
        Bind();

        _connectionTree.ApplyFilter("c2");

        Assert.Multiple(() =>
        {
            Assert.That(NodesTagged(_folderA).Single().IsExpanded, Is.True, "open on screen");
            Assert.That(TagsUnder(_folderA), Is.EqualTo(new[] { _c2 }), "the match is shown");
            Assert.That(_folderA.IsExpanded, Is.False, "saved state");
        });
    }

    // The same for the PuTTY Sessions folder, rebuilt on its own when the PuTTY profiles are
    // read again: closed by the user during the search, it is opened again to show the
    // matches, and stays saved closed. Its open state is a user setting, not part of the file.
    [Test]
    public void RefreshingThePuttySessionsDuringASearchLeavesTheirFolderSavedClosed()
    {
        bool savedSetting = Settings.Default.PuttySavedSessionsExpanded;
        try
        {
            _puttyRoot.IsExpanded = false;
            Bind();
            _connectionTree.ApplyFilter("session");
            NodesTagged(_puttyRoot).Single().Collapse();

            _connectionTree.OnPuttySessionsRefreshed(this, EventArgs.Empty);

            Assert.Multiple(() =>
            {
                Assert.That(NodesTagged(_puttyRoot).Single().IsExpanded, Is.True, "open on screen");
                Assert.That(_puttyRoot.IsExpanded, Is.False, "saved state");
            });
        }
        finally
        {
            Settings.Default.PuttySavedSessionsExpanded = savedSetting;
        }
    }

    [Test]
    public void AConnectionAddedDuringASearchItDoesNotMatchStaysHidden()
    {
        Bind();
        _connectionTree.ApplyFilter("c1");
        var added = new ConnectionInfo { Name = "unrelated" };

        _folderA.AddChild(added);

        Assert.That(_connectionTree.FilteredObjects, Does.Not.Contain(added));
    }

    [Test]
    public void AConnectionInsertedFirstInAFolderGetsTheFirstNode()
    {
        Bind();
        var added = new ConnectionInfo { Name = "added" };

        _folderA.AddChildAt(added, 0);

        Assert.That(TagsUnder(_folderA), Is.EqualTo(new[] { added, _c1, _c2, _c3 }));
    }

    [Test]
    public void AConnectionMovedToTheTopOfItsFolderGetsTheFirstNode()
    {
        Bind();

        _folderA.SetChildPosition(_c2, 0);

        Assert.That(TagsUnder(_folderA), Is.EqualTo(new[] { _c2, _c1, _c3 }));
    }

    [Test]
    public void AMovedFolderKeepsItsOpenSubfolderOpen()
    {
        var subfolder = new ContainerInfo { Name = "subfolder", IsExpanded = true };
        subfolder.AddChild(new ConnectionInfo { Name = "inner" });
        _folderA.AddChild(subfolder);
        Bind();

        _folderB.AddChild(_folderA);

        Assert.Multiple(() =>
        {
            Assert.That(NodesTagged(subfolder).Single().IsExpanded, Is.True, "open on screen");
            Assert.That(subfolder.IsExpanded, Is.True, "saved state");
        });
    }

    // A profile deleted in PuTTY disappears on the next refresh. With it selected, the caret
    // moves without AfterSelect, and the context menu has to follow it, or its shortcut keys
    // act on the PuTTY rules of a session that is gone.
    [Test]
    public void RefreshingAwayTheSelectedPuttySessionAppliesTheMenuRulesAgain()
    {
        Bind();
        _connectionTree.SelectObject(_puttySession);
        var menu = (ConnectionContextMenu)_connectionTree.ContextMenuStrip!;
        Assert.That(menu.ConnectItem.Enabled, Is.True, "Connect on the session");

        // What a refresh finds: the profile is no longer in the registry.
        _puttyRoot.Children.Remove(_puttySession);
        _connectionTree.OnPuttySessionsRefreshed(this, EventArgs.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(_connectionTree.SelectedConnection, Is.Not.SameAs(_puttySession));
            Assert.That(menu.ConnectItem.Enabled, Is.False, "Connect after the refresh");
        });
    }

    private ContainerInfo[] AllContainers()
    {
        return [_root, _folderA, _folderB, _puttyRoot];
    }

    private object?[] TagsUnder(ContainerInfo container)
    {
        return NodesTagged(container).Single().Nodes.Cast<TreeNode>().Select(node => node.Tag).ToArray();
    }

    private List<TreeNode> NodesTagged(ConnectionInfo model)
    {
        var found = new List<TreeNode>();
        Collect(_connectionTree.Nodes, model, found);
        return found;
    }

    private static void Collect(TreeNodeCollection nodes, ConnectionInfo model, List<TreeNode> found)
    {
        foreach (TreeNode node in nodes)
        {
            if (ReferenceEquals(node.Tag, model))
            {
                found.Add(node);
            }

            Collect(node.Nodes, model, found);
        }
    }
}
