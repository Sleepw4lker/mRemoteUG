using mRemoteUG.App;
using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Tree;
using mRemoteUG.UI;


namespace mRemoteUG.Tools;

public class ConnectionsTreeToMenuItemsConverter
{
    public MouseEventHandler? MouseUpEventHandler { get; set; }

    /// <summary>
    /// Replaces the contents of <paramref name="items"/> with a menu of the connection tree,
    /// or empties it when there is no tree.
    /// </summary>
    /// <remarks>
    /// The notification area's Connections menu rebuilds its whole tree like this every time
    /// it opens.
    /// <c>Clear()</c> alone disposes nothing, so each open used to leave the previous menu
    /// behind: an item per connection and a drop-down window per folder. The images are
    /// shared glyphs and stay.
    /// </remarks>
    public void Refill(ToolStripItemCollection items, ConnectionTreeModel? connectionTreeModel)
    {
        ToolStripItems.ClearAndDisposeTree(items);
        if (connectionTreeModel == null)
        {
            return;
        }

        // ReSharper disable once CoVariantArrayConversion
        items.AddRange(CreateToolStripDropDownItems(connectionTreeModel).ToArray());
    }

    public IEnumerable<ToolStripDropDownItem> CreateToolStripDropDownItems(ConnectionTreeModel connectionTreeModel)
    {
        List<ContainerInfo> rootNodes = connectionTreeModel.RootNodes;
        return CreateToolStripDropDownItems(rootNodes);
    }

    public IEnumerable<ToolStripDropDownItem> CreateToolStripDropDownItems(IEnumerable<ConnectionInfo> nodes)
    {
        var dropDownList = new List<ToolStripDropDownItem>();
        try
        {
            dropDownList.AddRange(nodes.Select(CreateMenuItem));
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("frmMain.AddNodeToMenu() failed", ex);
        }
        return dropDownList;
    }

    private void AddSubMenuNodes(IEnumerable<ConnectionInfo> nodes, ToolStripDropDownItem toolStripMenuItem)
    {
        foreach (ConnectionInfo connectionInfo in nodes)
        {
            ToolStripDropDownItem newItem = CreateMenuItem(connectionInfo);
            toolStripMenuItem.DropDownItems.Add(newItem);
        }
    }

    /// <summary>
    /// The one entry of an empty folder's submenu, the root's included.
    /// </summary>
    /// <remarks>
    /// Without it an empty folder was a plain item with a folder icon and no submenu arrow,
    /// which looked clickable and did nothing, because both menus' click handlers ignore
    /// folders on purpose (#467). It is disabled, carries no node in its <c>Tag</c> and is not
    /// wired to <see cref="MouseUpEventHandler"/>, so nothing can open from it.
    /// </remarks>
    private static ToolStripMenuItem CreatePlaceholder()
    {
        return new ToolStripMenuItem
        {
            Text = Language.strNoConnections,
            Enabled = false
        };
    }

    private ToolStripDropDownItem CreateMenuItem(ConnectionInfo node)
    {
        var menuItem = new ToolStripMenuItem
        {
            Text = node.Name,
            Tag = node
        };

        var nodeAsContainer = node as ContainerInfo;
        if (nodeAsContainer != null)
        {
            menuItem.Image = Resources.Folder;
            menuItem.Tag = nodeAsContainer;
            AddSubMenuNodes(nodeAsContainer.Children, menuItem);
            if (nodeAsContainer.Children.Count == 0)
            {
                menuItem.DropDownItems.Add(CreatePlaceholder());
            }
        }
        else if (node.GetTreeNodeType() == TreeNodeType.PuttySession)
        {
            menuItem.Image = Resources.PuttySessions;
            menuItem.Tag = node;
        }
        else if (node.GetTreeNodeType() == TreeNodeType.Connection)
        {
            menuItem.Image = node.OpenConnections.Count > 0 ? Resources.Play : Resources.Pause;
            menuItem.Tag = node;
        }

        menuItem.MouseUp += MouseUpEventHandler;
        return menuItem;
    }
}
