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
/// What the tree's own commands do to the connections: where a new connection or folder goes and
/// what it starts with, what Delete and Sort act on, which expand and collapse reach the file, and
/// when the search filter is applied again.
/// </summary>
/// <remarks>
/// The handle is created and label editing is on, as in the window, so a new node's rename really
/// begins and a native expand raises AfterExpand. The window is never shown.
/// </remarks>
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _connectionTree after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
public class ConnectionTreeCommandTests
{
    private sealed class RecordingConfirmer : IConfirm<ConnectionInfo>
    {
        public List<ConnectionInfo> Asked { get; } = [];

        public bool Confirm(ConnectionInfo confirmationTarget)
        {
            Asked.Add(confirmationTarget);
            return true;
        }
    }

    private ConnectionTreeModel _model = null!;
    private ConnectionTree _connectionTree = null!;
    private RootNodeInfo _root = null!;
    private ContainerInfo _zFolder = null!;
    private ConnectionInfo _y = null!;
    private ConnectionInfo _x = null!;
    private ConnectionInfo _connB = null!;
    private ContainerInfo _aFolder = null!;
    private PuttySessionInfo _puttySession = null!;

    private string _defaultDescription = null!;
    private bool _defaultInheritsDescription;
    private bool _defaultInheritsUsername;

    [SetUp]
    public void Setup()
    {
        _defaultDescription = DefaultConnectionInfo.Instance.Description;
        _defaultInheritsDescription = DefaultConnectionInheritance.Instance.Description;
        _defaultInheritsUsername = DefaultConnectionInheritance.Instance.Username;

        // root
        // |- z-folder (closed)
        // |  |- y
        // |  |- x
        // |- conn-b
        // |- a-folder (closed)
        //    |- d
        //    |- c
        // PuTTY root
        // |- session
        _model = new ConnectionTreeModel();
        _root = new RootNodeInfo(RootNodeType.Connection);
        _zFolder = new ContainerInfo { Name = "z-folder", IsExpanded = false };
        _y = new ConnectionInfo { Name = "y" };
        _x = new ConnectionInfo { Name = "x" };
        _zFolder.AddChildRange([_y, _x]);
        _connB = new ConnectionInfo { Name = "conn-b" };
        _aFolder = new ContainerInfo { Name = "a-folder", IsExpanded = false };
        _aFolder.AddChildRange([new ConnectionInfo { Name = "d" }, new ConnectionInfo { Name = "c" }]);
        _root.AddChildRange([_zFolder, _connB, _aFolder]);
        var puttyRoot = new RootPuttySessionsNodeInfo();
        _puttySession = new PuttySessionInfo { Name = "session" };
        puttyRoot.AddChild(_puttySession);
        _model.AddRootNode(_root);
        _model.AddRootNode(puttyRoot);

        // A manager of its own, so the application's PuTTY roots stay out of this tree.
        _connectionTree = new ConnectionTree(new PuttySessionsManager()) { LabelEdit = true };
        _connectionTree.ConnectionTreeModel = _model;
        _ = _connectionTree.Handle;
    }

    [TearDown]
    public void TearDown()
    {
        _connectionTree.Dispose();
        DefaultConnectionInfo.Instance.Description = _defaultDescription;
        DefaultConnectionInheritance.Instance.Description = _defaultInheritsDescription;
        DefaultConnectionInheritance.Instance.Username = _defaultInheritsUsername;
    }

    public enum Selected
    {
        Nothing,
        Folder,
        ConnectionInAFolder,
    }

    // A new connection goes into the selected folder, beside a selected connection, or into the
    // root with nothing selected. It starts from the default connection, its folder opens, and
    // its name is being edited.
    [TestCase(Selected.Folder)]
    [TestCase(Selected.ConnectionInAFolder)]
    [TestCase(Selected.Nothing)]
    public void ANewConnectionGoesWhereTheSelectionSaysAndStartsFromTheDefaults(Selected selected)
    {
        DefaultConnectionInfo.Instance.Description = "from the defaults";
        DefaultConnectionInheritance.Instance.Description = false;
        DefaultConnectionInheritance.Instance.Username = true;
        ContainerInfo expectedParent = selected == Selected.Nothing ? _root : _zFolder;
        _connectionTree.SelectObject(selected switch
        {
            Selected.Folder => _zFolder,
            Selected.ConnectionInAFolder => _y,
            _ => null,
        });
        // after the selection, which opens the folder of a connection it selects
        expectedParent.IsExpanded = false;
        ConnectionInfo[] before = [.. expectedParent.Children];

        _connectionTree.AddConnection();

        ConnectionInfo added = expectedParent.Children.Except(before).Single();
        Assert.Multiple(() =>
        {
            Assert.That(added, Is.Not.InstanceOf<ContainerInfo>());
            Assert.That(added.Description, Is.EqualTo("from the defaults"), "default value");
            // In the root there is nothing to inherit from, and the root switches it off.
            Assert.That(added.Inheritance.Username, Is.EqualTo(expectedParent is not RootNodeInfo),
                        "default inheritance");
            Assert.That(expectedParent.IsExpanded, Is.True, "the folder is saved open");
            Assert.That(_connectionTree.SelectedConnection, Is.SameAs(added), "selected");
            Assert.That(_connectionTree.SelectedNode?.IsEditing, Is.True, "being renamed");
        });
    }

    [Test]
    public void ANewFolderGoesIntoTheSelectedFolder()
    {
        _connectionTree.SelectObject(_aFolder);

        _connectionTree.AddFolder();

        Assert.That(_aFolder.Children.OfType<ContainerInfo>().Count(), Is.EqualTo(1));
    }

