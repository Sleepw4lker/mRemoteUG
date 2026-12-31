using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Container;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Controls;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Controls;

/// <summary>
/// The context menu rules that <see cref="ConnectionTreeShortcutRulesTests"/> leaves out: the
/// items without shortcut keys, the PuTTY root, the RDP-only connect options, and what Move Up
/// and Move Down do. Selecting a node applies the rules, as in that fixture; the menu is never
/// opened.
/// </summary>
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _connectionTree after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ConnectionContextMenuEnableRulesTests
{
    private const string ConnectInFullscreen = "_cMenTreeConnectWithOptionsConnectInFullscreen";
    private const string ConnectToConsoleSession = "_cMenTreeConnectWithOptionsConnectToConsoleSession";

    public enum Selection
    {
        Root,
        Folder,
        Connection,
        PuttyRoot,
        PuttySession,
    }

    private ConnectionTree _connectionTree = null!;
    private Dictionary<Selection, ConnectionInfo> _nodes = null!;
    private ContainerInfo _folder = null!;
    private ConnectionInfo _rdp = null!;
    private ConnectionInfo _ssh = null!;
    private ConnectionInfo _third = null!;

    private ConnectionContextMenu Menu => (ConnectionContextMenu)_connectionTree.ContextMenuStrip!;

    [SetUp]
    public void Setup()
    {
        // root
        // |- folder
        //    |- rdp
        //    |- ssh
        //    |- third
        // PuTTY root
        // |- session
        var model = new ConnectionTreeModel();
        var root = new RootNodeInfo(RootNodeType.Connection);
        _folder = new ContainerInfo { Name = "folder" };
        _rdp = new ConnectionInfo { Name = "rdp", Protocol = ProtocolType.RDP };
        _ssh = new ConnectionInfo { Name = "ssh", Protocol = ProtocolType.SSH2 };
        _third = new ConnectionInfo { Name = "third", Protocol = ProtocolType.RDP };
        // DefaultConnectionInheritance.Instance is process-wide and other fixtures turn it on,
        // which would hand the folder's protocol down to these.
        _rdp.Inheritance.TurnOffInheritanceCompletely();
        _ssh.Inheritance.TurnOffInheritanceCompletely();
        _folder.AddChildRange([_rdp, _ssh, _third]);
        root.AddChild(_folder);
        var puttyRoot = new RootPuttySessionsNodeInfo();
        var puttySession = new PuttySessionInfo { Name = "session" };
        puttyRoot.AddChild(puttySession);
        model.AddRootNode(root);
        model.AddRootNode(puttyRoot);
        _nodes = new Dictionary<Selection, ConnectionInfo>
        {
            [Selection.Root] = root,
            [Selection.Folder] = _folder,
            [Selection.Connection] = _rdp,
            [Selection.PuttyRoot] = puttyRoot,
            [Selection.PuttySession] = puttySession,
        };

        _connectionTree = new ConnectionTree { ConnectionTreeModel = model };
    }

    [TearDown]
    public void TearDown()
    {
        _connectionTree.Dispose();
    }

    // Fullscreen and the console session are RDP's; for any other protocol they do nothing.
    [Test]
    public void TheRdpOnlyConnectOptionsAreEnabledForRdpOnly()
    {
        _connectionTree.SelectObject(_ssh);
        bool sshFullscreen = Item(ConnectInFullscreen).Enabled;
        bool sshConsole = Item(ConnectToConsoleSession).Enabled;

        _connectionTree.SelectObject(_rdp);

        Assert.Multiple(() =>
        {
            Assert.That(sshFullscreen, Is.False, "fullscreen, SSH");
            Assert.That(sshConsole, Is.False, "console session, SSH");
            Assert.That(Item(ConnectInFullscreen).Enabled, Is.True, "fullscreen, RDP");
            Assert.That(Item(ConnectToConsoleSession).Enabled, Is.True, "console session, RDP");
        });
    }

    // Applying the rules enables every item first, so each item here stays enabled unless the
    // selected node's own rule turns it off. The PuTTY root and its sessions are filled from the
    // registry: nothing can be added to them, and they cannot be renamed, sorted, imported into
    // or exported. The shortcut items of the root and of a session are left out:
    // ConnectionTreeShortcutRulesTests covers those.
    [TestCase(Selection.PuttyRoot, "_cMenTreeAddConnection")]
    [TestCase(Selection.PuttyRoot, "_cMenTreeAddFolder")]
    [TestCase(Selection.PuttyRoot, "_cMenTreeConnect")]
    [TestCase(Selection.PuttyRoot, "_cMenTreeConnectWithOptions")]
    [TestCase(Selection.PuttyRoot, "_cMenTreeDisconnect")]
    [TestCase(Selection.PuttyRoot, "_cMenTreeToolsSort")]
    [TestCase(Selection.PuttyRoot, "_cMenTreeDuplicate")]
    [TestCase(Selection.PuttyRoot, "_cMenTreeImport")]
    [TestCase(Selection.PuttyRoot, "_cMenTreeExportFile")]
    [TestCase(Selection.PuttyRoot, "_cMenTreeRename")]
    [TestCase(Selection.PuttyRoot, "_cMenTreeDelete")]
    [TestCase(Selection.PuttyRoot, "_cMenTreeMoveUp")]
    [TestCase(Selection.PuttyRoot, "_cMenTreeMoveDown")]
    [TestCase(Selection.PuttySession, "_cMenTreeAddConnection")]
    [TestCase(Selection.PuttySession, "_cMenTreeAddFolder")]
    [TestCase(Selection.PuttySession, "_cMenTreeDisconnect")]
    [TestCase(Selection.PuttySession, ConnectInFullscreen)]
    [TestCase(Selection.PuttySession, ConnectToConsoleSession)]
    [TestCase(Selection.PuttySession, "_cMenTreeToolsSort")]
    [TestCase(Selection.PuttySession, "_cMenTreeRename")]
    [TestCase(Selection.PuttySession, "_cMenTreeImport")]
    [TestCase(Selection.PuttySession, "_cMenTreeExportFile")]
    [TestCase(Selection.Root, "_cMenTreeConnectWithOptions")]
    [TestCase(Selection.Root, ConnectInFullscreen)]
    [TestCase(Selection.Root, ConnectToConsoleSession)]
    [TestCase(Selection.Root, "_cMenTreeDisconnect")]
    [TestCase(Selection.Folder, ConnectInFullscreen)]
    [TestCase(Selection.Folder, ConnectToConsoleSession)]
    [TestCase(Selection.Folder, "_cMenTreeDisconnect")]
    [TestCase(Selection.Connection, "_cMenTreeDisconnect")]
    public void SelectingANodeDisablesWhatDoesNotApplyToIt(Selection selection, string itemName)
    {
        _connectionTree.SelectObject(_nodes[selection]);

        Assert.That(Item(itemName).Enabled, Is.False);
    }

    [Test]
    public void MoveUpAndMoveDownMoveTheSelectedNodeOnePlace()
    {
        _connectionTree.SelectObject(_ssh);

        Menu.MoveUpItem.PerformClick();
        ConnectionInfo[] afterMoveUp = [.. _folder.Children];
        Menu.MoveDownItem.PerformClick();
        Menu.MoveDownItem.PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(afterMoveUp, Is.EqualTo(new[] { _ssh, _rdp, _third }), "after Move Up");
            Assert.That(_folder.Children, Is.EqualTo(new[] { _rdp, _third, _ssh }), "after Move Down twice");
        });
    }

    private ToolStripItem Item(string name)
    {
        return Menu.Items.Find(name, searchAllChildren: true).Single();
    }
}
