using System.Text;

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
/// A saved 2.9 file, byte for byte. The salts and nonces come from a fixed sequence through the
/// provider's internal constructor, so everything that differs between two saves is fixed, and
/// the output is compared with the committed files under <c>Resources/Golden</c>.
/// </summary>
/// <remarks>
/// The golden files were written by the code before #323 put the file's cryptography behind one
/// object per file (<see cref="IConnectionsFileCryptography"/>), and that refactor was checked
/// against them unchanged. A change that alters
/// them changes what a 2.9 file looks like on disk: it is a format change, not a refactor. The
/// files are marked <c>-text</c> in <c>.gitattributes</c> so that git never rewrites their line
/// endings.
/// </remarks>
public class ConfVersion29GoldenFileTests
{
    private const string GatewayPassword = "gateway secret";

    // Non-ASCII on purpose: 2.9 keeps only the low byte of each character of the password.
    private const string FilePassword = "Golden pw ü";

    public static IEnumerable<TestCaseData> GoldenFiles()
    {
        yield return new TestCaseData("confCons_v2_9_golden_default_password.xml", "", 1000, false)
            .SetName("NoFilePasswordPerValue");
        yield return new TestCaseData("confCons_v2_9_golden_password.xml", FilePassword, 2000, false)
            .SetName("FilePasswordPerValue");
        yield return new TestCaseData("confCons_v2_9_golden_password_fullencryption.xml", FilePassword, 2000, true)
            .SetName("FilePasswordFullFileEncryption");
    }

    [TestCaseSource(nameof(GoldenFiles))]
    public void SavingIsByteIdenticalToTheGoldenFile(
        string goldenFile,
        string filePassword,
        int iterations,
        bool fullFileEncryption)
    {
        string saved = Save(LoadModel(filePassword), iterations, fullFileEncryption);

        byte[] actual = new UTF8Encoding(false).GetBytes(saved);
        byte[] expected = File.ReadAllBytes(GoldenPath(goldenFile));
        if (!actual.AsSpan().SequenceEqual(expected))
        {
            string actualPath = Path.Combine(TestContext.CurrentContext.WorkDirectory, goldenFile + ".actual");
            File.WriteAllBytes(actualPath, actual);
            TestContext.AddTestAttachment(actualPath);
        }

        Assert.That(actual, Is.EqualTo(expected), $"{goldenFile} differs; what was written is attached.");
    }

    /// <summary>Each golden file opens again, with every password it was saved with.</summary>
    [TestCaseSource(nameof(GoldenFiles))]
    public void TheGoldenFileLoadsWithItsPasswords(
        string goldenFile,
        string filePassword,
        int iterations,
        bool fullFileEncryption)
    {
        string xml = File.ReadAllText(GoldenPath(goldenFile), Encoding.UTF8);
        ConnectionTreeModel original = LoadModel(filePassword);

        ConnectionTreeModel loaded = new XmlConnectionsDeserializer(() => filePassword).DeserializeLoaded(xml);

        Assert.Multiple(() =>
        {
            Assert.That(xml, Does.Contain($"KdfIterations=\"{iterations}\""));
            Assert.That(xml, Does.Contain(
                $"FullFileEncryption=\"{fullFileEncryption.ToString().ToLowerInvariant()}\""));
            Assert.That(PasswordsOf(loaded), Is.EqualTo(PasswordsOf(original)));
            Assert.That(PasswordsOf(loaded).Select(entry => entry.Password), Does.Contain("password"));
            Assert.That(PasswordsOf(loaded).Select(entry => entry.Gateway), Does.Contain(GatewayPassword));
        });
    }

    /// <summary>
    /// A small tree under <paramref name="filePassword"/> ("" for none), with both encrypted
    /// attributes, an inherited password and a non-ASCII one. Every node has a fixed Id, and the
    /// tree is built here rather than read from a fixture, so the golden files depend on the
    /// serializer alone.
    /// </summary>
    private static ConnectionTreeModel LoadModel(string filePassword)
    {
        var root = new RootNodeInfo(RootNodeType.Connection, "0e5c1b1e-0000-4000-8000-000000000000")
        {
            Name = "Connections",
            PasswordString = filePassword
        };
        var folder = new ContainerInfo("0e5c1b1e-0000-4000-8000-000000000001")
        {
            Name = "Servers",
            Username = "folder user",
            Domain = "EXAMPLE",
            Password = "folder password"
        };
        var rdp = new ConnectionInfo("0e5c1b1e-0000-4000-8000-000000000002")
        {
            Name = "rdp",
            Protocol = ProtocolType.RDP,
            Hostname = "rdp.example.test",
            Username = "rdp user",
            Password = "password",
            RDGatewayPassword = GatewayPassword
        };
        var ssh = new ConnectionInfo("0e5c1b1e-0000-4000-8000-000000000003")
        {
            Name = "ssh",
            Protocol = ProtocolType.SSH2,
            Hostname = "ssh.example.test"
        };
        var unicode = new ConnectionInfo("0e5c1b1e-0000-4000-8000-000000000004")
        {
            Name = "unicode",
            Protocol = ProtocolType.RDP,
            Hostname = "unicode.example.test",
            Password = "pässwörd ✓"
        };
        var noPassword = new ConnectionInfo("0e5c1b1e-0000-4000-8000-000000000005")
        {
            Name = "no password",
            Protocol = ProtocolType.RDP,
            Hostname = "plain.example.test"
        };
        foreach (ConnectionInfo node in new[] { folder, rdp, ssh, unicode, noPassword })
        {
            node.Inheritance.TurnOffInheritanceCompletely();
        }

        ssh.Inheritance.Password = true;
        root.AddChild(folder);
        folder.AddChild(rdp);
        folder.AddChild(ssh);
        root.AddChild(unicode);
        root.AddChild(noPassword);
        var model = new ConnectionTreeModel();
        model.AddRootNode(root);
        return model;
    }

    private static string Save(ConnectionTreeModel model, int iterations, bool fullFileEncryption)
    {
        var root = (RootNodeInfo)model.RootNodes[0];
        var profile = EncryptionProfile.ForConfVersion29(
            iterations,
            fullFileEncryption ? EncryptionScope.FullFile : EncryptionScope.PerValue);
        var fileCryptography = new ConfVersion29FileCryptography(
            profile,
            root.PasswordString,
            new AeadCryptographyProvider(Encoding.UTF8, new FixedSequence().Next));
        var nodeSerializer = new XmlConnectionNodeSerializer(fileCryptography, new SaveFilter());
        return new XmlConnectionsSerializer(fileCryptography, nodeSerializer).Serialize(model);
    }

    private static List<(string Name, string Password, string Gateway)> PasswordsOf(ConnectionTreeModel model)
    {
        return model.GetRecursiveChildList()
            .Select(node => (node.Name, node.Password, node.RDGatewayPassword))
            .ToList();
    }

    private static string GoldenPath(string goldenFile)
    {
        return Path.Combine(TestContext.CurrentContext.TestDirectory, "Resources", "Golden", goldenFile);
    }

    /// <summary>Bytes 0, 1, 2, ... wrapping at 256, continued across calls: every salt and nonce differs.</summary>
    private sealed class FixedSequence
    {
        private byte _next;

        public byte[] Next(int count)
        {
            byte[] bytes = new byte[count];
            for (int i = 0; i < count; i++)
            {
                bytes[i] = _next++;
            }

            return bytes;
        }
    }
}
