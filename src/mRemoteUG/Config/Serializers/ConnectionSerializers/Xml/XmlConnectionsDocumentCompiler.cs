using System.Xml.Linq;

using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Security;
using mRemoteUG.Tree.Root;

namespace mRemoteUG.Config.Serializers.Xml;

public class XmlConnectionsDocumentCompiler
{
    private readonly IConnectionsFileCryptography _fileCryptography;
    private readonly ISerializer<ConnectionInfo, XElement> _connectionNodeSerializer;

    /// <param name="fileCryptography">The file's cryptography, holding its key. Its profile says
    /// whether the whole document is encrypted.</param>
    /// <param name="connectionNodeSerializer">Writes each connection.</param>
    public XmlConnectionsDocumentCompiler(
        IConnectionsFileCryptography fileCryptography,
        ISerializer<ConnectionInfo, XElement> connectionNodeSerializer)
    {
        ArgumentNullException.ThrowIfNull(fileCryptography);

        ArgumentNullException.ThrowIfNull(connectionNodeSerializer);

        _fileCryptography = fileCryptography;
        _connectionNodeSerializer = connectionNodeSerializer;
    }

    /// <remarks>
    /// The root element carries the name of the root <paramref name="serializationTarget"/> sits
    /// under. The key is the file cryptography's: whoever builds that takes it from the same root
    /// (<see cref="Connections.XmlConnectionsSaver"/>, <see cref="App.Export"/>).
    /// </remarks>
    public XDocument CompileDocument(ConnectionInfo serializationTarget)
    {
        RootNodeInfo rootNodeInfo = GetRootNodeFromConnectionInfo(serializationTarget);
        XElement rootElement = CompileRootNode(rootNodeInfo);

        CompileRecursive(serializationTarget, rootElement);
        var xmlDeclaration = new XDeclaration("1.0", "utf-8", null);
        var xmlDocument = new XDocument(xmlDeclaration, rootElement);
        if (_fileCryptography.Profile.Scope == EncryptionScope.FullFile)
        {
            xmlDocument = new XmlConnectionsDocumentEncryptor(_fileCryptography).EncryptDocument(xmlDocument);
        }

        // After the encryption, so that the slots stay outside the encrypted document: they
        // are what opens it. Not null: both documents above are built with a root.
        if (_fileCryptography is ConfVersion30FileCryptography confVersion30)
        {
            xmlDocument.Root!.AddFirst(confVersion30.Slots.Select(KeySlotXml.Serialize));

            // Last: it covers every root attribute and the slot list (ADR-0053).
            ConfVersion30HeaderXml.Sign(xmlDocument.Root, confVersion30);
        }

        return xmlDocument;
    }

    private void CompileRecursive(ConnectionInfo serializationTarget, XContainer parentElement)
    {
        XContainer newElement = parentElement;
        if (!(serializationTarget is RootNodeInfo))
        {
            newElement = CompileConnectionInfoNode(serializationTarget);
            parentElement.Add(newElement);
        }
        var serializationTargetAsContainer = serializationTarget as ContainerInfo;
        if (serializationTargetAsContainer == null)
        {
            return;
        }

        foreach (ConnectionInfo child in serializationTargetAsContainer.Children)
        {
            CompileRecursive(child, newElement);
        }
    }

    private static RootNodeInfo GetRootNodeFromConnectionInfo(ConnectionInfo connectionInfo)
    {
        while (true)
        {
            var connectionInfoAsRootNode = connectionInfo as RootNodeInfo;
            if (connectionInfoAsRootNode != null)
            {
                return connectionInfoAsRootNode;
            }

            connectionInfo = connectionInfo?.Parent ?? new RootNodeInfo(RootNodeType.Connection);
        }
    }

    private XElement CompileRootNode(RootNodeInfo rootNodeInfo)
    {
        return XmlRootNodeSerializer.SerializeRootNodeInfo(rootNodeInfo, _fileCryptography);
    }

    private XElement CompileConnectionInfoNode(ConnectionInfo connectionInfo)
    {
        return _connectionNodeSerializer.Serialize(connectionInfo);
    }
}
