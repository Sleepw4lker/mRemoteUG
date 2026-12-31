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
/// Rebuilding one folder's children (a sort, or the PuTTY sessions refresh) clears the
/// folder's TreeNodes. The native tree then moves its caret to the folder without raising
/// AfterSelect, so the selection has to be put back by hand (#283).
/// </summary>
/// <remarks>
/// The handle is created on purpose: without it <see cref="TreeView.SelectedNode"/> is only a
/// managed field, and the native caret move that causes the defect never happens.
/// </remarks>
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _connectionTree after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ConnectionTreeRebuildSelectionTests
{
    private ConnectionTree _connectionTree = null!;
    private ContainerInfo _folder = null!;
    private ConnectionInfo _bravo = null!;
    private RootPuttySessionsNodeInfo _puttyRoot = null!;
    private PuttySessionInfo _puttySession = null!;

    [SetUp]
    public void Setup()
    {
        // root
        // |- folder
        //    |- charlie
        //    |- bravo
        //    |- alpha
        // PuTTY root
        // |- session-a
        // |- session-b
        var model = new ConnectionTreeModel();
        var root = new RootNodeInfo(RootNodeType.Connection);
        _folder = new ContainerInfo { Name = "folder", IsExpanded = true };
        _bravo = new ConnectionInfo { Name = "bravo" };
        _folder.AddChildRange(new[]
        {
            new ConnectionInfo { Name = "charlie" },
            _bravo,
            new ConnectionInfo { Name = "alpha" },
        });
        root.AddChild(_folder);

        _puttyRoot = new RootPuttySessionsNodeInfo { IsExpanded = true };
        _puttySession = new PuttySessionInfo { Name = "session-b" };
        _puttyRoot.AddChild(new PuttySessionInfo { Name = "session-a" });
        _puttyRoot.AddChild(_puttySession);

        model.AddRootNode(root);
        model.AddRootNode(_puttyRoot);

        // A manager of its own, holding no PuTTY roots, so the refresh rebuilds _puttyRoot's
        // children rather than finding a root of the application's manager to add.
        _connectionTree = new ConnectionTree(new PuttySessionsManager()) { ConnectionTreeModel = model };
        _ = _connectionTree.Handle;
    }

    [TearDown]
    public void TearDown()
    {
        _connectionTree.Dispose();
    }

    [Test]
    public void SortingAFolderKeepsTheSelectedConnectionInsideIt()
    {
        _connectionTree.SelectObject(_bravo);
        Assert.That(_connectionTree.SelectedConnection, Is.SameAs(_bravo));

        _folder.Sort(ListSortDirection.Ascending);

        AssertSelected(_bravo);
    }

    [Test]
    public void RefreshingThePuttySessionsKeepsTheSelectedSession()
    {
        _connectionTree.SelectObject(_puttySession);
        Assert.That(_connectionTree.SelectedConnection, Is.SameAs(_puttySession));

        _connectionTree.OnPuttySessionsRefreshed(this, EventArgs.Empty);

        AssertSelected(_puttySession);
    }

    private void AssertSelected(ConnectionInfo expected)
    {
        Assert.Multiple(() =>
        {
            Assert.That(_connectionTree.IsHandleCreated, Is.True, "the native tree must exist");
            // with a handle, SelectedNode asks the native tree for its caret
            Assert.That(_connectionTree.SelectedConnection, Is.SameAs(expected));
            Assert.That(_connectionTree.SelectedNode?.TreeView, Is.SameAs(_connectionTree),
                        "the selected node must be one of the rebuilt nodes, not a cleared one");
        });
    }
}
