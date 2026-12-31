using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;


namespace mRemoteUG.UI.Controls;

public interface IConnectionTree
{
    [DisallowNull]
    ConnectionTreeModel? ConnectionTreeModel { get; set; }

    ConnectionInfo? SelectedConnection { get; }

    RootNodeInfo GetRootConnectionNode();

    void InvokeExpand(object? model);

    void InvokeRebuildAll(bool preserveState);

    void ToggleExpansion(object? model);
}
