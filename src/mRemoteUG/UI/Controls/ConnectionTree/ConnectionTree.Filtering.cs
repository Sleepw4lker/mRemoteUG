using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Tree;

namespace mRemoteUG.UI.Controls;

/// <summary>
/// Search filtering. ObjectListView filtered rows itself; a TreeView has no such
/// notion, so a filtered tree is simply rebuilt from the set of nodes the filter
/// leaves visible.
/// </summary>
public partial class ConnectionTree
{
    private bool _useFiltering;
    private IConnectionTreeNodeFilter? _modelFilter;
    private bool _filterRefreshPending;

    /// <summary>
    /// Master switch for filtering, driven by the UseFilterSearch setting.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool UseFiltering
    {
        get { return _useFiltering; }
        set
        {
            if (_useFiltering == value)
            {
                return;
            }

            _useFiltering = value;
            UpdateFiltering();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IConnectionTreeNodeFilter? ModelFilter
    {
        get { return _modelFilter; }
        set
        {
            if (ReferenceEquals(_modelFilter, value))
            {
                return;
            }

            _modelFilter = value;
            UpdateFiltering();
        }
    }

    [MemberNotNullWhen(true, nameof(ModelFilter))]
    public bool IsFiltering => UseFiltering && ModelFilter != null;

    /// <summary>
    /// Every model currently represented in the tree. While filtering this is the
    /// matches plus the ancestors retained to reach them.
    /// </summary>
    public IEnumerable<ConnectionInfo> FilteredObjects => _nodeMap.Keys.ToArray();

    /// <summary>
    /// Filters tree items based on the given <paramref name="filterText"/>.
    /// </summary>
    /// <param name="filterText">The text to filter by</param>
    public void ApplyFilter(string filterText)
    {
        _connectionTreeSearchTextFilter.FilterText = filterText;
        _useFiltering = true;
        _modelFilter = _connectionTreeSearchTextFilter;
        UpdateFiltering();
    }

    /// <summary>
    /// Removes all item filtering from the connection tree
    /// </summary>
    public void RemoveFilter()
    {
        _useFiltering = false;
        _modelFilter = null;
        UpdateFiltering();
    }

    public void UpdateFiltering()
    {
        RebuildAll(true);
    }

    /// <summary>
    /// Re-applies the filter once the current message has been handled, for a rename made
    /// in the tree. Rebuilding from inside TVN_ENDLABELEDIT would destroy the node the native
    /// control is still finishing the edit of, and a rename raises up to two property changes
    /// before the label edit asks again; queued requests give one rebuild (#385).
    /// </summary>
    private void PostFilterRefresh()
    {
        if (!IsFiltering || _filterRefreshPending)
        {
            return;
        }

        if (!IsHandleCreated)
        {
            UpdateFiltering();
            return;
        }

        _filterRefreshPending = true;
        BeginInvoke((Delegate)new Action(RunPostedFilterRefresh));
    }

    private void RunPostedFilterRefresh()
    {
        _filterRefreshPending = false;
        if (IsDisposed || !IsFiltering)
        {
            return;
        }

        UpdateFiltering();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        // Whether a queued callback outlives the handle is WinForms' business; at worst
        // forgetting it here costs one extra rebuild, where keeping the flag could block
        // every later refresh.
        _filterRefreshPending = false;
        base.OnHandleDestroyed(e);
    }

    /// <summary>
    /// The set of models a rebuild should include, or null when unfiltered.
    /// </summary>
    private HashSet<ConnectionInfo>? CurrentVisibleSet()
    {
        if (!IsFiltering || ConnectionTreeModel == null)
        {
            return null;
        }

        return ConnectionTreeFilterEvaluator.VisibleNodes(ConnectionTreeModel.RootNodes, ModelFilter);
    }
}
