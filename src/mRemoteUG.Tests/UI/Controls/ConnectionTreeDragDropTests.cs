using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.Config.Putty;
using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Controls;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Controls;

/// <summary>
/// The glue between the Windows drag events and the drop rules: the cursor's screen position
/// is turned into a row of the tree and a place on that row, and the dragged connections are
/// taken from the payload. The rules themselves are <see cref="ConnectionTreeDragAndDropHandler"/>'s,
/// tested on their own.
/// </summary>
/// <remarks>
/// The tree sits in a form that is never shown, placed away from the screen origin so a missed
/// screen-to-client conversion lands on the wrong row. The drag events are raised directly, so
/// no OLE drag loop runs and nothing needs the foreground (#436).
/// </remarks>
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _form after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ConnectionTreeDragDropTests
{
    /// <summary>
    /// Raises the drag events the way Windows does, with the cursor in screen coordinates.
    /// </summary>
    private sealed class DropTree : ConnectionTree
    {
        public DropTree()
            : base(new PuttySessionsManager())
        {
        }

        public DragEventArgs Over(Point client, IDataObject data)
        {
            DragEventArgs args = At(client, data);
            OnDragOver(args);
            return args;
        }

        public void Drop(Point client, IDataObject data)
        {
            OnDragDrop(At(client, data));
        }

        private DragEventArgs At(Point client, IDataObject data)
        {
            Point screen = PointToScreen(client);
            return new DragEventArgs(data, 0, screen.X, screen.Y, DragDropEffects.Move, DragDropEffects.None);
        }
    }

    private sealed class NoClickHandler : ITreeNodeClickHandler<ConnectionInfo>
    {
        public void Execute(ConnectionInfo clickedNode)
        {
        }
    }

    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int MK_LBUTTON = 0x0001;

    private Form _form = null!;
    private DropTree _tree = null!;
    private ContainerInfo _folder = null!;
    private ConnectionInfo _a = null!;
    private ConnectionInfo _b = null!;
    private ConnectionInfo _c = null!;
    private List<ModelDropEventArgs> _canDropCalls = null!;

    [SetUp]
    public void Setup()
    {
        // root
        // |- folder
        // |  |- a
        // |  |- b
        // |- c
        var model = new ConnectionTreeModel();
        var root = new RootNodeInfo(RootNodeType.Connection);
        _folder = new ContainerInfo { Name = "folder" };
        _a = new ConnectionInfo { Name = "a" };
        _b = new ConnectionInfo { Name = "b" };
        _c = new ConnectionInfo { Name = "c" };
        _folder.AddChildRange([_a, _b]);
        root.AddChildRange([_folder, _c]);
        model.AddRootNode(root);

        _form = new Form
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(237, 311),
            ClientSize = new Size(300, 400),
        };
        _tree = new DropTree { Dock = DockStyle.Fill };
        _form.Controls.Add(_tree);
        _ = _form.Handle;
        _ = _tree.Handle;
        _tree.ConnectionTreeModel = model;
        _tree.ExpandAll();

        _canDropCalls = [];
        // after the tree's own handler, so it sees the effect that handler decided
        _tree.ModelCanDrop += (_, args) => _canDropCalls.Add(args);
    }

    [TearDown]
    public void TearDown()
    {
        _form.Dispose();
    }

    // The far right of the row: the tree's own hit test only finds a node on its label, so
    // this is also the whole-row hit test.
    [Test]
    public void ADragOverTheMiddleOfAFoldersRowAsksToDropOntoThatFolder()
    {
        DragEventArgs args = _tree.Over(RowPoint(_folder, 0.5), new ConnectionInfoDataObject(_c));

        Assert.Multiple(() =>
        {
            Assert.That(args.Effect, Is.EqualTo(DragDropEffects.Move));
            Assert.That(_canDropCalls, Has.Count.EqualTo(1));
            Assert.That(_canDropCalls[0].TargetModel, Is.SameAs(_folder));
            Assert.That(_canDropCalls[0].DropTargetLocation, Is.EqualTo(DropTargetLocation.Item));
            Assert.That(_canDropCalls[0].SourceModels, Is.EqualTo(new[] { _c }));
        });
    }

    [TestCase(0.1, DropTargetLocation.AboveItem)]
    [TestCase(0.9, DropTargetLocation.BelowItem)]
    public void ADragOverTheEdgeOfARowAsksToDropBesideIt(double height, DropTargetLocation expected)
    {
        _tree.Over(RowPoint(_b, height), new ConnectionInfoDataObject(_c));

        Assert.Multiple(() =>
        {
            Assert.That(_canDropCalls, Has.Count.EqualTo(1));
            Assert.That(_canDropCalls[0].TargetModel, Is.SameAs(_b));
            Assert.That(_canDropCalls[0].DropTargetLocation, Is.EqualTo(expected));
        });
    }

    [Test]
    public void ADragBelowTheLastRowIsRefusedWithoutAskingTheRules()
    {
        DragEventArgs args = _tree.Over(BelowTheLastRow(), new ConnectionInfoDataObject(_c));

        Assert.Multiple(() =>
        {
            Assert.That(args.Effect, Is.EqualTo(DragDropEffects.None));
            Assert.That(_canDropCalls, Is.Empty);
        });
    }

    [Test]
    public void ADragCarryingNoConnectionIsRefused()
    {
        DragEventArgs args = _tree.Over(RowPoint(_folder, 0.5), new DataObject(DataFormats.Text, "folder"));

        Assert.Multiple(() =>
        {
            Assert.That(args.Effect, Is.EqualTo(DragDropEffects.None));
            Assert.That(_canDropCalls, Is.Empty);
        });
    }

    [Test]
    public void ADropOnTheTopOfARowPutsTheConnectionAboveIt()
    {
        _tree.Drop(RowPoint(_b, 0.1), new ConnectionInfoDataObject(_c));

        Assert.Multiple(() =>
        {
            Assert.That(_c.Parent, Is.SameAs(_folder));
            Assert.That(_folder.Children, Is.EqualTo(new[] { _a, _c, _b }));
            Assert.That(NodeOf(_folder).Nodes.Cast<TreeNode>().Select(node => node.Tag),
                        Is.EqualTo(new[] { _a, _c, _b }));
        });
    }

    [Test]
    public void ADropBelowTheLastRowChangesNothing()
    {
        ContainerInfo? formerParent = _c.Parent;

        _tree.Drop(BelowTheLastRow(), new ConnectionInfoDataObject(_c));

        Assert.Multiple(() =>
        {
            Assert.That(_c.Parent, Is.SameAs(formerParent));
            Assert.That(formerParent?.Children, Is.EqualTo(new ConnectionInfo[] { _folder, _c }));
        });
    }

    // A native double-click toggles the node, which would undo what the tree's own
    // double-click handler does; the tree suppresses the native toggle, and only for the
    // double-click: the folder opens and closes as usual afterwards.
    [TestCase(false)]
    [TestCase(true)]
    public void ADoubleClickOnAFolderDoesNotToggleItNatively(bool expanded)
    {
        _tree.DoubleClickHandler = new NoClickHandler();
        if (!expanded)
        {
            _tree.Collapse(_folder);
        }

        Assert.That(NodeOf(_folder).IsExpanded, Is.EqualTo(expanded));
        Point point = LabelPoint(_folder);

        NativeMethods.SendMessage(_tree.Handle, WM_LBUTTONDBLCLK, (IntPtr)MK_LBUTTON,
            (IntPtr)((point.Y << 16) | (point.X & 0xFFFF)));

        Assert.Multiple(() =>
        {
            Assert.That(NodeOf(_folder).IsExpanded, Is.EqualTo(expanded));
            Assert.That(_folder.IsExpanded, Is.EqualTo(expanded));
        });

        _tree.ToggleExpansion(_folder);

        Assert.That(NodeOf(_folder).IsExpanded, Is.EqualTo(!expanded), "toggled afterwards");
    }

    // Redraw is skipped unless Update reports a change, so a wrong "unchanged" leaves stale
    // feedback on screen and a wrong "changed" repaints on every mouse move (#385).
    [Test]
    public void TheDropSinkReportsAChangeOnlyWhenTheFeedbackChanges()
    {
        var sink = new ConnectionTreeDropSink(_tree);
        TreeNode node = NodeOf(_a);

        bool first = sink.Update(node, DropTargetLocation.Item, null);
        bool same = sink.Update(node, DropTargetLocation.Item, null);
        bool otherLocation = sink.Update(node, DropTargetLocation.AboveItem, null);
        bool otherMessage = sink.Update(node, DropTargetLocation.AboveItem, "message");
        bool otherNode = sink.Update(NodeOf(_b), DropTargetLocation.AboveItem, "message");
        bool showing = sink.IsShowing;
        sink.EnableFeedback = false;
        sink.Reset();

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.True, "first update");
            Assert.That(same, Is.False, "the same again");
            Assert.That(otherLocation, Is.True, "another location");
            Assert.That(otherMessage, Is.True, "another message");
            Assert.That(otherNode, Is.True, "another node");
            Assert.That(showing, Is.True, "showing before the reset");
            Assert.That(sink.IsShowing, Is.False, "showing after the reset");
            Assert.That(sink.EnableFeedback, Is.True, "feedback enabled after the reset");
            Assert.That(sink.Update(null, DropTargetLocation.None, null), Is.False,
                        "nothing after the reset");
        });
    }

    private TreeNode NodeOf(ConnectionInfo model)
    {
        return Find(_tree.Nodes, model) ?? throw new InvalidOperationException($"No node for {model.Name}.");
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

    /// <summary>
    /// A point near the right edge of the model's row, at a fraction of the row's height.
    /// </summary>
    private Point RowPoint(ConnectionInfo model, double height)
    {
        Rectangle bounds = NodeOf(model).Bounds;
        Assert.That(bounds.Height, Is.GreaterThan(0), "the row must be laid out");
        Assert.That(_tree.ClientSize.Width - 5, Is.GreaterThan(bounds.Right), "the point must be past the label");
        return new Point(_tree.ClientSize.Width - 5, bounds.Top + (int)(bounds.Height * height));
    }

    private Point LabelPoint(ConnectionInfo model)
    {
        Rectangle bounds = NodeOf(model).Bounds;
        return new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
    }

    private Point BelowTheLastRow()
    {
        Rectangle last = NodeOf(_c).Bounds;
        Assert.That(last.Bottom + 20, Is.LessThan(_tree.ClientSize.Height), "there must be empty space below");
        return new Point(10, last.Bottom + 10);
    }
}
