using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

using mRemoteUG.Tests.Tools;
using mRemoteUG.Tools;
using mRemoteUG.Tree;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI;

/// <summary>
/// The notification area icon's Connections menu shows an empty folder as a submenu holding one
/// disabled "(No connections)" entry, and opens nothing at all when there is no connection tree
/// (#467).
/// </summary>
/// <remarks>
/// The menu is opened the way <see cref="MenuSeparatorTests"/> opens it: through its
/// real path, with the opening cancelled by a handler the test adds last, so no window is shown.
/// That handler reads whether an earlier one had already cancelled the opening, which is what
/// "opens nothing" means here.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes every control a test made. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ConnectionsMenuEmptyFolderTests
{
    private readonly List<IDisposable> _owned = [];

    [TearDown]
    public void TearDown()
    {
        foreach (IDisposable owned in Enumerable.Reverse(_owned))
        {
            owned.Dispose();
        }

        _owned.Clear();
    }

    [Test]
    public void AnEmptyRootShowsOnePlaceholder()
    {
        ToolStripDropDownItem connections =
            OpenNotificationAreaMenu(ConnectionsTreeToMenuItemsConverterTests.EmptyModel(), out bool opened);

        Assert.That(opened, Is.True, "the Connections menu did not open");
        ToolStripMenuItem root = connections.DropDownItems.OfType<ToolStripMenuItem>().Single();
        ConnectionsTreeToMenuItemsConverterTests.AssertIsPlaceholderSubmenu(root);
        Assert.That(WouldOpen(root), Is.True, "the root's submenu, holding the placeholder, did not open");
    }

    [Test]
    public void AnEmptyFolderInATreeShowsOnePlaceholder()
    {
        ToolStripDropDownItem connections =
            OpenNotificationAreaMenu(ConnectionsTreeToMenuItemsConverterTests.ModelWithAnEmptyFolder(),
                                     out bool opened);

        Assert.That(opened, Is.True, "the Connections menu did not open");
        ToolStripMenuItem root = connections.DropDownItems.OfType<ToolStripMenuItem>().Single();
        ToolStripMenuItem empty = root.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "empty");
        ConnectionsTreeToMenuItemsConverterTests.AssertIsPlaceholderSubmenu(empty);
        Assert.That(WouldOpen(empty), Is.True, "the empty folder's submenu did not open");
    }

    [Test]
    public void AFolderWithConnectionsShowsNoPlaceholder()
    {
        ToolStripDropDownItem connections =
            OpenNotificationAreaMenu(ConnectionsTreeToMenuItemsConverterTests.ModelWithAFolder(), out bool opened);

        Assert.That(opened, Is.True, "the Connections menu did not open");
        Assert.That(ConnectionsTreeToMenuItemsConverterTests.AllItems(connections.DropDownItems)
                        .Select(i => i.Text),
                    Has.None.EqualTo(Language.strNoConnections));
    }

    /// <summary>
    /// The running application always has a tree after startup, so this is a guard: with none,
    /// the menu stays shut rather than showing a blank popup.
    /// </summary>
    [Test]
    public void NoTreeOpensNothing()
    {
        ToolStripDropDownItem connections = OpenNotificationAreaMenu(null, out bool opened);

        Assert.Multiple(() =>
        {
            Assert.That(connections.DropDownItems, Is.Empty);
            Assert.That(opened, Is.False, "an empty Connections menu opened");
        });
    }

    /// <summary>
    /// The guard itself, apart from the framework: measured on .NET 10, the framework already
    /// arrives at <c>Opening</c> with <c>Cancel</c> set for an empty drop-down, so the test
    /// above holds without it. This raises <c>Opening</c> with <c>Cancel</c> clear instead.
    /// </summary>
    [Test]
    public void TheConnectionsDropDownCancelsAnOpeningThatFindsItEmpty()
    {
        var connections = new ToolStripMenuItem { Text = "Connections" };
        Own(NotificationAreaIcon.CreateMenu(connections, (_, _) => { }));
        ToolStripDropDown dropDown = connections.DropDown;

        Assume.That(dropDown.Items, Is.Empty);
        var opening = new CancelEventArgs();
        MethodInfo onOpening = typeof(ToolStripDropDown).GetMethod(
            "OnOpening", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(nameof(ToolStripDropDown), "OnOpening");

        onOpening.Invoke(dropDown, [opening]);

        Assert.That(opening.Cancel, Is.True, "an empty Connections drop-down was let open");
    }

    private ToolStripMenuItem OpenNotificationAreaMenu(ConnectionTreeModel? model, out bool opened)
    {
        // What the icon's right-click does before its menu opens; the icon itself would put a
        // real icon in the notification area.
        var connections = new ToolStripMenuItem { Text = "Connections" };
        new ConnectionsTreeToMenuItemsConverter().Refill(connections.DropDownItems, model);
        ContextMenuStrip menu = Own(NotificationAreaIcon.CreateMenu(connections, (_, _) => { }));
        Assume.That(WouldOpen(menu, () => menu.Show(Point.Empty)), Is.True,
                    "the notification area menu itself did not open");

        opened = WouldOpen(connections);
        return connections;
    }

    private static bool WouldOpen(ToolStripDropDownItem owner)
    {
        return WouldOpen(owner.DropDown, owner.ShowDropDown);
    }

    /// <summary>
    /// Opens <paramref name="dropDown"/> through <paramref name="open"/> and cancels it, and
    /// says whether it would have shown: its <c>Opening</c> ran, and nothing before this
    /// handler had cancelled it.
    /// </summary>
    private static bool WouldOpen(ToolStripDropDown dropDown, Action open)
    {
        bool wouldOpen = false;
        CancelEventHandler cancel = (_, e) =>
        {
            wouldOpen = !e.Cancel;
            e.Cancel = true;
        };
        dropDown.Opening += cancel;
        try
        {
            open();
        }
        finally
        {
            dropDown.Opening -= cancel;
        }

        return wouldOpen;
    }

    private T Own<T>(T disposable) where T : IDisposable
    {
        _owned.Add(disposable);
        return disposable;
    }
}
