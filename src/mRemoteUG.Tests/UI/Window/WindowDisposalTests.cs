using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Window;

/// <summary>
/// What a window wires up outside its control tree, and so has to undo itself when it is
/// disposed: the connection tree's settings subscription and the Config window's context
/// menus (#355).
/// </summary>
/// <remarks>
/// The same family as the debounce timers of <see cref="DebounceTimerDisposalTests"/> (#352).
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class WindowDisposalTests
{
    [Test]
    public void AFilterSearchChangeAfterTheConnectionTreeWindowIsDisposedDoesNotReachIt()
    {
        bool original = Settings.Default.UseFilterSearch;
        Settings.Default.UseFilterSearch = false;
        var window = new ConnectionTreeWindow();
        try
        {
            window.ConnectionTree.ConnectionTreeModel = TreeModel();
            window.CreateControl();
            window.txtSearch.Text = "alph";
            bool filteringAtDispose = window.ConnectionTree.IsFiltering;

            window.Dispose();

            Assert.Multiple(() =>
            {
                Assert.That(filteringAtDispose, Is.False, "a plain search does not filter");
                // Turning filter search on would filter a live window's tree by its search text
                Assert.That(() => Settings.Default.UseFilterSearch = true, Throws.Nothing,
                    "the settings change itself");
                Assert.That(window.ConnectionTree.IsFiltering, Is.False,
                    "the disposed window's tree is left alone");
            });
        }
        finally
        {
            Settings.Default.UseFilterSearch = original;
            window.Dispose();
        }
    }

    /// <summary>The control for the test above: a live window does hear the change.</summary>
    [Test]
    public void AFilterSearchChangeReachesALiveConnectionTreeWindow()
    {
        bool original = Settings.Default.UseFilterSearch;
        Settings.Default.UseFilterSearch = false;
        var window = new ConnectionTreeWindow();
        try
        {
            window.ConnectionTree.ConnectionTreeModel = TreeModel();
            window.CreateControl();
            window.txtSearch.Text = "alph";

            Settings.Default.UseFilterSearch = true;

            Assert.That(window.ConnectionTree.IsFiltering, Is.True);
        }
        finally
        {
            Settings.Default.UseFilterSearch = original;
            window.Dispose();
        }
    }

    [Test]
    public void TheConfigWindowsContextMenusAreDisposedWithIt()
    {
        var window = new ConfigWindow();
        ContextMenuStrip propertyGridMenu = window.PropertyGridContextMenu;
        ContextMenuStrip iconsMenu = window.CMenIcons;

        window.Dispose();

        Assert.Multiple(() =>
        {
            Assert.That(propertyGridMenu.IsDisposed, Is.True, nameof(ConfigWindow.PropertyGridContextMenu));
            Assert.That(iconsMenu.IsDisposed, Is.True, nameof(ConfigWindow.CMenIcons));
        });
    }

    internal static ConnectionTreeModel TreeModel()
    {
        var model = new ConnectionTreeModel();
        var root = new RootNodeInfo(RootNodeType.Connection);
        var folder = new ContainerInfo { Name = "folder" };
        folder.AddChild(new ConnectionInfo { Name = "alpha" });
        root.AddChild(folder);
        model.AddRootNode(root);
        return model;
    }
}
