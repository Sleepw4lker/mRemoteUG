using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;

using mRemoteUG.Config.Connections;
using mRemoteUG.Config.Putty;
using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Security;
using mRemoteUG.Tests.Security;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config.Serializers.ConnectionSerializers.Xml;

/// <summary>
/// A 3.0 file with certificate slots (ADR-0056), written and read whole: any one slot opens it,
/// the header MAC covers the certificate slots (ADR-0053), and a file whose certificate is not
/// here is refused with a message and never overwritten.
/// </summary>
/// <remarks>Every certificate is made in the test; no test reads the user's certificate store.</remarks>
public class ConfVersion30CertificateFileTests
{
    private const string FilePassword = "a file password of some length";
    private const string ConnectionPassword = "connection secret";

    private static readonly string[] s_passwordAndCertificate = ["password", "certificate"];
    private static readonly string[] s_certificateOnly = ["certificate"];

    private static readonly string[] s_certificatePasswordAttributes =
    [
        "Type", "Method", "Thumbprint", "Subject", "Certificate", "KeyExchange", "Kdf", "Iterations", "Salt",
        "WrappedKey"
    ];

    private X509Certificate2 _rsa = null!;
    private X509Certificate2 _ecc = null!;

    [SetUp]
    public void Setup()
    {
        _rsa = TestCertificates.Rsa();
        _ecc = TestCertificates.Ecdh(ECCurve.NamedCurves.nistP384);
    }

    [TearDown]
    public void Teardown()
    {
        _rsa.Dispose();
        _ecc.Dispose();
    }

    [TestCase(EncryptionScope.FullFile)]
    [TestCase(EncryptionScope.PerValue)]
    public void APasswordSlotAndACertificateSlotEachOpenTheSameFile(EncryptionScope scope)
    {
        string xml = Save(FilePassword, scope, (_rsa, false));

        ConnectionTreeModel byPassword =
            Load(xml, new TestCertificateSource(), () => FilePassword, out int passwordPrompts);
        ConnectionTreeModel byCertificate =
            Load(xml, new TestCertificateSource(_rsa), NoPrompt, out int certificatePrompts);

        Assert.Multiple(() =>
        {
            Assert.That(PasswordOf(byPassword), Is.EqualTo(ConnectionPassword));
            Assert.That(PasswordOf(byCertificate), Is.EqualTo(ConnectionPassword));
            Assert.That(passwordPrompts, Is.EqualTo(1));
            Assert.That(certificatePrompts, Is.Zero, "A certificate slot needs no prompt from this program.");
            Assert.That(KeyId(byPassword), Is.EqualTo(KeyId(byCertificate)));
        });
    }

    /// <summary>
    /// Opened with the certificate, the root does not show a password nobody typed, and a save
    /// writes every slot back, the password slot included.
    /// </summary>
    [Test]
    public void AFileOpenedWithItsCertificateSavesAllItsSlotsBack()
    {
        string xml = Save(FilePassword, EncryptionScope.FullFile, (_rsa, false));
        ConnectionTreeModel model = Load(xml, new TestCertificateSource(_rsa), NoPrompt, out _);
        var root = (RootNodeInfo)model.RootNodes[0];
        IConnectionsFileCryptography chosen = ConnectionsFileSaveCryptography.Choose(
            model.FileCryptography, root, new ConnectionsFileSaveSettings(
                EncryptionProfile.ConfVersion30, 1000, false, 100_000, false));

        string saved = Serialize(model, chosen);

        Assert.Multiple(() =>
        {
            Assert.That(root.Password, Is.False);
            Assert.That(chosen, Is.SameAs(model.FileCryptography));
            Assert.That(SlotTypes(saved), Is.EqualTo(s_passwordAndCertificate));
            Assert.That(PasswordOf(Load(saved, new TestCertificateSource(), () => FilePassword, out _)),
                        Is.EqualTo(ConnectionPassword));
        });
    }

    [Test]
    public void ACertificateOnlyFileOpensWithItsCertificateWithoutAPrompt()
    {
        string xml = SaveCertificateOnly(_ecc);

        ConnectionTreeModel model = Load(xml, new TestCertificateSource(_ecc), NoPrompt, out int prompts);

        Assert.Multiple(() =>
        {
            Assert.That(PasswordOf(model), Is.EqualTo(ConnectionPassword));
            Assert.That(prompts, Is.Zero);
            Assert.That(SlotTypes(xml), Is.EqualTo(s_certificateOnly));
            Assert.That(((ConfVersion30FileCryptography)model.FileCryptography!).IsOnlyObfuscated, Is.False);
        });
    }