    // The PuTTY sessions come from the registry: nothing can be added among them.
    [Test]
    public void NothingIsAddedWithAPuttySessionSelected()
    {
        _connectionTree.SelectObject(_puttySession);
        int before = _model.GetRecursiveChildList().Count;

        _connectionTree.AddConnection();
        _connectionTree.AddFolder();

        Assert.That(_model.GetRecursiveChildList(), Has.Count.EqualTo(before));
    }

    [Test]
    public void DeleteOnTheRootAsksNothingAndDeletesNothing()
    {
        var confirmer = new RecordingConfirmer();
        _connectionTree.NodeDeletionConfirmer = confirmer;
        _connectionTree.SelectObject(_root);

        _connectionTree.DeleteSelectedNode();

        Assert.Multiple(() =>
        {
            Assert.That(confirmer.Asked, Is.Empty, "asked");
            Assert.That(_model.RootNodes, Does.Contain(_root));
            Assert.That(_root.Children, Is.EqualTo(new ConnectionInfo[] { _zFolder, _connB, _aFolder }));
        });
    }

    [Test]
    public void DeleteAsksAboutTheSelectedConnectionAndDeletesIt()
    {
        var confirmer = new RecordingConfirmer();
        _connectionTree.NodeDeletionConfirmer = confirmer;
        _connectionTree.SelectObject(_connB);

        _connectionTree.DeleteSelectedNode();

        Assert.Multiple(() =>
        {
            Assert.That(confirmer.Asked, Is.EqualTo(new[] { _connB }), "asked");
            Assert.That(_root.Children, Does.Not.Contain(_connB));
        });
    }

    [Test]
    public void SortingWithNothingGivenSortsTheWholeTree()
    {
        _connectionTree.SortRecursive(null, ListSortDirection.Ascending);

        Assert.Multiple(() =>
        {
            Assert.That(Names(_root), Is.EqualTo("a-folder, conn-b, z-folder"));
            Assert.That(Names(_zFolder), Is.EqualTo("x, y"));
            Assert.That(Names(_aFolder), Is.EqualTo("c, d"));
        });
    }

    [Test]
    public void SortingAFolderSortsOnlyThatFolder()
    {
        _connectionTree.SortRecursive(_zFolder, ListSortDirection.Ascending);

        Assert.Multiple(() =>
        {
            Assert.That(Names(_zFolder), Is.EqualTo("x, y"));
            Assert.That(Names(_root), Is.EqualTo("z-folder, conn-b, a-folder"));
            Assert.That(Names(_aFolder), Is.EqualTo("d, c"));
        });
    }

    // Sort on a selected connection sorts the folder it is in.
    [Test]
    public void SortingASelectedConnectionSortsItsFolder()
    {
        _connectionTree.SelectObject(_y);

        _connectionTree.SortRecursive(_y, ListSortDirection.Ascending);

        Assert.Multiple(() =>
        {
            Assert.That(Names(_zFolder), Is.EqualTo("x, y"));
            Assert.That(Names(_root), Is.EqualTo("z-folder, conn-b, a-folder"));
        });
    }

    // What the user opens or closes is saved, so the folder comes back that way next time.
    [Test]
    public void AFolderTheUserOpensOrClosesIsSavedThatWay()
    {
        TreeNode node = NodeOf(_zFolder);

        node.Expand();
        bool afterExpand = _zFolder.IsExpanded;
        node.Collapse();

        Assert.Multiple(() =>
        {
            Assert.That(afterExpand, Is.True, "after expanding");
            Assert.That(_zFolder.IsExpanded, Is.False, "after collapsing");
        });
    }

    // A rename made in the Config window, outside the tree's own label edit, can change what a
    // search matches.
    [Test]
    public void ARenameFromOutsideTheTreeReappliesTheSearch()
    {
        _connectionTree.ApplyFilter("conn-b");

        _connB.Name = "renamed";

        Assert.That(_connectionTree.FilteredObjects, Does.Not.Contain(_connB));
    }

    [Test]
    public void RemovingTheSearchShowsEveryConnectionAgain()
    {
        _connectionTree.ApplyFilter("conn-b");

        _connectionTree.RemoveFilter();

        Assert.Multiple(() =>
        {
            Assert.That(_connectionTree.IsFiltering, Is.False);
            Assert.That(_connectionTree.FilteredObjects,
                        Is.SupersetOf(_model.RootNodes.SelectMany(root => root.GetRecursiveChildList())));
        });
    }

    // The filter search setting switches filtering on and off for the filter already set.
    [Test]
    public void SwitchingFilteringOnAppliesTheFilterAtOnce()
    {
        _connectionTree.ModelFilter = new ConnectionTreeSearchTextFilter { FilterText = "conn-b" };
        bool hiddenBefore = !_connectionTree.FilteredObjects.Contains(_y);

        _connectionTree.UseFiltering = true;

        Assert.Multiple(() =>
        {
            Assert.That(hiddenBefore, Is.False, "filtered before filtering was on");
            Assert.That(_connectionTree.FilteredObjects, Does.Not.Contain(_y));
            Assert.That(_connectionTree.FilteredObjects, Does.Contain(_connB));
        });
    }

    private static string Names(ContainerInfo container)
    {
        return string.Join(", ", container.Children.Select(child => child.Name));
    }

    private TreeNode NodeOf(ConnectionInfo model)
    {
        return _connectionTree.Nodes.Cast<TreeNode>()
            .SelectMany(Flatten)
            .Single(node => node.Tag == model);
    }

    private static IEnumerable<TreeNode> Flatten(TreeNode node)
    {
        return new[] { node }.Concat(node.Nodes.Cast<TreeNode>().SelectMany(Flatten));
    }
}
