using System.Reflection;
using System.Xml.Linq;

using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Container;
using mRemoteUG.Security;
using mRemoteUG.Security.SymmetricEncryption;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config.Serializers.ConnectionSerializers.Xml;

/// <summary>
/// The attributes one connection element carries, and what the save filter leaves out of it.
/// </summary>
/// <remarks>
/// Every value here is set to something other than what an empty attribute or a missing one
/// would read back as. The document-level tests only ever serialize default connections, and
/// against those "wrote the value", "wrote an empty string" and "wrote nothing" all look alike.
/// </remarks>
public class XmlConnectionNodeSerializerTests
{
    // ProtocolBase has no abstract members; a minimal subclass avoids
    // RdpProtocol's dependency on the FrmMain singleton (STA/WinForms-only).
    private sealed class DummyProtocol : ProtocolBase
    {
    }

    private const string EncryptionPassword = "mR3m";
    private const string RoundTripFilePassword = "round trip pw";
    private readonly AeadCryptographyProvider _cryptographyProvider = new AeadCryptographyProvider();

    /// <summary>The name of every inheritance flag; the attribute is that name prefixed with "Inherit".</summary>
    private static IEnumerable<string> InheritanceFlags()
    {
        return new ConnectionInfoInheritance(null, true).GetProperties().Select(property => property.Name);
    }

    [TestCase(nameof(SaveFilter.SaveUsername), "Username")]
    [TestCase(nameof(SaveFilter.SaveUsername), "RDGatewayUsername")]
    [TestCase(nameof(SaveFilter.SaveDomain), "Domain")]
    [TestCase(nameof(SaveFilter.SaveDomain), "RDGatewayDomain")]
    [TestCase(nameof(SaveFilter.SavePassword), "Password")]
    [TestCase(nameof(SaveFilter.SavePassword), "RDGatewayPassword")]
    public void ACredentialIsWrittenEmptyWhenItsSaveFilterFlagIsOff(string saveFilterFlag, string attributeName)
    {
        var saveFilter = new SaveFilter();
        typeof(SaveFilter).GetProperty(saveFilterFlag)!.SetValue(saveFilter, false);

        XElement element = Serialize(ConnectionWithCredentials(), saveFilter);

        Assert.That(element.Attribute(attributeName)?.Value, Is.Empty);
    }

    [TestCase("Username", "user")]
    [TestCase("RDGatewayUsername", "gateway-user")]
    [TestCase("Domain", "domain")]
    [TestCase("RDGatewayDomain", "gateway-domain")]
    public void ACredentialIsWrittenWhenTheSaveFilterAllowsIt(string attributeName, string expectedValue)
    {
        XElement element = Serialize(ConnectionWithCredentials(), new SaveFilter());

        Assert.That(element.Attribute(attributeName)?.Value, Is.EqualTo(expectedValue));
    }

    [TestCase("Password", "secret")]
    [TestCase("RDGatewayPassword", "gateway-secret")]
    public void APasswordIsWrittenEncryptedWhenTheSaveFilterAllowsIt(string attributeName, string expectedPlainText)
    {
        XElement element = Serialize(ConnectionWithCredentials(), new SaveFilter());

        string cipherText = element.Attribute(attributeName)?.Value ?? "";
        Assert.That(_cryptographyProvider.Decrypt(cipherText, EncryptionPassword),
                    Is.EqualTo(expectedPlainText));
    }

    [Test]
    public void AnInheritedPasswordIsWrittenEmpty()
    {
        ConnectionInfo connectionInfo = ConnectionWithCredentials();
        connectionInfo.Inheritance.Password = true;

        XElement element = Serialize(connectionInfo, new SaveFilter());

        Assert.That(element.Attribute("Password")?.Value, Is.Empty);
    }

    /// <summary>
    /// The 2.9 and 3.0 value cryptographies: the node serializer is the same for both, and for
    /// either scope, since a fully encrypted file encrypts its values as well (#389).
    /// </summary>
    public static IEnumerable<TestCaseData> FileCryptographies()
    {
        yield return new TestCaseData(TestFileCryptography.ConfVersion29(EncryptionPassword))
            .SetArgDisplayNames("2.9");
        yield return new TestCaseData(ConfVersion30FileCryptography.Create(
                null, ConfVersion30Iterations.Default, EncryptionScope.PerValue))
            .SetArgDisplayNames("3.0 obfuscated");
        yield return new TestCaseData(ConfVersion30FileCryptography.Create(
                EncryptionPassword, ConfVersion30Iterations.Default, EncryptionScope.FullFile))
            .SetArgDisplayNames("3.0 password, full-file");
    }

    /// <summary>
    /// An inherited gateway password is the folder's; a copy in each child served nothing and
    /// stayed behind after the folder's password changed (#389).
    /// </summary>
    [TestCaseSource(nameof(FileCryptographies))]
    public void AnInheritedGatewayPasswordIsWrittenEmpty(IConnectionsFileCryptography fileCryptography)
    {
        ConnectionInfo connectionInfo = ConnectionWithCredentials();
        connectionInfo.Inheritance.RDGatewayPassword = true;

        XElement element = new XmlConnectionNodeSerializer(fileCryptography, new SaveFilter())
            .Serialize(connectionInfo);

        Assert.That(element.Attribute("RDGatewayPassword")?.Value, Is.Empty);
    }

