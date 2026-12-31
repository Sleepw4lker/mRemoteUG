using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Config.Putty;
using mRemoteUG.Connection;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Controls;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Controls;

/// <summary>
/// State the connection tree used to leave behind (#381): a new connection whose rename was
/// cancelled kept passing every later filter, an edited Description or Hostname refreshed neither
/// the tooltip nor the filter, and <see cref="ConnectionTree.Dispose(bool)"/> left the tree
/// subscribed to its <see cref="PuttySessionsManager"/> and its context menu undisposed.
/// </summary>
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _connectionTree after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ConnectionTreeStaleStateTests
{
    // Rebuilt by [SetUp] before each test.
    private PuttySessionsManager _manager = null!;
    private ConnectionTree _connectionTree = null!;
    private RootNodeInfo _root = null!;
    private ConnectionInfo _connection = null!;
    private bool _showDescriptionTooltips;

    [SetUp]
    public void Setup()
    {
        _showDescriptionTooltips = Settings.Default.ShowDescriptionTooltipsInTree;

        var model = new ConnectionTreeModel();
        _root = new RootNodeInfo(RootNodeType.Connection);
        _connection = new ConnectionInfo { Name = "server", Hostname = "host-a", Description = "old" };
        _root.AddChild(_connection);
        model.AddRootNode(_root);

        // A manager of its own, so the subscriber count is the tree's alone.
        _manager = new PuttySessionsManager();
        _connectionTree = new ConnectionTree(_manager) { ConnectionTreeModel = model };
    }

    [TearDown]
    public void TearDown()
    {
        _connectionTree.Dispose();
        Settings.Default.ShowDescriptionTooltipsInTree = _showDescriptionTooltips;
    }

    [Test]
    public void ANewConnectionWhoseRenameIsCancelledNoLongerPassesTheFilter()
    {
        // The window's designer turns label editing on; a rename needs the native tree.
        _connectionTree.LabelEdit = true;
        _ = _connectionTree.Handle;
        _connectionTree.ApplyFilter("matches-nothing");
        _connectionTree.SelectObject(_root);

        _connectionTree.AddConnection();
        ConnectionInfo? added = _root.Children.SingleOrDefault(child => child != _connection);
        Assert.That(added, Is.Not.Null, "AddConnection did not add a connection.");
        Assert.That(_connectionTree.SelectedNode?.IsEditing, Is.True, "The rename did not begin.");

        // What Esc does: TVN_ENDLABELEDIT with no text.
        _connectionTree.SelectedNode!.EndEdit(true);
        _connectionTree.UpdateFiltering();

        Assert.That(_connectionTree.FilteredObjects, Does.Not.Contain(added));
    }

    [Test]
    public void EditingTheDescriptionRefreshesTheTooltip()
    {
        Settings.Default.ShowDescriptionTooltipsInTree = true;
        _connectionTree.InvokeRebuildAll(false);
        Assert.That(NodeOf(_connection).ToolTipText, Is.EqualTo("old"));

        _connection.Description = "new";

        Assert.That(NodeOf(_connection).ToolTipText, Is.EqualTo("new"));
    }

    [Test]
    public void EditingTheHostnameReappliesTheFilter()
    {
        _connectionTree.ApplyFilter("host-b");
        Assert.That(_connectionTree.FilteredObjects, Does.Not.Contain(_connection));

        // hidden by the filter, so the tree has no node for it
        _connection.Hostname = "host-b";

        Assert.That(_connectionTree.FilteredObjects, Does.Contain(_connection));
    }

    [Test]
    public void EditingTheDescriptionReappliesTheFilter()
    {
        _connectionTree.ApplyFilter("old");
        Assert.That(_connectionTree.FilteredObjects, Does.Contain(_connection));

        _connection.Description = "new";

        Assert.That(_connectionTree.FilteredObjects, Does.Not.Contain(_connection));
    }

    [Test]
    public void DisposeUnsubscribesFromThePuttySessionsManager()
    {
        Assert.That(_manager.PuttySessionsRefreshedSubscriberCount, Is.EqualTo(1));

        _connectionTree.Dispose();

        Assert.That(_manager.PuttySessionsRefreshedSubscriberCount, Is.Zero);
    }

    [Test]
    public void DisposeDisposesTheContextMenu()
    {
        ContextMenuStrip? menu = _connectionTree.ContextMenuStrip;
        Assert.That(menu, Is.Not.Null);

        _connectionTree.Dispose();

        Assert.That(menu!.IsDisposed, Is.True);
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
