using mRemoteUG.Config.DataProviders;
using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Security;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

namespace mRemoteUG.Config.Connections;

public class XmlConnectionsSaver
{
    private readonly string _connectionFileName;
    private readonly SaveFilter _saveFilter;

    public XmlConnectionsSaver(string connectionFileName, SaveFilter saveFilter)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionFileName);

        ArgumentNullException.ThrowIfNull(saveFilter);

        _connectionFileName = connectionFileName;
        _saveFilter = saveFilter;
    }

    public void Save(ConnectionTreeModel connectionTreeModel, string propertyNameTrigger = "")
    {
        // No catch: a failure has to reach ConnectionsService.SaveConnections, which tells the user
        // and does not report a save that did not happen.
        IConnectionsFileCryptography fileCryptography = ConnectionsFileSaveCryptography.Choose(
            connectionTreeModel.FileCryptography,
            connectionTreeModel.RootNodes.OfType<RootNodeInfo>().First(),
            ConnectionsFileSaveSettings.FromSettings());
        var connectionNodeSerializer = new XmlConnectionNodeSerializer(fileCryptography, _saveFilter);
        var xmlConnectionsSerializer = new XmlConnectionsSerializer(fileCryptography, connectionNodeSerializer);
        string xml = xmlConnectionsSerializer.Serialize(connectionTreeModel);

        var fileDataProvider = new FileDataProviderWithRollingBackup(_connectionFileName);
        fileDataProvider.Save(xml);

        // Only once the file is written: the next save keeps this format and, for 3.0, this key.
        connectionTreeModel.FileCryptography = fileCryptography;
    }
}
