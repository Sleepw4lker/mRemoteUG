using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

using mRemoteUG.Config.Putty;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Container;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Controls;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Controls;

/// <summary>
/// What the items of the connection tree's context menu do when clicked, and what opening the
/// menu does. The connect items are <see cref="ConnectionContextMenuOpenTests"/>'; which items
/// are enabled is <see cref="ConnectionContextMenuEnableRulesTests"/>'.
/// </summary>
/// <remarks>
/// The tree has a handle and label editing on, as in the window, so Rename really begins an edit.
/// The menu is never shown: its items are clicked, and its Opening is raised directly.
/// </remarks>
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _connectionTree, and with it the menu, after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ConnectionContextMenuClickTests
{
    /// <summary>An open session that records being disconnected, hosting nothing.</summary>
    private sealed class RecordingSession : ProtocolBase
    {
        public RecordingSession(ConnectionInfo owner)
        {
            owner.OpenConnections.Add(this);
        }

        public int Disconnects { get; private set; }

        public override void Disconnect()
        {
            Disconnects++;
        }
    }

    private ConnectionTree _connectionTree = null!;
    private RootNodeInfo _root = null!;
    private ContainerInfo _folder = null!;
    private ConnectionInfo _charlie = null!;
    private ConnectionInfo _bravo = null!;

    private ConnectionContextMenu Menu => (ConnectionContextMenu)_connectionTree.ContextMenuStrip!;

    [SetUp]
    public void Setup()
    {
        // root
        // |- folder
        //    |- charlie
        //    |- bravo
        var model = new ConnectionTreeModel();
        _root = new RootNodeInfo(RootNodeType.Connection);
        _folder = new ContainerInfo { Name = "folder" };
        _charlie = new ConnectionInfo { Name = "charlie" };
        _bravo = new ConnectionInfo { Name = "bravo" };
        _folder.AddChildRange([_charlie, _bravo]);
        _root.AddChild(_folder);
        model.AddRootNode(_root);

        _connectionTree = new ConnectionTree(new PuttySessionsManager()) { LabelEdit = true };
        _connectionTree.ConnectionTreeModel = model;
        _ = _connectionTree.Handle;
    }

    [TearDown]
    public void TearDown()
    {
        _connectionTree.Dispose();
    }

    // A session opened since the selection changed does not re-apply the rules; opening the
    // menu does, so Disconnect is offered for it.
    [Test]
    public void OpeningTheMenuOffersDisconnectForASessionOpenedSinceTheSelection()
    {
        _connectionTree.SelectObject(_bravo);
        bool enabledBefore = Item("_cMenTreeDisconnect").Enabled;
        _ = new RecordingSession(_bravo);

        bool cancelled = RaiseOpening();

        Assert.Multiple(() =>
        {
            Assert.That(enabledBefore, Is.False, "before the session opened");
            Assert.That(cancelled, Is.False, "cancelled");
            Assert.That(Item("_cMenTreeDisconnect").Enabled, Is.True, "after opening the menu");
        });
    }

    [Test]
    public void TheMenuDoesNotOpenWithNothingSelected()
    {
        _connectionTree.SelectObject(null);

        Assert.That(RaiseOpening(), Is.True);
    }

    [Test]
    public void EachItemDoesWhatItSays()
    {
        var session = new RecordingSession(_bravo);

        _connectionTree.SelectObject(_bravo);
        Click("_cMenTreeDuplicate");
        ConnectionInfo[] afterDuplicate = [.. _folder.Children];

        _connectionTree.SelectObject(_bravo);
        Click("_cMenTreeRename");
        bool renaming = _connectionTree.SelectedNode?.IsEditing == true;
        _connectionTree.SelectedNode?.EndEdit(true);

        _connectionTree.SelectObject(_bravo);
        Click("_cMenTreeDisconnect");

        ConnectionInfo copy = afterDuplicate[2];
        _connectionTree.SelectObject(copy);
        Click("_cMenTreeDelete");
        ConnectionInfo[] afterDelete = [.. _folder.Children];

        _connectionTree.SelectObject(_folder);
        Click("_cMenTreeToolsSortAscending");
        ConnectionInfo[] afterAscending = [.. _folder.Children];
        _connectionTree.SelectObject(_folder);
        Click("_cMenTreeToolsSortDescending");
        ConnectionInfo[] afterDescending = [.. _folder.Children];

        _connectionTree.SelectObject(_folder);
        Click("_cMenTreeAddConnection");
        _connectionTree.SelectedNode?.EndEdit(true);
        ConnectionInfo[] addedConnections = _folder.Children.Except([_charlie, _bravo]).ToArray();

        _connectionTree.SelectObject(_root);
        Click("_cMenTreeAddFolder");
        _connectionTree.SelectedNode?.EndEdit(true);
        ConnectionInfo[] addedFolders = _root.Children.Except([_folder]).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(afterDuplicate, Has.Length.EqualTo(3), "Duplicate");
            Assert.That(afterDuplicate[2], Is.Not.SameAs(_bravo), "Duplicate");
            Assert.That(afterDuplicate[2].Name, Is.EqualTo("bravo"), "Duplicate");
            Assert.That(renaming, Is.True, "Rename");
            Assert.That(session.Disconnects, Is.EqualTo(1), "Disconnect");
            Assert.That(afterDelete, Is.EqualTo(new[] { _charlie, _bravo }), "Delete");
            Assert.That(afterAscending, Is.EqualTo(new[] { _bravo, _charlie }), "Sort ascending");
            Assert.That(afterDescending, Is.EqualTo(new[] { _charlie, _bravo }), "Sort descending");
            Assert.That(addedConnections, Has.Length.EqualTo(1), "Add Connection");
            Assert.That(addedConnections.Single(), Is.Not.InstanceOf<ContainerInfo>(), "Add Connection");
            Assert.That(addedFolders, Has.Length.EqualTo(1), "Add Folder");
            Assert.That(addedFolders.Single(), Is.InstanceOf<ContainerInfo>(), "Add Folder");
        });
    }

    private ToolStripItem Item(string name)
    {
        return Menu.Items.Find(name, searchAllChildren: true).Single();
    }

    private void Click(string name)
    {
        ToolStripItem item = Item(name);
        Assert.That(item.Enabled, Is.True, $"{name} is disabled for the selection");
        item.PerformClick();
    }

    /// <summary>Raises the menu's Opening as a right-click does, and says whether it was cancelled.</summary>
    private bool RaiseOpening()
    {
        var args = new CancelEventArgs();
        typeof(ToolStripDropDown)
            .GetMethod("OnOpening", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(CancelEventArgs)])!
            .Invoke(Menu, [args]);
        return args.Cancel;
    }
}
