using System.Reflection;

using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Tools;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.Tools;

/// <summary>
/// A connections menu rebuilt on every open disposes the one it replaces.
/// </summary>
/// <remarks>
/// The notification area's Connections menu rebuilds the whole tree through
/// <see cref="ConnectionsTreeToMenuItemsConverter.Refill"/> each time it opens.
/// <c>DropDownItems.Clear()</c> disposes nothing, so every open used to
/// leave one menu item per connection behind, and one drop-down window per folder.
/// <para>
/// The images are a different matter: they come from the glyph cache, which hands the same
/// bitmap to every caller, so they must survive the rebuild.
/// </para>
/// <para>
/// An empty folder, the root included, holds one disabled "(No connections)" entry (#467).
/// </para>
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ConnectionsTreeToMenuItemsConverterTests
{
    private static readonly string[] s_expectedMenu = { "Connections", "folder", "inside", "top" };
    private static readonly string[] s_emptyThenTop = { "empty", "top" };

    internal static ConnectionTreeModel ModelWithAFolder()
    {
        var root = new RootNodeInfo(RootNodeType.Connection) { Name = "Connections" };
        var folder = new ContainerInfo { Name = "folder" };
        folder.AddChild(new ConnectionInfo { Name = "inside" });
        root.AddChild(folder);
        root.AddChild(new ConnectionInfo { Name = "top" });
        var model = new ConnectionTreeModel();
        model.AddRootNode(root);
        return model;
    }

    /// <summary>
    /// Every item of the menu, at every depth.
    /// </summary>
    internal static List<ToolStripMenuItem> AllItems(ToolStripItemCollection items)
    {
        var all = new List<ToolStripMenuItem>();
        foreach (ToolStripMenuItem item in items.OfType<ToolStripMenuItem>())
        {
            all.Add(item);
            all.AddRange(AllItems(item.DropDownItems));
        }

        return all;
    }

    [Test]
    public void RefillingDisposesTheItemsAndSubmenusItReplaces()
    {
        using var owner = new ToolStripMenuItem("Connections");
        var converter = new ConnectionsTreeToMenuItemsConverter();
        ConnectionTreeModel model = ModelWithAFolder();

        converter.Refill(owner.DropDownItems, model);
        List<ToolStripMenuItem> first = AllItems(owner.DropDownItems);
        var firstSubmenus = first.Where(i => i.HasDropDownItems).Select(i => i.DropDown).ToList();

        converter.Refill(owner.DropDownItems, model);

        Assert.Multiple(() =>
        {
            Assert.That(first, Has.Count.EqualTo(4), "root, folder, inside, top");
            Assert.That(firstSubmenus, Has.Count.EqualTo(2), "root and folder");
            Assert.That(first.Where(i => !i.IsDisposed).Select(i => i.Text), Is.Empty,
                        "items of the first menu outlived the rebuild");
            Assert.That(firstSubmenus.Count(d => !d.IsDisposed), Is.Zero,
                        "drop-down windows of the first menu outlived the rebuild");
            Assert.That(AllItems(owner.DropDownItems).Select(i => i.Text),
                        Is.EqualTo(s_expectedMenu),
                        "the rebuilt menu has different content");
        });
    }

    [Test]
    public void RefillingLeavesTheSharedGlyphsAlone()
    {
        using var owner = new ToolStripMenuItem("Connections");
        var converter = new ConnectionsTreeToMenuItemsConverter();
        ConnectionTreeModel model = ModelWithAFolder();

        converter.Refill(owner.DropDownItems, model);
        Image[] images = AllItems(owner.DropDownItems).Select(i => i.Image).OfType<Image>().ToArray();
        converter.Refill(owner.DropDownItems, model);

        Assert.Multiple(() =>
        {
            Assert.That(images, Is.Not.Empty);
            foreach (Image image in images)
            {
                Assert.That(() => image.Width, Throws.Nothing,
                            "a glyph from the shared cache was disposed with its menu item");
            }
        });
    }

    [Test]
    public void RefillingWithNoTreeEmptiesAndDisposes()
    {
        using var owner = new ToolStripMenuItem("Connections");
        var converter = new ConnectionsTreeToMenuItemsConverter();
        converter.Refill(owner.DropDownItems, ModelWithAFolder());
        List<ToolStripMenuItem> first = AllItems(owner.DropDownItems);

        converter.Refill(owner.DropDownItems, null);

        Assert.Multiple(() =>
        {
            Assert.That(owner.DropDownItems, Is.Empty);
            Assert.That(first.Count(i => !i.IsDisposed), Is.Zero);
        });
    }

    /// <summary>
    /// The root, with an empty folder and a connection beside it.
    /// </summary>
    internal static ConnectionTreeModel ModelWithAnEmptyFolder()
    {
        var root = new RootNodeInfo(RootNodeType.Connection) { Name = "Connections" };
        root.AddChild(new ContainerInfo { Name = "empty" });
        root.AddChild(new ConnectionInfo { Name = "top" });
        var model = new ConnectionTreeModel();
        model.AddRootNode(root);
        return model;
    }

    /// <summary>
    /// An empty connections file, or "Start without connections": the root and nothing in it.
    /// </summary>
    internal static ConnectionTreeModel EmptyModel()
    {
        var model = new ConnectionTreeModel();
        model.AddRootNode(new RootNodeInfo(RootNodeType.Connection) { Name = "Connections" });
        return model;
    }

    /// <summary>
    /// An empty folder is a submenu holding one disabled "(No connections)" entry, not a dead
    /// item that looks clickable (#467).
    /// </summary>
    [Test]
    public void AnEmptyRootIsASubmenuWithOnePlaceholder()
    {
        using var owner = new ToolStripMenuItem("Connections");

        new ConnectionsTreeToMenuItemsConverter().Refill(owner.DropDownItems, EmptyModel());

        ToolStripMenuItem root = owner.DropDownItems.OfType<ToolStripMenuItem>().Single();
        AssertIsPlaceholderSubmenu(root);
    }

    [Test]
    public void AnEmptyFolderInATreeIsASubmenuWithOnePlaceholder()
    {
        using var owner = new ToolStripMenuItem("Connections");

        new ConnectionsTreeToMenuItemsConverter().Refill(owner.DropDownItems, ModelWithAnEmptyFolder());

        ToolStripMenuItem root = owner.DropDownItems.OfType<ToolStripMenuItem>().Single();
        ToolStripMenuItem empty = root.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "empty");
        Assert.Multiple(() =>
        {
            AssertIsPlaceholderSubmenu(empty);
            Assert.That(root.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text),
                        Is.EqualTo(s_emptyThenTop),
                        "the root holds something, so it has no placeholder of its own");
        });
    }

    [Test]
    public void AFolderWithConnectionsHasNoPlaceholder()
    {
        using var owner = new ToolStripMenuItem("Connections");

        new ConnectionsTreeToMenuItemsConverter().Refill(owner.DropDownItems, ModelWithAFolder());

        Assert.That(AllItems(owner.DropDownItems).Select(i => i.Text),
                    Is.EqualTo(s_expectedMenu));
    }

    /// <summary>
    /// The placeholder is not wired to the click handler, so neither menu can act on it; a
    /// connection still is.
    /// </summary>
    [Test]
    public void OnlyAConnectionReachesTheClickHandler()
    {
        using var owner = new ToolStripMenuItem("Connections");
        var clicked = new List<object?>();
        var converter = new ConnectionsTreeToMenuItemsConverter
        {
            MouseUpEventHandler = (sender, _) => clicked.Add(sender)
        };
        converter.Refill(owner.DropDownItems, ModelWithAnEmptyFolder());
        ToolStripMenuItem root = owner.DropDownItems.OfType<ToolStripMenuItem>().Single();
        ToolStripItem placeholder = root.DropDownItems.OfType<ToolStripMenuItem>()
                                        .Single(i => i.Text == "empty").DropDownItems[0];
        ToolStripItem connection = root.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "top");

        LeftMouseUp(placeholder);
        LeftMouseUp(connection);

        Assert.That(clicked, Is.EqualTo(new object[] { connection }));
    }

    /// <summary>Raises <see cref="ToolStripItem.MouseUp"/> as a left click would.</summary>
    /// <remarks>
    /// Through the private call a real click ends in: <c>OnMouseUp</c> does not raise the event
    /// itself, and <c>HandleMouseUp</c> raises it only for the item the mouse went down on.
    /// </remarks>
    internal static void LeftMouseUp(ToolStripItem item)
    {
        object key = typeof(ToolStripItem).GetField("s_mouseUpEvent", BindingFlags.Static | BindingFlags.NonPublic)
                         ?.GetValue(null)
                     ?? throw new MissingFieldException(nameof(ToolStripItem), "s_mouseUpEvent");
        MethodInfo raise = typeof(ToolStripItem).GetMethod(
            "RaiseMouseEvent", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(nameof(ToolStripItem), "RaiseMouseEvent");
        raise.Invoke(item, [key, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0)]);
    }

    internal static void AssertIsPlaceholderSubmenu(ToolStripMenuItem folder)
    {
        Assert.That(folder.HasDropDownItems, Is.True, $"\"{folder.Text}\" has no submenu");
        ToolStripItem[] items = folder.DropDownItems.Cast<ToolStripItem>().ToArray();
        Assert.That(items, Has.Length.EqualTo(1), $"\"{folder.Text}\" holds more than the placeholder");
        Assert.Multiple(() =>
        {
            Assert.That(items[0].Text, Is.EqualTo(Language.strNoConnections));
            Assert.That(items[0].Enabled, Is.False, "the placeholder can take a click");
            Assert.That(items[0].Tag, Is.Null, "the placeholder carries a node a click handler could open");
        });
    }
}
