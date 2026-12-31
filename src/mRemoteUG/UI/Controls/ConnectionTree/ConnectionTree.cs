using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.Config.Putty;
using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
// ReSharper disable ArrangeAccessorOwnerBody

namespace mRemoteUG.UI.Controls;

public partial class ConnectionTree : TreeView, IConnectionTree
{
    private readonly ConnectionTreeDragAndDropHandler _dragAndDropHandler = new ConnectionTreeDragAndDropHandler();
    private readonly PuttySessionsManager _puttySessionsManager;
    private readonly StatusImageList _statusImageList = new StatusImageList();
    private readonly ConnectionTreeSearchTextFilter _connectionTreeSearchTextFilter =
        new ConnectionTreeSearchTextFilter();
    private bool _nodeInEditMode;
    private bool _allowEdit;
    private ConnectionContextMenu _contextMenu;
    private ConnectionTreeModel? _connectionTreeModel;

    public ConnectionInfo? SelectedConnection => SelectedNode?.Tag as ConnectionInfo;

    public NodeSearcher? NodeSearcher { get; private set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IConfirm<ConnectionInfo> NodeDeletionConfirmer { get; set; } = new AlwaysConfirmYes();

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IEnumerable<IConnectionTreePostSetupAction> PostSetupActions { get; set; } =
        Array.Empty<IConnectionTreePostSetupAction>();

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ITreeNodeClickHandler<ConnectionInfo> DoubleClickHandler { get; set; } = new TreeNodeCompositeClickHandler();

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ITreeNodeClickHandler<ConnectionInfo> SingleClickHandler { get; set; } = new TreeNodeCompositeClickHandler();

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ITreeNodeClickHandler<ConnectionInfo> MiddleClickHandler { get; set; } = new TreeNodeCompositeClickHandler();

    /// <summary>The node the middle button went down on; the click has to end on it too.</summary>
    private TreeNode? _middlePressed;

    /// <summary>
    /// The model object behind the selected node, if any.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ConnectionInfo? SelectedObject
    {
        get { return SelectedConnection; }
        set { SelectObject(value); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [DisallowNull]
    public ConnectionTreeModel? ConnectionTreeModel
    {
        get { return _connectionTreeModel; }
        set
        {
            if (_connectionTreeModel == value)
            {
                return;
            }

            UnregisterModelUpdateHandlers(_connectionTreeModel);
            _connectionTreeModel = value;
            PopulateTreeView(value);
        }
    }

    public ConnectionTree()
        : this(PuttySessionsManager.Instance)
    {
    }

    /// <remarks>
    /// Takes the manager only so the tests can give the tree one of their own, reading a
    /// scratch registry key; the application always uses <see cref="PuttySessionsManager.Instance"/>.
    /// </remarks>
    internal ConnectionTree(PuttySessionsManager puttySessionsManager)
    {
        _puttySessionsManager = puttySessionsManager;
        SetupConnectionTreeView();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // The manager outlives the tree.
            UnregisterModelUpdateHandlers(_connectionTreeModel);
            _statusImageList?.Dispose();
            DisposeDragDrop();
        }
        base.Dispose(disposing);

        // Control.Dispose leaves ContextMenuStrip alone. Disposed after the tree, whose
        // teardown can still change the selection and so the menu's items.
        if (disposing)
        {
            _contextMenu.Dispose();
        }
    }


    #region ConnectionTree Setup
    /// <summary>The node indent at 96 DPI, which is what the designer used to hardcode.</summary>
    private const int LogicalIndent = 19;

    /// <summary>
    /// Keeps the node icons and the indent in step with the DPI the tree is being drawn at.
    /// </summary>
    /// <remarks>
    /// Re-assigning <see cref="TreeView.ImageList"/> is the part that matters for the icons: a
    /// TreeView re-measures its rows only when the property is set, not when the list it
    /// already holds changes size.
    /// <para>
    /// <see cref="TreeView.ItemHeight"/> is deliberately never set. Left alone it is derived
    /// from the font and the image list - measured at 18 for a 9pt font, 34 for 18pt, and 32
    /// when a 32px image list is attached - so it follows a DPI change for free. Set once, it
    /// sticks: the designer pinned it to 18 and rows stayed 18 pixels tall while the font grew
    /// to 36, which is what made the connection list look unscaled at 200%.
    /// </para>
    /// <para>
    /// <see cref="TreeView.Indent"/> is the opposite case and has to be done by hand. It is
    /// derived from nothing, and measured it does not move for either a font change or a DPI
    /// change.
    /// </para>
    /// </remarks>
    protected override void RescaleConstantsForDpi(int deviceDpiOld, int deviceDpiNew)
    {
        base.RescaleConstantsForDpi(deviceDpiOld, deviceDpiNew);
        ApplyDpiMetrics(deviceDpiNew);
    }

    private void ApplyDpiMetrics(int dpi)
    {
        _statusImageList.RescaleForDpi(dpi);
        ImageList = _statusImageList.ImageList;
        Indent = DpiScaling.Scale(LogicalIndent, dpi);
    }

    [MemberNotNull(nameof(_contextMenu), nameof(_dropSink))]
    private void SetupConnectionTreeView()
    {
        ApplyDpiMetrics(DeviceDpi);
        _contextMenu = new ConnectionContextMenu(this);
        ContextMenuStrip = _contextMenu;
        SetupDragDrop();
        SetEventHandlers();
    }

    private void SetEventHandlers()
    {
        AfterCollapse += (sender, args) => SyncExpansionToModel(args.Node, false);
        AfterExpand += (sender, args) => SyncExpansionToModel(args.Node, true);
        AfterSelect += TvConnections_AfterSelect;
        NodeMouseClick += OnNodeMouseClick;
        NodeMouseDoubleClick += OnNodeMouseDoubleClick;
        BeforeLabelEdit += OnBeforeLabelEdit;
        AfterLabelEdit += OnAfterLabelEdit;
    }

    /// <summary>
    /// Mirrors a user-driven expand or collapse back onto the model, which is where
    /// expansion state is persisted. Suppressed while the tree rebuilds itself, so a
    /// transient search cannot pollute the saved connections file.
    /// </summary>
    private void SyncExpansionToModel(TreeNode? node, bool expanded)
    {
        if (_suppressExpansionSync)
        {
            return;
        }

        if (node?.Tag is ContainerInfo container)
        {
            container.IsExpanded = expanded;
        }
    }

    private void PopulateTreeView(ConnectionTreeModel newModel)
    {
        RegisterModelUpdateHandlers(newModel);
        NodeSearcher = new NodeSearcher(newModel);
        RebuildAll(false);
        ExecutePostSetupActions();
    }

    private void RegisterModelUpdateHandlers(ConnectionTreeModel newModel)
    {
        _puttySessionsManager.PuttySessionsRefreshed += OnPuttySessionsRefreshed;
        newModel.CollectionChanged += HandleCollectionChanged;
        newModel.PropertyChanged += HandleCollectionPropertyChanged;
    }

    private void UnregisterModelUpdateHandlers(ConnectionTreeModel? oldConnectionTreeModel)
    {
        _puttySessionsManager.PuttySessionsRefreshed -= OnPuttySessionsRefreshed;

        if (oldConnectionTreeModel == null)
        {
            return;
        }

        oldConnectionTreeModel.CollectionChanged -= HandleCollectionChanged;
        oldConnectionTreeModel.PropertyChanged -= HandleCollectionPropertyChanged;
    }

    internal void OnPuttySessionsRefreshed(object? sender, EventArgs args)
    {
        // Raised on the UI thread since ADR-0033 marshalled the PuTTY Profile refresh there,
        // but still guarded: AddSessions is also called directly when connections load.
        InvokeIfRequired(RefreshPuttyRoots);
    }

    private void RefreshPuttyRoots()
    {
        ConnectionTreeModel? model = ConnectionTreeModel;
        if (model == null)
        {
            return;
        }

        // The manager keeps a PuTTY root only once it has a profile, and the model gets the
        // roots only when connections load, so a first profile saved later brings a root the
        // model has never seen. Added the way LoadConnections adds them.
        var newRoots = _puttySessionsManager.RootPuttySessionsNodes
            .Where(root => !model.RootNodes.Contains(root))
            .ToList();
        if (newRoots.Count > 0)
        {
            model.RootNodes.AddRange(newRoots);
            RebuildAll(true);
            return;
        }

        foreach (RootPuttySessionsNodeInfo puttyRoot in GetRootPuttyNodes().ToList())
        {
            RebuildChildren(puttyRoot);
        }
    }

    private void HandleCollectionPropertyChanged(object? sender, PropertyChangedEventArgs propertyChangedEventArgs)
    {
        string? property = propertyChangedEventArgs.PropertyName;
        if (property != nameof(ConnectionInfo.Name)
            && property != nameof(ConnectionInfo.Description)
            && property != nameof(ConnectionInfo.Hostname)
            && property != nameof(ConnectionInfo.OpenConnections)
            && property != nameof(ConnectionInfo.Icon))
        {
            return;
        }

        if (!(sender is ConnectionInfo senderAsConnectionInfo))
        {
            return;
        }

        InvokeIfRequired(() =>
        {
            if (_nodeMap.TryGetValue(senderAsConnectionInfo, out TreeNode? node))
            {
                ApplyNodeState(node, senderAsConnectionInfo);
            }

            // The search filter matches on these three, so an edit can change what it shows,
            // also for a connection it has hidden and the tree has no node for.
            if (IsFiltering
                && (property == nameof(ConnectionInfo.Name)
                    || property == nameof(ConnectionInfo.Description)
                    || property == nameof(ConnectionInfo.Hostname)))
            {
                if (_nodeInEditMode)
                {
                    // a rename from the tree: OnAfterLabelEdit refreshes once, afterwards
                    PostFilterRefresh();
                }
                else
                {
                    UpdateFiltering();
                }
            }
        });
    }

    private void ExecutePostSetupActions()
    {
        foreach (IConnectionTreePostSetupAction action in PostSetupActions)
        {
            action.Execute(this);
        }
    }
    #endregion

    #region ConnectionTree Behavior
    public RootNodeInfo GetRootConnectionNode()
    {
        ConnectionTreeModel model = ConnectionTreeModel
            ?? throw new InvalidOperationException("The tree has no connections loaded.");
        return (RootNodeInfo)model.RootNodes.First(item => item is RootNodeInfo);
    }

    /// <summary>
    /// Marshals to the UI thread only when there is a handle to marshal to, so the
    /// same code path works in tests where the control is never shown.
    /// </summary>
    private void InvokeIfRequired(Action action)
    {
        if (IsHandleCreated && InvokeRequired)
        {
            Invoke((Delegate)action);
        }
        else
        {
            action();
        }
    }

    public void InvokeExpand(object? model)
    {
        InvokeIfRequired(() => Expand(model));
    }

    public void InvokeRebuildAll(bool preserveState)
    {
        InvokeIfRequired(() => RebuildAll(preserveState));
    }

    public IEnumerable<RootPuttySessionsNodeInfo> GetRootPuttyNodes()
    {
        return ConnectionTreeModel?.RootNodes.OfType<RootPuttySessionsNodeInfo>()
               ?? Enumerable.Empty<RootPuttySessionsNodeInfo>();
    }

    public void SelectObject(ConnectionInfo? model, bool ensureVisible = false)
    {
        if (model == null)
        {
            SelectedNode = null;
            ApplyMenuRulesToSelection();
            return;
        }

        if (!_nodeMap.TryGetValue(model, out TreeNode? node))
        {
            return;
        }

        SelectedNode = node;
        ApplyMenuRulesToSelection();
        if (ensureVisible)
        {
            EnsureModelVisible(model);
        }
    }

    public void EnsureModelVisible(ConnectionInfo? model)
    {
        if (model == null || !IsHandleCreated)
        {
            return;
        }

        if (_nodeMap.TryGetValue(model, out TreeNode? node))
        {
            node.EnsureVisible();
        }
    }

    /// <summary>
    /// Selects a search match and opens the folders above it on screen, without saving that
    /// they are open: a search must not change the connections file, as with
    /// <see cref="SyncExpansionToModel"/> during a filter (#481).
    /// </summary>
    /// <remarks>
    /// Not through <see cref="Expand"/>, which writes the model. Selecting a node in a closed
    /// folder opens the folders above it natively, raising AfterExpand for each, and scrolling
    /// to it does the same, so both run with the write-back suppressed.
    /// </remarks>
    public void RevealSearchMatch(ConnectionInfo match)
    {
        _suppressExpansionSync = true;
        try
        {
            SelectObject(match, true);
        }
        finally
        {
            _suppressExpansionSync = false;
        }
    }

    public void Expand(object? model)
    {
        SetExpansion(model, true);
    }

    public void Collapse(object? model)
    {
        SetExpansion(model, false);
    }

    public void ToggleExpansion(object? model)
    {
        if (!(model is ConnectionInfo connectionInfo) || !_nodeMap.TryGetValue(connectionInfo, out TreeNode? node))
        {
            return;
        }

        SetExpansion(model, !node.IsExpanded);
    }

    private void SetExpansion(object? model, bool expanded)
    {
        if (!(model is ConnectionInfo connectionInfo) || !_nodeMap.TryGetValue(connectionInfo, out TreeNode? node))
        {
            return;
        }

        // AfterExpand/AfterCollapse do not fire without a handle, so the model side is
        // written explicitly rather than through the event
        if (expanded)
        {
            node.Expand();
        }
        else
        {
            node.Collapse();
        }

        if (connectionInfo is ContainerInfo container)
        {
            container.IsExpanded = expanded;
        }
    }

    /// <summary>
    /// Expands every folder. Hides TreeView.ExpandAll, which is not virtual, so the
    /// model is kept in step.
    /// </summary>
    public new void ExpandAll()
    {
        base.ExpandAll();
        SyncAllExpansionToModel(true);
    }

    public new void CollapseAll()
    {
        base.CollapseAll();
        SyncAllExpansionToModel(false);
    }

    private void SyncAllExpansionToModel(bool expanded)
    {
        foreach (ContainerInfo container in _nodeMap.Keys.OfType<ContainerInfo>().ToList())
        {
            container.IsExpanded = expanded;
        }
    }

    public void AddConnection()
    {
        try
        {
            AddNode(new ConnectionInfo());
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("UI.Window.Tree.AddConnection() failed.", ex);
        }
    }

    public void AddFolder()
    {
        try
        {
            AddNode(new ContainerInfo());
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(Language.strErrorAddFolderFailed, ex);
        }
    }

    private void AddNode(ConnectionInfo newNode)
    {
        if (SelectedConnection?.GetTreeNodeType() == TreeNodeType.PuttyRoot
            || SelectedConnection?.GetTreeNodeType() == TreeNodeType.PuttySession)
        {
            return;
        }

        // the new node will survive filtering if filtering is active
        _connectionTreeSearchTextFilter.SpecialInclusionList.Add(newNode);

        // use root node if no node is selected
        ConnectionInfo parentNode = SelectedConnection ?? GetRootConnectionNode();
        DefaultConnectionInfo.Instance.SaveTo(newNode);
        DefaultConnectionInheritance.Instance.SaveTo(newNode.Inheritance);
        var selectedContainer = parentNode as ContainerInfo;
        ContainerInfo? parent = selectedContainer ?? parentNode.Parent;
        newNode.SetParent(parent);
        Expand(parent);
        SelectObject(newNode, true);
        BeginRenamingSelectedNode();
    }

    public void DuplicateSelectedNode()
    {
        ConnectionInfo? selected = SelectedConnection;
        if (selected == null)
        {
            return;
        }

        TreeNodeType selectedNodeType = selected.GetTreeNodeType();
        if (selectedNodeType != TreeNodeType.Connection && selectedNodeType != TreeNodeType.Container)
        {
            return;
        }

        // Every connection and folder in the tree sits under a root, so this holds.
        ContainerInfo? parent = selected.Parent;
        if (parent == null)
        {
            return;
        }

        ConnectionInfo newNode = selected.Clone();
        // AddChildBelow makes parent the new node's parent.
        parent.AddChildBelow(newNode, selected);
        parent.SetChildBelow(newNode, selected);
    }

    public void RenameSelectedNode()
    {
        BeginRenamingSelectedNode();
    }

    private void BeginRenamingSelectedNode()
    {
        // label editing needs a created handle; in tests there is none
        if (SelectedNode == null || !IsHandleCreated)
        {
            return;
        }

        _allowEdit = true;
        SelectedNode.BeginEdit();
    }

    public void DeleteSelectedNode()
    {
        // With nothing selected this was already a no-op: the confirmer said no, or said yes
        // and DeleteNode ignored the null.
        ConnectionInfo? selected = SelectedConnection;
        if (selected == null || selected is RootNodeInfo || selected is PuttySessionInfo)
        {
            return;
        }

        if (!NodeDeletionConfirmer.Confirm(selected))
        {
            return;
        }

        ConnectionTreeModel.DeleteNode(selected);
    }

    public void SortRecursive(ConnectionInfo? sortTarget, ListSortDirection sortDirection)
    {
        if (sortTarget == null)
        {
            sortTarget = GetRootConnectionNode();
        }

        // A using, so an exception while sorting cannot leave every later save deferred.
        using IDisposable batchedSaves = Runtime.ConnectionsService.BatchedSavingContext();

        var sortTargetAsContainer = sortTarget as ContainerInfo;
        if (sortTargetAsContainer != null)
        {
            sortTargetAsContainer.SortRecursive(sortDirection);
        }
        else
        {
            // sortTarget is not a folder, so it came from the selection, which has a parent.
            SelectedConnection?.Parent?.SortRecursive(sortDirection);
        }
    }

    /// <summary>
    /// Works out which context menu items the selection allows. The items' shortcut keys fire
    /// without the menu being opened, and WinForms skips a disabled item's shortcut, so this is
    /// what keeps the keyboard to the menu's rules (#169).
    /// </summary>
    /// <remarks>
    /// <see cref="TreeView.AfterSelect"/> alone does not cover every change: it is not raised
    /// when the selection becomes null, when <see cref="TreeView.SelectedNode"/> is set before
    /// the handle exists, or while a rebuild clears the nodes. Those paths call this too.
    /// </remarks>
    private void ApplyMenuRulesToSelection()
    {
        _contextMenu.ShowHideMenuItems();
    }

    private void TvConnections_AfterSelect(object? sender, TreeViewEventArgs e)
    {
        ApplyMenuRulesToSelection();
        try
        {
            AppWindows.ConfigForm.SelectedTreeNode = SelectedConnection;
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(
                "tvConnections_AfterSelect (UI.Window.ConnectionTreeWindow) failed",
                ex);
        }
    }

    private void OnNodeMouseDoubleClick(object? sender, TreeNodeMouseClickEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (!(e.Node?.Tag is ConnectionInfo clickedNode))
        {
            return;
        }

        DoubleClickHandler.Execute(clickedNode);
    }

    private void OnNodeMouseClick(object? sender, TreeNodeMouseClickEventArgs e)
    {
        // TreeView does not select on right-click, so the context menu would otherwise
        // act on whatever was selected before
        if (e.Button == MouseButtons.Right)
        {
            SelectedNode = e.Node;
            return;
        }

        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (!(e.Node?.Tag is ConnectionInfo clickedNode))
        {
            return;
        }

        SingleClickHandler.Execute(clickedNode);
    }

    /// <remarks>A TreeView raises its own click event for the left and the right button only.</remarks>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _middlePressed = e.Button == MouseButtons.Middle ? GetNodeAt(e.Location) : null;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        TreeNode? pressed = _middlePressed;
        _middlePressed = null;
        if (e.Button == MouseButtons.Middle && pressed?.Tag is ConnectionInfo clickedNode
            && pressed == GetNodeAt(e.Location))
        {
            // The click may have come from the config grid or the search box.
            Focus();
            MiddleClickHandler.Execute(clickedNode);
        }
    }

    private void OnBeforeLabelEdit(object? sender, NodeLabelEditEventArgs e)
    {
        if (_nodeInEditMode)
        {
            return;
        }

        if (!_allowEdit || SelectedConnection is PuttySessionInfo || SelectedConnection is RootPuttySessionsNodeInfo)
        {
            e.CancelEdit = true;
            return;
        }

        _nodeInEditMode = true;
        _contextMenu.DisableShortcutKeys();
    }

    private void OnAfterLabelEdit(object? sender, NodeLabelEditEventArgs e)
    {
        if (!_nodeInEditMode)
        {
            return;
        }

        try
        {
            // an empty label would blank the node text while RenameNode rejects it
            // The label being edited is the selected node's (BeginRenamingSelectedNode).
            ConnectionInfo? selected = SelectedConnection;
            if (string.IsNullOrEmpty(e.Label) || selected == null)
            {
                e.CancelEdit = true;

                // Esc gives a null label. A new node kept visible for its rename (AddNode)
                // must not keep passing the filter once the rename is over.
                _connectionTreeSearchTextFilter.SpecialInclusionList.Clear();
                PostFilterRefresh();
                return;
            }

            // The property change updates the node's text and icon in place. The tree's
            // order is the model's, which a rename does not change, so nothing moves and
            // nothing needs rebuilding unless a filter has to be re-applied (#385).
            ConnectionTreeModel.RenameNode(selected, e.Label);
            // ensures that if we are filtering and a new item is added that does not
            // match the filter, it will be filtered out
            _connectionTreeSearchTextFilter.SpecialInclusionList.Clear();
            PostFilterRefresh();
            AppWindows.ConfigForm.SelectedTreeNode = SelectedConnection;
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(
                "tvConnections_AfterLabelEdit (UI.Window.ConnectionTreeWindow) failed",
                ex);
        }
        finally
        {
            _contextMenu.EnableShortcutKeys();
            _nodeInEditMode = false;
            _allowEdit = false;
        }
    }
    #endregion
}