    /// <summary>
    /// The certificate is not here: the load fails before any prompt, names the certificate and
    /// the card, and loads nothing.
    /// </summary>
    [Test]
    public void ACertificateOnlyFileWhoseCertificateIsMissingFailsWithAMessageAndNoPrompt()
    {
        string xml = SaveCertificateOnly(_rsa);
        int prompts = 0;
        var deserializer = new XmlConnectionsDeserializer(() =>
        {
            prompts++;
            return FilePassword;
        })
        {
            CertificateSource = new TestCertificateSource()
        };

        Assert.Multiple(() =>
        {
            Assert.That(() => deserializer.Deserialize(xml),
                        Throws.TypeOf<InvalidDataException>()
                              .With.Message.Contains(_rsa.Thumbprint)
                              .And.Message.Contains("smart card")
                              .And.Message.Contains("not changed"));
            Assert.That(prompts, Is.Zero);
        });
    }

    /// <summary>
    /// The certificate is here but its key may only sign (NTE_BAD_KEY, as a YubiKey's PIV slot 9c
    /// answers): the message says so and names the slot that works, and does not send the user to
    /// insert a card that is already inserted (#493).
    /// </summary>
    [Test]
    public void ACertificateWhoseKeyMayOnlySignIsReportedAsSuchNotAsMissing()
    {
        string xml = SaveCertificateOnly(_rsa);

        Assert.That(() => Load(xml, new TestCertificateSource(_rsa) { SignOnly = true }, NoPrompt, out _),
                    Throws.TypeOf<InvalidDataException>()
                          .With.Message.Contains(_rsa.Thumbprint)
                          .And.Message.Contains("not allowed to decrypt")
                          .And.Message.Contains("slot 9d")
                          .And.Message.Not.Contains("insert it")
                          .And.Message.Contains("not changed"));
    }

    /// <summary>
    /// One certificate may only sign and another is missing: each gets its own reason, and the
    /// advice to insert the card stays, because it is right for the missing one.
    /// </summary>
    [Test]
    public void TheInsertAdviceStaysWhileAnotherCertificateIsMissing()
    {
        var source = new TestCertificateSource(_rsa, _ecc);
        ConfVersion30FileCryptography fileCryptography =
            ConfVersion30FileCryptography.Create(FilePassword, 100_000, EncryptionScope.FullFile)
                .WithCertificateSlot(_rsa, false, 100_000, source)
                .WithCertificateSlot(_ecc, false, 100_000, source);
        fileCryptography = fileCryptography.WithoutSlot(fileCryptography.Slots[0]);
        string xml = Serialize(BuildModel(null), fileCryptography);

        Assert.That(() => Load(xml, new TestCertificateSource(_rsa) { SignOnly = true }, NoPrompt, out _),
                    Throws.TypeOf<InvalidDataException>()
                          .With.Message.Contains("not allowed to decrypt")
                          .And.Message.Contains("not in the certificate store")
                          .And.Message.Contains("insert it"));
    }

    /// <summary>A file whose only certificate is missing is never marked loaded, so no save can overwrite it.</summary>
    [Test]
    public void AFileWhoseCertificateIsMissingIsNeverOverwritten()
    {
        string file = FileTestHelpers.NewTempFilePath(".xml");
        try
        {
            File.WriteAllText(file, SaveCertificateOnly(_rsa));
            byte[] before = File.ReadAllBytes(file);
            var service = new ConnectionsService(new PuttySessionsManager())
            {
                CertificateSource = new TestCertificateSource()
            };

            Assert.That(() => service.LoadConnections(false, file), Throws.TypeOf<InvalidDataException>());
            var other = new ConnectionTreeModel();
            other.AddRootNode(new RootNodeInfo(RootNodeType.Connection));
            ConnectionsSaveResult result = service.SaveConnections(other, new SaveFilter(), file);

            Assert.Multiple(() =>
            {
                Assert.That(service.IsConnectionsFileLoaded, Is.False);
                Assert.That(result, Is.EqualTo(ConnectionsSaveResult.Skipped));
                Assert.That(File.ReadAllBytes(file), Is.EqualTo(before));
            });
        }
        finally
        {
            FileTestHelpers.DeleteDirectory(Path.GetDirectoryName(file)!);
        }
    }

    [Test]
    public void ACertificatePasswordFileNeedsTheCertificateAndThePassword()
    {
        string xml = SaveCertificateOnly(_rsa, withPassword: true);

        ConnectionTreeModel model = Load(xml, new TestCertificateSource(_rsa), () => FilePassword, out int prompts);

        Assert.Multiple(() =>
        {
            Assert.That(PasswordOf(model), Is.EqualTo(ConnectionPassword));
            Assert.That(prompts, Is.EqualTo(1));
            Assert.That(() => Load(xml, new TestCertificateSource(), () => FilePassword, out _),
                        Throws.TypeOf<InvalidDataException>().With.Message.Contains(_rsa.Thumbprint));
            Assert.That(Load(xml, new TestCertificateSource(_rsa), () => "wrong password", out _, allowNull: true),
                        Is.Null);
        });
    }

