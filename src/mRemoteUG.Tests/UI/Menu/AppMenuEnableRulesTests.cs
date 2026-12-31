using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Menu;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Menu;

/// <summary>
/// Which commands of the main menu are enabled for the node selected in the connection tree. The
/// PuTTY sessions come from the registry, so none of them, nor their root, can be renamed,
/// deleted, duplicated or given a child; the root can be neither deleted nor duplicated.
/// </summary>
/// <remarks>
/// The menu calls <see cref="AppMenu.UpdateForSelectedNode"/> as it opens;
/// the tests call it directly, so no menu is ever shown.
/// </remarks>
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _treeWindow and _menu after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
[TestFixture]
[Apartment(ApartmentState.STA)]
public class AppMenuEnableRulesTests
{
    public enum Selection
    {
        Nothing,
        Root,
        Folder,
        Connection,
        PuttyRoot,
        PuttySession,
    }

    /// <summary>
    /// Raises DropDownClosed, which only a shown menu raises on its own.
    /// </summary>
    private sealed class ClosableMenu : AppMenu
    {
        public void RaiseDropDownClosed()
        {
            OnDropDownClosed(EventArgs.Empty);
        }
    }

    private static readonly string[] s_itemNames =
    [
        "mMenFileNewConnection",
        "mMenFileNewFolder",
        "mMenFileDelete",
        "mMenFileRename",
        "mMenFileDuplicate",
        "mMenReconnectAll",
    ];

    private ConnectionTreeWindow _treeWindow = null!;
    private ClosableMenu _menu = null!;
    private Dictionary<Selection, ConnectionInfo> _nodes = null!;

    [SetUp]
    public void Setup()
    {
        // root
        // |- folder
        //    |- connection
        // PuTTY root
        // |- session
        var model = new ConnectionTreeModel();
        var root = new RootNodeInfo(RootNodeType.Connection);
        var folder = new ContainerInfo { Name = "folder" };
        var connection = new ConnectionInfo { Name = "connection" };
        folder.AddChild(connection);
        root.AddChild(folder);
        var puttyRoot = new RootPuttySessionsNodeInfo();
        var puttySession = new PuttySessionInfo { Name = "session" };
        puttyRoot.AddChild(puttySession);
        model.AddRootNode(root);
        model.AddRootNode(puttyRoot);
        _nodes = new Dictionary<Selection, ConnectionInfo>
        {
            [Selection.Root] = root,
            [Selection.Folder] = folder,
            [Selection.Connection] = connection,
            [Selection.PuttyRoot] = puttyRoot,
            [Selection.PuttySession] = puttySession,
        };

        _treeWindow = new ConnectionTreeWindow();
        _treeWindow.ConnectionTree.ConnectionTreeModel = model;
        _menu = new ClosableMenu { TreeWindow = _treeWindow, TreeIsShowing = () => true };
    }

    [TearDown]
    public void TearDown()
    {
        _menu.Dispose();
        _treeWindow.Dispose();
    }

    // new connection, new folder, delete, rename, duplicate, reconnect all
    [TestCase(Selection.Nothing, true, true, false, false, false, true)]
    [TestCase(Selection.Root, true, true, false, true, false, true)]
    [TestCase(Selection.Folder, true, true, true, true, true, true)]
    [TestCase(Selection.Connection, true, true, true, true, true, true)]
    [TestCase(Selection.PuttyRoot, false, false, false, false, false, true)]
    [TestCase(Selection.PuttySession, false, false, false, false, false, true)]
    public void OpeningTheMenuEnablesWhatTheSelectedNodeAllows(Selection selection, params bool[] expected)
    {
        Select(selection);

        _menu.UpdateForSelectedNode();

        AssertEnabled(expected);
    }

    [Test]
    public void OnASessionsTabNoCommandForTheTreeIsOffered(
        [Values] Selection selection)
    {
        Select(selection);
        _menu.TreeIsShowing = () => false;

        _menu.UpdateForSelectedNode();

        AssertEnabled(false, false, false, false, false, true);
        Assert.That(_menu.DropDownItems["mMenFileDelete"]!.Text, Is.EqualTo(Language.strMenuDelete),
                    "The text still names a node that is out of sight.");
    }

    // Opening for a PuTTY session disables nearly everything; closing must give it back, or
    // the items stay disabled for whatever is selected next.
    [Test]
    public void ClosingTheMenuEnablesEveryItemAgain()
    {
        Select(Selection.PuttySession);
        _menu.UpdateForSelectedNode();

        _menu.RaiseDropDownClosed();

        AssertEnabled(true, true, true, true, true, true);
    }

    private void Select(Selection selection)
    {
        _treeWindow.ConnectionTree.SelectObject(
            selection == Selection.Nothing ? null : _nodes[selection]);
        Assume.That(_treeWindow.SelectedConnection,
            Is.SameAs(selection == Selection.Nothing ? null : _nodes[selection]));
    }

    private void AssertEnabled(params bool[] expected)
    {
        Assert.Multiple(() =>
        {
            for (int i = 0; i < s_itemNames.Length; i++)
            {
                ToolStripItem item = _menu.DropDownItems[s_itemNames[i]]
                    ?? throw new InvalidOperationException($"No item named {s_itemNames[i]}.");
                Assert.That(item.Enabled, Is.EqualTo(expected[i]), s_itemNames[i]);
            }
        });
    }
}
