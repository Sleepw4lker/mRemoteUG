using System.Collections.Specialized;
using System.ComponentModel;

using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Security;
using mRemoteUG.Tree.Root;


namespace mRemoteUG.Tree;

public sealed class ConnectionTreeModel : INotifyCollectionChanged, INotifyPropertyChanged
{
    public List<ContainerInfo> RootNodes { get; } = new List<ContainerInfo>();

    /// <summary>
    /// The cryptography of the file this tree was read from or last saved to, or null for a tree
    /// that has been neither. A save keeps the file's format and, for 3.0, its file key, so it
    /// derives nothing (ADR-0051); a tree without one is a new file and follows the settings.
    /// </summary>
    public IConnectionsFileCryptography? FileCryptography { get; set; }

    public void AddRootNode(ContainerInfo rootNode)
    {
        if (RootNodes.Contains(rootNode))
        {
            return;
        }

        RootNodes.Add(rootNode);
        rootNode.CollectionChanged += RaiseCollectionChangedEvent;
        rootNode.PropertyChanged += RaisePropertyChangedEvent;
        RaiseCollectionChangedEvent(
            this,
            new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, rootNode));
    }


    public IReadOnlyList<ConnectionInfo> GetRecursiveChildList()
    {
        var list = new List<ConnectionInfo>();
        foreach (ContainerInfo rootNode in RootNodes)
        {
            list.AddRange(GetRecursiveChildList(rootNode));
        }
        return list;
    }

    public static IEnumerable<ConnectionInfo> GetRecursiveChildList(ContainerInfo container)
    {
        return container.GetRecursiveChildList();
    }

    public static void RenameNode(ConnectionInfo connectionInfo, string? newName)
    {
        if (newName == null || newName.Length <= 0)
        {
            return;
        }

        connectionInfo.Name = newName;
        if (Settings.Default.SetHostnameLikeDisplayName)
        {
            connectionInfo.Hostname = newName;
        }
    }

    public static void DeleteNode(ConnectionInfo? connectionInfo)
    {
        if (connectionInfo is RootNodeInfo)
        {
            return;
        }

        connectionInfo?.RemoveParent();
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    private void RaiseCollectionChangedEvent(object? sender, NotifyCollectionChangedEventArgs args)
    {
        CollectionChanged?.Invoke(sender, args);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void RaisePropertyChangedEvent(object? sender, PropertyChangedEventArgs args)
    {
        PropertyChanged?.Invoke(sender, args);
    }
}