    /// <summary>The header MAC covers the certificate slots (ADR-0053), whichever slot opens the file.</summary>
    [TestCase("Method", "RSA-OAEP-SHA1")]
    [TestCase("KeyExchange", "AAAA")]
    [TestCase("Extra", "added")]
    public void AChangedCertificateSlotFailsTheLoadAsModifiedWhenThePasswordOpens(string attribute, string value)
    {
        XmlDocument file = Document(Save(FilePassword, EncryptionScope.FullFile, (_rsa, false)));
        Slots(file)[1].SetAttribute(attribute, value);

        Assert.That(() => Load(file.OuterXml, new TestCertificateSource(), () => FilePassword, out _),
                    Throws.TypeOf<InvalidDataException>().With.Message.Contains("has been modified"));
    }

    [Test]
    public void ARemovedCertificateSlotFailsTheLoadAsModified()
    {
        XmlDocument file = Document(Save(FilePassword, EncryptionScope.FullFile, (_rsa, false)));
        file.DocumentElement!.RemoveChild(Slots(file)[1]);

        Assert.That(() => Load(file.OuterXml, new TestCertificateSource(), () => FilePassword, out _),
                    Throws.TypeOf<InvalidDataException>().With.Message.Contains("has been modified"));
    }

    [TestCase("Iterations", "300000")]
    [TestCase("Salt", "AAAAAAAAAAAAAAAAAAAAAA==")]
    public void AChangedPasswordSlotFailsTheLoadAsModifiedWhenTheCertificateOpens(string attribute, string value)
    {
        XmlDocument file = Document(Save(FilePassword, EncryptionScope.FullFile, (_rsa, false)));
        Slots(file)[0].SetAttribute(attribute, value);

        Assert.That(() => Load(file.OuterXml, new TestCertificateSource(_rsa), NoPrompt, out _),
                    Throws.TypeOf<InvalidDataException>().With.Message.Contains("has been modified"));
    }

    /// <summary>A certificate slot's key exchange that was changed does not open, and nothing else can.</summary>
    [Test]
    public void AChangedKeyExchangeOfTheOnlySlotFailsTheLoad()
    {
        XmlDocument file = Document(SaveCertificateOnly(_ecc));
        XmlElement slot = Slots(file)[0];
        using var other = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP384);
        slot.SetAttribute("KeyExchange", Convert.ToBase64String(other.ExportSubjectPublicKeyInfo()));

