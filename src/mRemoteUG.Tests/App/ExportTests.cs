using System.Xml.Linq;

using mRemoteUG.App;
using mRemoteUG.Config.Connections;
using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Security;
using mRemoteUG.Security.SymmetricEncryption;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.App;

/// <summary>What the XML export writes for a part of the tree.</summary>
public class ExportTests
{
    private const string FilePassword = "file pw";

    /// <summary>
    /// Exporting one connection as 2.9 writes the root it came from: the file's name, and the
    /// Protected marker and the passwords under the file's own password, not the default root's.
    /// </summary>
    [Test]
    public void AnExportedConnectionIsUnderItsFilesPassword()
    {
        var root = new RootNodeInfo(RootNodeType.Connection) { Name = "My saved hosts", PasswordString = FilePassword };
        var folder = new ContainerInfo { Name = "folder" };
        var connection = new ConnectionInfo { Name = "con", Password = "secret" };
        connection.Inheritance.TurnOffInheritanceCompletely();
        root.AddChild(folder);
        folder.AddChild(connection);

        var export = XDocument.Parse(
            Export.CreateXmlExportSerializer(connection, new SaveFilter(), SaveFormat.mRXML29, null)
                  .Serialize(connection));

        var provider = new AeadCryptographyProvider();
        string protectedValue = export.Root?.Attribute("Protected")?.Value ?? "";
        string password = export.Root?.Element("Node")?.Attribute("Password")?.Value ?? "";
        Assert.Multiple(() =>
        {
            Assert.That(export.Root?.Attribute("Name")?.Value, Is.EqualTo("My saved hosts"));
            Assert.That(provider.Decrypt(protectedValue, FilePassword), Is.EqualTo("ThisIsProtected"));
            Assert.That(provider.Decrypt(password, FilePassword), Is.EqualTo("secret"));
        });
    }

    /// <summary>A 2.9 export is never encrypted as a whole, whatever the connections file's setting.</summary>
    [Test]
    public void AnExportIsNotEncryptedAsAWhole()
    {
        bool original = Settings.Default.EncryptCompleteConnectionsFile;
        try
        {
            Settings.Default.EncryptCompleteConnectionsFile = true;
            var root = new RootNodeInfo(RootNodeType.Connection);
            var connection = new ConnectionInfo { Name = "con" };
            root.AddChild(connection);

            var export = XDocument.Parse(
                Export.CreateXmlExportSerializer(root, new SaveFilter(), SaveFormat.mRXML29, null).Serialize(root));

            Assert.Multiple(() =>
            {
                Assert.That(export.Root?.Attribute("FullFileEncryption")?.Value, Is.EqualTo("false"));
                Assert.That(export.Root?.Element("Node")?.Attribute("Name")?.Value, Is.EqualTo("con"));
            });
        }
        finally
        {
            Settings.Default.EncryptCompleteConnectionsFile = original;
        }
    }

    /// <summary>
    /// The XML export is format 3.0 unless the user picks "2.9 compatible": a new file key, a
    /// password slot under the file's password, and the whole document encrypted as the 3.0
    /// setting says. It opens again with that password.
    /// </summary>
    [Test]
    public void TheXmlExportIs30UnderTheFilesPassword()
    {
        int originalIterations = Settings.Default.ConnectionFileKdfIterations;
        bool originalPerValue = Settings.Default.ConnectionFilePerValueEncryption;
        try
        {
            Settings.Default.ConnectionFileKdfIterations = ConfVersion30Iterations.Minimum;
            Settings.Default.ConnectionFilePerValueEncryption = false;
            var root = new RootNodeInfo(RootNodeType.Connection) { PasswordString = FilePassword };
            var connection = new ConnectionInfo { Name = "con", Hostname = "host.example" };
            root.AddChild(connection);

            string exported = Export.CreateXmlExportSerializer(root, new SaveFilter(), SaveFormat.mRXML, null)
                                    .Serialize(root);

            var export = XDocument.Parse(exported);
            ConnectionTreeModel? read = new XmlConnectionsDeserializer(() => FilePassword).Deserialize(exported);
            Assert.Multiple(() =>
            {
                Assert.That(export.Root?.Attribute("ConfVersion")?.Value, Is.EqualTo("3.0"));
                Assert.That(export.Root?.Element("KeySlot")?.Attribute("Type")?.Value, Is.EqualTo("password"));
                Assert.That(export.Root?.Element("KeySlot")?.Attribute("Iterations")?.Value, Is.EqualTo("100000"));
                Assert.That(exported, Does.Not.Contain("host.example"));
                Assert.That(read?.GetRecursiveChildList().Select(node => node.Hostname),
                            Does.Contain("host.example"));
            });
        }
        finally
        {
            Settings.Default.ConnectionFileKdfIterations = originalIterations;
            Settings.Default.ConnectionFilePerValueEncryption = originalPerValue;
        }
    }

    [Test]
    public void TheXmlExportOfAFileWithoutAPasswordHasAnObfuscatedSlot()
    {
        var root = new RootNodeInfo(RootNodeType.Connection);
        root.AddChild(new ConnectionInfo { Name = "con" });

        var export = XDocument.Parse(
            Export.CreateXmlExportSerializer(root, new SaveFilter(), SaveFormat.mRXML, null).Serialize(root));

        Assert.That(export.Root?.Element("KeySlot")?.Attribute("Type")?.Value, Is.EqualTo("obfuscated"));
    }
}