    /// <summary>
    /// An export without inheritance writes every inherit flag false, so an empty password
    /// would leave the imported connection with none at all. It writes the effective values
    /// instead, the folder's, as the CSV export does (#403).
    /// </summary>
    [TestCaseSource(nameof(FileCryptographies))]
    public void AnExportWithoutInheritanceWritesTheInheritedPasswordsEncrypted(
        IConnectionsFileCryptography fileCryptography)
    {
        ConnectionInfo child = ChildInheritingBothPasswords();

        XElement element = new XmlConnectionNodeSerializer(fileCryptography, new SaveFilter { SaveInheritance = false })
            .Serialize(child);

        Assert.Multiple(() =>
        {
            Assert.That(fileCryptography.DecryptValue("Password", element.Attribute("Password")?.Value ?? ""),
                        Is.EqualTo("folder secret"));
            Assert.That(fileCryptography.DecryptValue(
                            "RDGatewayPassword", element.Attribute("RDGatewayPassword")?.Value ?? ""),
                        Is.EqualTo("folder gateway"));
            Assert.That(element.Attribute("InheritPassword")?.Value, Is.EqualTo("false"));
            Assert.That(element.Attribute("InheritRDGatewayPassword")?.Value, Is.EqualTo("false"));
        });
    }

    /// <summary>The connections file saves inheritance; there both inherited passwords stay empty.</summary>
    [TestCaseSource(nameof(FileCryptographies))]
    public void ASaveWithInheritanceWritesBothInheritedPasswordsEmpty(IConnectionsFileCryptography fileCryptography)
    {
        ConnectionInfo child = ChildInheritingBothPasswords();

        XElement element = new XmlConnectionNodeSerializer(fileCryptography, new SaveFilter { SaveInheritance = true })
            .Serialize(child);

        Assert.Multiple(() =>
        {
            Assert.That(element.Attribute("Password")?.Value, Is.Empty);
            Assert.That(element.Attribute("RDGatewayPassword")?.Value, Is.Empty);
            Assert.That(element.Attribute("InheritPassword")?.Value, Is.EqualTo("true"));
            Assert.That(element.Attribute("InheritRDGatewayPassword")?.Value, Is.EqualTo("true"));
        });
    }

    [TestCaseSource(nameof(FileCryptographies))]
    public void AGatewayPasswordThatIsNotInheritedIsWrittenEncrypted(IConnectionsFileCryptography fileCryptography)
    {
        XElement element = new XmlConnectionNodeSerializer(fileCryptography, new SaveFilter())
            .Serialize(ConnectionWithCredentials());

        string cipherText = element.Attribute("RDGatewayPassword")?.Value ?? "";
        Assert.Multiple(() =>
        {
            Assert.That(cipherText, Is.Not.Empty.And.Not.Contains("gateway-secret"));
            Assert.That(fileCryptography.DecryptValue("RDGatewayPassword", cipherText),
                        Is.EqualTo("gateway-secret"));
        });
    }

    public static IEnumerable<TestCaseData> FileFormats()
    {
        yield return new TestCaseData((Func<IConnectionsFileCryptography>)(() =>
                TestFileCryptography.ConfVersion29(RoundTripFilePassword)))
            .SetArgDisplayNames("2.9 per-value");
        yield return new TestCaseData((Func<IConnectionsFileCryptography>)(() =>
                TestFileCryptography.ConfVersion29(RoundTripFilePassword, scope: EncryptionScope.FullFile)))
            .SetArgDisplayNames("2.9 full-file");
        yield return new TestCaseData((Func<IConnectionsFileCryptography>)(() =>
                ConfVersion30FileCryptography.Create(
                    RoundTripFilePassword, ConfVersion30Iterations.Default, EncryptionScope.PerValue)))
            .SetArgDisplayNames("3.0 per-value");
        yield return new TestCaseData((Func<IConnectionsFileCryptography>)(() =>
                ConfVersion30FileCryptography.Create(
                    RoundTripFilePassword, ConfVersion30Iterations.Default, EncryptionScope.FullFile)))
            .SetArgDisplayNames("3.0 full-file");
    }