        Assert.That(() => Load(file.OuterXml, new TestCertificateSource(_ecc), NoPrompt, out _),
                    Throws.TypeOf<InvalidDataException>().With.Message.Contains("does not open"));
    }

    [TestCase("Subject", "CN=someone else")]
    [TestCase("Thumbprint", "0000000000000000000000000000000000000000")]
    public void AThumbprintOrSubjectThatIsNotTheCertificatesIsRefused(string attribute, string value)
    {
        XmlDocument file = Document(Save(FilePassword, EncryptionScope.FullFile, (_rsa, false)));
        Slots(file)[1].SetAttribute(attribute, value);

        Assert.That(() => Load(file.OuterXml, new TestCertificateSource(_rsa), () => FilePassword, out _),
                    Throws.TypeOf<InvalidDataException>().With.Message.Contains("is not its certificate's"));
    }

    [Test]
    public void APkcs1MethodIsRefusedByName()
    {
        XmlDocument file = Document(Save(FilePassword, EncryptionScope.FullFile, (_rsa, false)));
        Slots(file)[1].SetAttribute("Method", "RSA-PKCS1");

        Assert.That(() => Load(file.OuterXml, new TestCertificateSource(_rsa), () => FilePassword, out _),
                    Throws.TypeOf<UnknownEncryptionNameException>().With.Message.Contains("RSA-PKCS1"));
    }

    /// <summary>
    /// A Certificate that is base64 but no certificate .NET can read is refused as a malformed file,
    /// not thrown as a CryptographicException, and the cause is kept (#425).
    /// </summary>
    [Test]
    public void ACertificateThatCannotBeReadIsRefused()
    {
        XmlDocument file = Document(Save(FilePassword, EncryptionScope.FullFile, (_rsa, false)));
        Slots(file)[1].SetAttribute("Certificate", Convert.ToBase64String("not a certificate"u8.ToArray()));

        Assert.That(() => Load(file.OuterXml, new TestCertificateSource(_rsa), () => FilePassword, out _),
                    Throws.TypeOf<InvalidDataException>()
                        .With.Message.EqualTo(
                            "The connections file has a certificate key slot whose certificate cannot be read.")
                        .And.InnerException.InstanceOf<CryptographicException>());
    }

    /// <summary>The certificate slot is written with the attributes platform-findings names, in this order.</summary>
    [Test]
    public void ACertificateSlotIsWrittenWithItsCertificateAndKeyExchange()
    {
        XmlDocument file = Document(SaveCertificateOnly(_ecc, withPassword: true));
        XmlElement slot = Slots(file)[0];

        Assert.Multiple(() =>
        {
            Assert.That(slot.Attributes.OfType<XmlAttribute>().Select(attribute => attribute.Name),
                        Is.EqualTo(s_certificatePasswordAttributes));
            Assert.That(slot.GetAttribute("Type"), Is.EqualTo("certificate+password"));
            Assert.That(slot.GetAttribute("Method"), Is.EqualTo("ECDH-P384"));
            Assert.That(slot.GetAttribute("Thumbprint"), Is.EqualTo(_ecc.Thumbprint));
            Assert.That(Convert.FromBase64String(slot.GetAttribute("Certificate")), Is.EqualTo(_ecc.RawData));
        });
    }

    private string Save(
        string? filePassword,
        EncryptionScope scope,
        params (X509Certificate2 Certificate, bool WithPassword)[] slots)
    {
        var source = new TestCertificateSource(_rsa, _ecc);
        var fileCryptography = ConfVersion30FileCryptography.Create(filePassword, 100_000, scope);
        foreach ((X509Certificate2 certificate, bool withPassword) in slots)
        {
            fileCryptography = fileCryptography.WithCertificateSlot(certificate, withPassword, 100_000, source);
        }

        return Serialize(BuildModel(filePassword), fileCryptography);
    }

    /// <summary>A file whose only slot is the certificate's: the password slot removed after adding it.</summary>
    private string SaveCertificateOnly(X509Certificate2 certificate, bool withPassword = false)
    {
        var source = new TestCertificateSource(_rsa, _ecc);
        ConfVersion30FileCryptography fileCryptography =
            ConfVersion30FileCryptography.Create(FilePassword, 100_000, EncryptionScope.FullFile)
                .WithCertificateSlot(certificate, withPassword, 100_000, source);
        fileCryptography = fileCryptography.WithoutSlot(fileCryptography.Slots[0]);
        return Serialize(BuildModel(withPassword ? FilePassword : null), fileCryptography);
    }

    private static string Serialize(ConnectionTreeModel model, IConnectionsFileCryptography fileCryptography)
    {
        var nodeSerializer = new XmlConnectionNodeSerializer(fileCryptography, new SaveFilter());
        return new XmlConnectionsSerializer(fileCryptography, nodeSerializer).Serialize(model);
    }

    private static ConnectionTreeModel BuildModel(string? filePassword)
    {
        var root = new RootNodeInfo(RootNodeType.Connection) { PasswordString = filePassword ?? "" };
        var connection = new ConnectionInfo
        {
            Name = "server",
            Protocol = ProtocolType.RDP,
            Hostname = "server.example.test",
            Password = ConnectionPassword
        };
        connection.Inheritance.TurnOffInheritanceCompletely();
        root.AddChild(connection);
        var model = new ConnectionTreeModel();
        model.AddRootNode(root);
        return model;
    }

    private static ConnectionTreeModel Load(
        string xml,
        ICertificateSource source,
        Func<string?> prompt,
        out int prompts)
    {
        return Load(xml, source, prompt, out prompts, allowNull: false)!;
    }

    private static ConnectionTreeModel? Load(
        string xml,
        ICertificateSource source,
        Func<string?> prompt,
        out int prompts,
        bool allowNull)
    {
        int count = 0;
        var deserializer = new XmlConnectionsDeserializer(() =>
        {
            count++;
            return prompt();
        })
        {
            CertificateSource = source,
            PasswordKeyDerivation = new ConfVersion30FileCryptographyTests.CountingKeyDerivation()
        };
        ConnectionTreeModel? model = deserializer.Deserialize(xml);
        prompts = count;
        if (model == null && !allowNull)
        {
            throw new AssertionException("The file did not load.");
        }

        return model;
    }

    private static string? NoPrompt()
    {
        throw new AssertionException("The load asked for a password.");
    }

    private static string PasswordOf(ConnectionTreeModel model)
    {
        return model.GetRecursiveChildList().Single().Password;
    }

    private static string KeyId(ConnectionTreeModel model)
    {
        return ((ConfVersion30FileCryptography)model.FileCryptography!).FileKeyId;
    }

    private static XmlDocument Document(string xml)
    {
        var document = new XmlDocument();
        document.LoadXml(xml);
        return document;
    }

    private static List<XmlElement> Slots(XmlDocument file)
    {
        return file.DocumentElement!.ChildNodes.OfType<XmlElement>()
            .Where(element => element.Name == "KeySlot")
            .ToList();
    }

    private static string[] SlotTypes(string xml)
    {
        return Slots(Document(xml)).Select(slot => slot.GetAttribute("Type")).ToArray();
    }
}
