using System.Collections.Specialized;
using System.ComponentModel;

using mRemoteUG.Connection;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Forms;

namespace mRemoteUG.Config.Connections;

public class SaveConnectionsOnEdit
{
    private readonly ConnectionsService _connectionsService;
    private readonly Func<bool> _applicationIsClosing;

    public SaveConnectionsOnEdit(ConnectionsService connectionsService)
        : this(connectionsService, () => FrmMain.Default.IsClosing)
    {
    }

    /// <param name="connectionsService">The service whose loaded connections are saved.</param>
    /// <param name="applicationIsClosing">Whether the application is closing. A test passes its
    /// own rather than build the main window.</param>
    internal SaveConnectionsOnEdit(ConnectionsService connectionsService, Func<bool> applicationIsClosing)
    {
        ArgumentNullException.ThrowIfNull(connectionsService);
        ArgumentNullException.ThrowIfNull(applicationIsClosing);

        _connectionsService = connectionsService;
        _applicationIsClosing = applicationIsClosing;
        connectionsService.ConnectionsLoaded += ConnectionsServiceOnConnectionsLoaded;
    }

    private void ConnectionsServiceOnConnectionsLoaded(
        object? sender,
        ConnectionsLoadedEventArgs connectionsLoadedEventArgs)
    {
        connectionsLoadedEventArgs.NewConnectionTreeModel.CollectionChanged += ConnectionTreeModelOnCollectionChanged;
        connectionsLoadedEventArgs.NewConnectionTreeModel.PropertyChanged += ConnectionTreeModelOnPropertyChanged;

        ConnectionTreeModel? oldTree = connectionsLoadedEventArgs.PreviousConnectionTreeModel;
        if (oldTree != null)
        {
            oldTree.CollectionChanged -= ConnectionTreeModelOnCollectionChanged;
            oldTree.PropertyChanged -= ConnectionTreeModelOnPropertyChanged;
        }
    }

    private void ConnectionTreeModelOnPropertyChanged(object? sender, PropertyChangedEventArgs propertyChangedEventArgs)
    {
        // Opening or closing a session is transient UI state, not an edit. Saving here made
        // every connect/disconnect re-serialize and re-encrypt the whole connections file
        // (PBKDF2 per secret) while the session was still tearing down. The "Connected" flag
        // is still persisted on exit: frmMain_FormClosing runs Shutdown.Cleanup ->
        // SaveConnections() before the connection windows are closed, so PreviousSessionOpener
        // still reopens last session's connections.
        if (propertyChangedEventArgs.PropertyName == nameof(ConnectionInfo.OpenConnections))
        {
            return;
        }

        // The property grid sets the root's Password flag before the password dialog has run;
        // ConfigWindow.ApplyRootPasswordChange asks for the password and then saves, once. A save
        // here as well would be the second, and would write the file with the flag on and no
        // password yet.
        if (sender is RootNodeInfo && propertyChangedEventArgs.PropertyName == nameof(RootNodeInfo.Password))
        {
            return;
        }

        // PropertyName is null when every property changed; the save only logs the name.
        SaveConnectionOnEdit(propertyChangedEventArgs.PropertyName ?? string.Empty);
    }

    private void ConnectionTreeModelOnCollectionChanged(
        object? sender,
        NotifyCollectionChangedEventArgs notifyCollectionChangedEventArgs)
    {
        SaveConnectionOnEdit();
    }

    private void SaveConnectionOnEdit(string propertyName = "")
    {
        if (!mRemoteUG.Settings.Default.SaveConnectionsAfterEveryEdit)
        {
            return;
        }

        if (_applicationIsClosing())
        {
            return;
        }

        _connectionsService.SaveConnectionsAsync(propertyName);
    }
}