    /// <summary>
    /// Saved and loaded again, the inheriting child takes the folder's gateway password, and
    /// keeps no copy of its own: with its inheritance turned off, it has none (#389).
    /// </summary>
    [TestCaseSource(nameof(FileFormats))]
    public void AnInheritingChildLoadsTheFoldersGatewayPasswordAndKeepsNoCopy(
        Func<IConnectionsFileCryptography> fileCryptography)
    {
        var root = new RootNodeInfo(RootNodeType.Connection) { PasswordString = RoundTripFilePassword };
        var folder = new ContainerInfo { Name = "folder", RDGatewayPassword = "folder gateway secret" };
        var inheriting = new ConnectionInfo { Name = "inheriting", RDGatewayPassword = "stale child secret" };
        var own = new ConnectionInfo { Name = "own", RDGatewayPassword = "own gateway secret" };
        foreach (ConnectionInfo node in new[] { folder, inheriting, own })
        {
            node.Inheritance.TurnOffInheritanceCompletely();
        }

        inheriting.Inheritance.RDGatewayPassword = true;
        root.AddChild(folder);
        folder.AddChild(inheriting);
        folder.AddChild(own);
        var model = new ConnectionTreeModel();
        model.AddRootNode(root);

        IConnectionsFileCryptography forSave = fileCryptography();
        string xml = new XmlConnectionsSerializer(forSave, new XmlConnectionNodeSerializer(forSave, new SaveFilter()))
            .Serialize(model);
        ConnectionTreeModel loaded = new XmlConnectionsDeserializer(() => RoundTripFilePassword).DeserializeLoaded(xml);

        ConnectionInfo loadedInheriting = loaded.GetRecursiveChildList().Single(node => node.Name == "inheriting");
        ConnectionInfo loadedOwn = loaded.GetRecursiveChildList().Single(node => node.Name == "own");
        string effective = loadedInheriting.RDGatewayPassword;
        loadedInheriting.Inheritance.RDGatewayPassword = false;
        Assert.Multiple(() =>
        {
            Assert.That(effective, Is.EqualTo("folder gateway secret"));
            Assert.That(loadedInheriting.RDGatewayPassword, Is.Empty, "the child's own stored copy");
            Assert.That(loadedOwn.RDGatewayPassword, Is.EqualTo("own gateway secret"));
        });
    }

    [TestCase(0, "false")]
    [TestCase(1, "true")]
    [TestCase(2, "true")]
    public void ConnectedSaysWhetherTheConnectionHasAnOpenSession(int openSessions, string expectedValue)
    {
        ConnectionInfo connectionInfo = ConnectionWithCredentials();
        for (int i = 0; i < openSessions; i++)
        {
            connectionInfo.OpenConnections.Add(new DummyProtocol());
        }

        XElement element = Serialize(connectionInfo, new SaveFilter());

        Assert.That(element.Attribute("Connected")?.Value, Is.EqualTo(expectedValue));
    }

    [TestCaseSource(nameof(InheritanceFlags))]
    public void AnInheritanceFlagThatIsOnIsWrittenTrue(string inheritanceFlag)
    {
        ConnectionInfo connectionInfo = ConnectionWithCredentials();
        InheritanceProperty(inheritanceFlag).SetValue(connectionInfo.Inheritance, true);

        XElement element = Serialize(connectionInfo, new SaveFilter());

        Assert.That(element.Attribute("Inherit" + inheritanceFlag)?.Value, Is.EqualTo("true"));
    }

    [TestCaseSource(nameof(InheritanceFlags))]
    public void AnInheritanceFlagIsWrittenFalseWhenInheritanceIsNotSaved(string inheritanceFlag)
    {
        ConnectionInfo connectionInfo = ConnectionWithCredentials();
        InheritanceProperty(inheritanceFlag).SetValue(connectionInfo.Inheritance, true);

        XElement element = Serialize(connectionInfo, new SaveFilter { SaveInheritance = false });

        Assert.That(element.Attribute("Inherit" + inheritanceFlag)?.Value, Is.EqualTo("false"));
    }

    private static XElement Serialize(ConnectionInfo connectionInfo, SaveFilter saveFilter)
    {
        var serializer = new XmlConnectionNodeSerializer(
            TestFileCryptography.ConfVersion29(EncryptionPassword), saveFilter);
        return serializer.Serialize(connectionInfo);
    }

    private static PropertyInfo InheritanceProperty(string inheritanceFlag)
    {
        return typeof(ConnectionInfoInheritance).GetProperty(inheritanceFlag)!;
    }

    /// <summary>A connection with passwords of its own, inheriting both from its folder.</summary>
    private static ConnectionInfo ChildInheritingBothPasswords()
    {
        var folder = new ContainerInfo
        {
            Name = "folder",
            Password = "folder secret",
            RDGatewayPassword = "folder gateway"
        };
        folder.Inheritance.TurnOffInheritanceCompletely();
        ConnectionInfo child = ConnectionWithCredentials();
        child.Inheritance.Password = true;
        child.Inheritance.RDGatewayPassword = true;
        folder.AddChild(child);
        return child;
    }

    private static ConnectionInfo ConnectionWithCredentials()
    {
        var connectionInfo = new ConnectionInfo { Name = "con" };
        // DefaultConnectionInheritance.Instance is process-wide and other fixtures turn it on;
        // a flag left on here would hide the credential it covers.
        connectionInfo.Inheritance.TurnOffInheritanceCompletely();
        connectionInfo.Username = "user";
        connectionInfo.Domain = "domain";
        connectionInfo.Password = "secret";
        connectionInfo.RDGatewayUsername = "gateway-user";
        connectionInfo.RDGatewayDomain = "gateway-domain";
        connectionInfo.RDGatewayPassword = "gateway-secret";
        return connectionInfo;
    }
}
