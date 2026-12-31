using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;

using mRemoteUG.App;
using mRemoteUG.Config.Connections;
using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Security;
using mRemoteUG.Tests.Security;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.App;

/// <summary>
/// #407: the "mRemoteUG XML" export keeps the protection the open file has. Its certificate slots
/// are carried into the export under the export's own file key, a certificate+password slot only
/// while the password is known, and an export that would be weaker than the open file - readable
/// by anyone although the file is not - is written only after the user confirms it (ADR-0057).
/// </summary>
/// <remarks>Every certificate is made in the test; no test reads the user's certificate store.</remarks>
[NonParallelizable]
public class ExportKeySlotTests
{
    private const string FilePassword = "a file password of some length";
    private const string ConnectionPassword = "connection secret";
    private const string Hostname = "server.example.test";

    private static readonly string[] s_password = ["password"];
    private static readonly string[] s_certificate = ["certificate"];
    private static readonly string[] s_obfuscated = ["obfuscated"];
    private static readonly string[] s_certificatePassword = ["certificate+password"];
    private static readonly string[] s_passwordAndCertificate = ["password", "certificate"];
    private static readonly string[] s_passwordAndCertificatePassword = ["password", "certificate+password"];

    private X509Certificate2 _rsa = null!;
    private X509Certificate2 _ecc = null!;
    private string _exportFile = null!;
    private Func<string, ExportWeakness, bool> _confirmWeakerExport = null!;
    private Action<string, string> _showExportFailed = null!;
    private int _originalIterations;
    private bool _originalPerValue;
    private bool _confirmAnswer;
    private readonly List<string> _confirmations = [];
    private readonly List<ExportWeakness> _weaknesses = [];
    private readonly List<string> _failures = [];

    [SetUp]
    public void Setup()
    {
        _rsa = TestCertificates.Rsa();
        _ecc = TestCertificates.Ecdh(ECCurve.NamedCurves.nistP384);
        _exportFile = FileTestHelpers.NewTempFilePath(".xml");

        // In memory only: no test saves the settings.
        _originalIterations = Settings.Default.ConnectionFileKdfIterations;
        _originalPerValue = Settings.Default.ConnectionFilePerValueEncryption;
        Settings.Default.ConnectionFileKdfIterations = ConfVersion30Iterations.Minimum;
        Settings.Default.ConnectionFilePerValueEncryption = false;

        // The seams are process-wide: snapshot them here, put them back in Teardown.
        _confirmWeakerExport = Export.ConfirmWeakerExport;
        _showExportFailed = Export.ShowExportFailed;
        _confirmations.Clear();
        _weaknesses.Clear();
        _failures.Clear();
        _confirmAnswer = false;
        Export.ConfirmWeakerExport = (fileName, weakness) =>
        {
            _confirmations.Add(fileName);
            _weaknesses.Add(weakness);
            return _confirmAnswer;
        };
        Export.ShowExportFailed = (heading, _) => _failures.Add(heading);
    }

    [TearDown]
    public void Teardown()
    {
        Export.ConfirmWeakerExport = _confirmWeakerExport;
        Export.ShowExportFailed = _showExportFailed;
        Settings.Default.ConnectionFileKdfIterations = _originalIterations;
        Settings.Default.ConnectionFilePerValueEncryption = _originalPerValue;
        FileTestHelpers.DeleteDirectory(Path.GetDirectoryName(_exportFile)!);
        _rsa.Dispose();
        _ecc.Dispose();
    }

    /// <summary>
    /// The certificate slot is wrapped again around the export's own file key from the certificate's
    /// public key, so the export opens with the certificate alone, and with the password as before.
    /// </summary>
    [Test]
    public void AnExportOfAFileWithACertificateSlotOpensWithThatCertificate()
    {
        ConnectionTreeModel open = Load(Save(FilePassword, (_rsa, false)), new TestCertificateSource(),
                                        () => FilePassword);

        string export = ExportXml(open, SaveFormat.mRXML);

        ConnectionTreeModel byCertificate = Load(export, new TestCertificateSource(_rsa), NoPrompt);
        ConnectionTreeModel byPassword = Load(export, new TestCertificateSource(), () => FilePassword);
        Assert.Multiple(() =>
        {
            Assert.That(SlotTypes(export), Is.EqualTo(s_passwordAndCertificate));
            Assert.That(PasswordOf(byCertificate), Is.EqualTo(ConnectionPassword));
            Assert.That(PasswordOf(byPassword), Is.EqualTo(ConnectionPassword));
            Assert.That(KeyId(byCertificate), Is.Not.EqualTo(KeyId(open)), "the export has a file key of its own");
            Assert.That(export, Does.Not.Contain(Hostname));
        });
    }

    /// <summary>
    /// A file opened with its certificate does not know its password, so its root shows none. Its
    /// export used to be only obfuscated; it now carries the certificate slot, and no password slot.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void AFileOpenedWithItsCertificateExportsWithTheCertificateSlotNotAnObfuscatedOne(bool ecc)
    {
        X509Certificate2 certificate = ecc ? _ecc : _rsa;
        ConnectionTreeModel open = Load(Save(FilePassword, (certificate, false)),
                                        new TestCertificateSource(certificate), NoPrompt);

        string export = ExportXml(open, SaveFormat.mRXML);

        Assert.Multiple(() =>
        {
            Assert.That(Root(open).Password, Is.False);
            Assert.That(SlotTypes(export), Is.EqualTo(s_certificate));
            Assert.That(PasswordOf(Load(export, new TestCertificateSource(certificate), NoPrompt)),
                        Is.EqualTo(ConnectionPassword));
            Assert.That(export, Does.Not.Contain(Hostname));
            Assert.That(_confirmations, Is.Empty);
        });
    }

    /// <summary>A file opened with its password: the certificate+password slot is wrapped again with it.</summary>
    [Test]
    public void ACertificatePasswordSlotIsCarriedWhenThePasswordIsKnown()
    {
        ConnectionTreeModel open = Load(Save(FilePassword, (_rsa, true)), new TestCertificateSource(),
                                        () => FilePassword);

        string export = ExportXml(open, SaveFormat.mRXML);

        Assert.Multiple(() =>
        {
            Assert.That(SlotTypes(export), Is.EqualTo(s_passwordAndCertificatePassword));
            Assert.That(OpenSlot(export, "certificate+password", FilePassword, new TestCertificateSource(_rsa)),
                        Is.EqualTo(OpenSlot(export, "password", FilePassword, new TestCertificateSource())),
                        "the certificate+password slot opens the export's file key");
        });
    }

    /// <summary>
    /// #415: a file whose only slot is certificate+password needs the certificate and the password.
    /// Opened through that slot it knows the password, but its export gets no plain password slot,
    /// which would open it with the password alone: only the certificate+password slot, wrapped
    /// again with the password.
    /// </summary>
    [Test]
    public void ACertificatePasswordOnlyFileExportsWithoutAPasswordSlot()
    {
        ConnectionTreeModel open = Load(SaveCertificateOnly(_ecc, withPassword: true),
                                        new TestCertificateSource(_ecc), () => FilePassword);

        string export = ExportXml(open, SaveFormat.mRXML);

        Assert.Multiple(() =>
        {
            Assert.That(SlotTypes(export), Is.EqualTo(s_certificatePassword));
            Assert.That(PasswordOf(Load(export, new TestCertificateSource(_ecc), () => FilePassword)),
                        Is.EqualTo(ConnectionPassword), "the certificate and the password open it");
            Assert.That(() => Load(export, new TestCertificateSource(), () => FilePassword),
                        Throws.TypeOf<InvalidDataException>().With.Message.Contains(_ecc.Thumbprint),
                        "the password alone does not");
            Assert.That(TryLoad(export, new TestCertificateSource(_ecc), () => "wrong password"), Is.Null,
                        "the certificate alone does not");
            Assert.That(KeyId(Load(export, new TestCertificateSource(_ecc), () => FilePassword)),
                        Is.Not.EqualTo(KeyId(open)), "the export has a file key of its own");
        });
    }

    /// <summary>
    /// The export's password slot follows what a save of the open file would write: none for a file
    /// protected by certificate+password slots only, even with its password changed since it was
    /// opened, and one for a certificate-only file given a password since, as its save gets.
    /// </summary>
    [TestCase(Source.CertificatePasswordOnly, new[] { "certificate+password" })]
    [TestCase(Source.CertificatePasswordOnlyPasswordChangedSinceOpening, new[] { "certificate+password" })]
    [TestCase(Source.CertificateOnlyPasswordSetSinceOpening, new[] { "password", "certificate" })]
    [TestCase(Source.PasswordAndCertificatePassword, new[] { "password", "certificate+password" })]
    public void TheExportHasAPasswordSlotOnlyWhereASaveWouldWriteOne(Source source, string[] slotTypes)
    {
        (RootNodeInfo root, IConnectionsFileCryptography? openFile) = OpenFile(source);

        string export = Export.CreateXmlExportSerializer(root, new SaveFilter(), SaveFormat.mRXML, openFile)
                              .Serialize(root);

        Assert.That(SlotTypes(export), Is.EqualTo(slotTypes));
    }

    /// <summary>
    /// Opened with the plain certificate slot, the password is not known: the certificate+password
    /// slot cannot be wrapped again and is left out; the plain one is carried.
    /// </summary>
    [Test]
    public void ACertificatePasswordSlotIsLeftOutWhenThePasswordIsNotKnown()
    {
        ConnectionTreeModel open = Load(Save(FilePassword, (_rsa, false), (_ecc, true)),
                                        new TestCertificateSource(_rsa), NoPrompt);

        string export = ExportXml(open, SaveFormat.mRXML);

        Assert.Multiple(() =>
        {
            Assert.That(SlotTypes(export), Is.EqualTo(s_certificate));
            Assert.That(ThumbprintsOf(export), Is.EqualTo(new[] { _rsa.Thumbprint }));
        });
    }

    /// <summary>
    /// The warning appears exactly when the export would open with less than the open file needs:
    /// readable by anyone, or with the password alone where every way into the file needs a
    /// certificate (#415). Declining it writes nothing and shows no failure.
    /// </summary>
    [TestCase(Source.Password, SaveFormat.mRXML, ExportWeakness.None)]
    [TestCase(Source.Password, SaveFormat.mRXML29, ExportWeakness.None)]
    [TestCase(Source.Obfuscated, SaveFormat.mRXML, ExportWeakness.None)]
    [TestCase(Source.Obfuscated, SaveFormat.mRXML29, ExportWeakness.None)]
    [TestCase(Source.NoOpenFile, SaveFormat.mRXML, ExportWeakness.None)]
    [TestCase(Source.CertificateOnly, SaveFormat.mRXML, ExportWeakness.None)]
    [TestCase(Source.CertificateOnly, SaveFormat.mRXML29, ExportWeakness.ReadableByAnyone)]
    [TestCase(Source.PasswordAndCertificateOpenedWithCertificate, SaveFormat.mRXML, ExportWeakness.None)]
    [TestCase(Source.PasswordAndCertificateOpenedWithCertificate, SaveFormat.mRXML29,
              ExportWeakness.ReadableByAnyone)]
    [TestCase(Source.CertificatePasswordOpenedWithCertificate, SaveFormat.mRXML, ExportWeakness.None)]
    [TestCase(Source.CertificatePasswordOpenedWithCertificate, SaveFormat.mRXML29,
              ExportWeakness.ReadableByAnyone)]
    [TestCase(Source.PasswordRemovedSinceOpening, SaveFormat.mRXML, ExportWeakness.ReadableByAnyone)]
    [TestCase(Source.PasswordRemovedSinceOpening, SaveFormat.mRXML29, ExportWeakness.ReadableByAnyone)]
    [TestCase(Source.CertificatePasswordOnly, SaveFormat.mRXML, ExportWeakness.None)]
    [TestCase(Source.CertificatePasswordOnly, SaveFormat.mRXML29, ExportWeakness.OpensWithLess)]
    [TestCase(Source.CertificatePasswordOnlyPasswordChangedSinceOpening, SaveFormat.mRXML29,
              ExportWeakness.OpensWithLess)]
    [TestCase(Source.PasswordAndCertificatePassword, SaveFormat.mRXML, ExportWeakness.None)]
    [TestCase(Source.PasswordAndCertificatePassword, SaveFormat.mRXML29, ExportWeakness.None)]
    [TestCase(Source.CertificateOnlyPasswordSetSinceOpening, SaveFormat.mRXML, ExportWeakness.None)]
    [TestCase(Source.CertificateOnlyPasswordSetSinceOpening, SaveFormat.mRXML29, ExportWeakness.None)]
    public void TheWarningAppearsExactlyWhenTheExportWouldBeWeaker(
        Source source,
        SaveFormat format,
        ExportWeakness weakness)
    {
        (RootNodeInfo root, IConnectionsFileCryptography? openFile) = OpenFile(source);
        bool weaker = weakness != ExportWeakness.None;

        bool written = Export.SaveExportFile(_exportFile, format, new SaveFilter(), root, openFile);

        Assert.Multiple(() =>
        {
            Assert.That(_confirmations, weaker ? Is.EqualTo(new[] { _exportFile }) : Is.Empty);
            Assert.That(_weaknesses, weaker ? Is.EqualTo(new[] { weakness }) : Is.Empty);
            Assert.That(written, Is.EqualTo(!weaker));
            Assert.That(File.Exists(_exportFile), Is.EqualTo(!weaker), "declined, nothing is written");
            Assert.That(_failures, Is.Empty, "declining is not a failure");
        });
    }

    /// <summary>Confirmed, the weaker export is written as it always was: obfuscated only.</summary>
    [TestCase(SaveFormat.mRXML)]
    [TestCase(SaveFormat.mRXML29)]
    public void AConfirmedWeakerExportIsWritten(SaveFormat format)
    {
        _confirmAnswer = true;
        (RootNodeInfo root, IConnectionsFileCryptography? openFile) = OpenFile(Source.PasswordRemovedSinceOpening);

        bool written = Export.SaveExportFile(_exportFile, format, new SaveFilter(), root, openFile);

        string export = File.ReadAllText(_exportFile);
        Assert.Multiple(() =>
        {
            Assert.That(written, Is.True);
            Assert.That(_confirmations, Has.Count.EqualTo(1));
            Assert.That(PasswordOf(Load(export, new TestCertificateSource(), NoPrompt)),
                        Is.EqualTo(ConnectionPassword));
            if (format == SaveFormat.mRXML)
            {
                Assert.That(SlotTypes(export), Is.EqualTo(s_obfuscated));
            }
        });
    }

    /// <summary>A 3.0 export with a password slot only, as before, when the file has no certificate slot.</summary>
    [Test]
    public void APasswordFileExportsWithAPasswordSlotOnly()
    {
        ConnectionTreeModel open = Load(Save(FilePassword), new TestCertificateSource(), () => FilePassword);

        Assert.That(SlotTypes(ExportXml(open, SaveFormat.mRXML)), Is.EqualTo(s_password));
    }

    public enum Source
    {
        Password,
        Obfuscated,
        NoOpenFile,
        CertificateOnly,
        PasswordAndCertificateOpenedWithCertificate,
        CertificatePasswordOpenedWithCertificate,
        PasswordRemovedSinceOpening,
        CertificatePasswordOnly,
        CertificatePasswordOnlyPasswordChangedSinceOpening,
        PasswordAndCertificatePassword,
        CertificateOnlyPasswordSetSinceOpening
    }

    private (RootNodeInfo Root, IConnectionsFileCryptography? OpenFile) OpenFile(Source source)
    {
        ConnectionTreeModel model;
        switch (source)
        {
            case Source.Password:
                model = Load(Save(FilePassword), new TestCertificateSource(), () => FilePassword);
                break;
            case Source.Obfuscated:
                model = Load(Save(null), new TestCertificateSource(), NoPrompt);
                break;
            case Source.NoOpenFile:
                ConnectionTreeModel unsaved = BuildModel(null);
                return (Root(unsaved), null);
            case Source.CertificateOnly:
                model = Load(SaveCertificateOnly(_rsa), new TestCertificateSource(_rsa), NoPrompt);
                break;
            case Source.PasswordAndCertificateOpenedWithCertificate:
                model = Load(Save(FilePassword, (_rsa, false)), new TestCertificateSource(_rsa), NoPrompt);
                break;
            case Source.CertificatePasswordOpenedWithCertificate:
                // Opened with the plain certificate slot, so the password, which the
                // certificate+password slot needs as well, is not known.
                model = Load(Save(FilePassword, (_rsa, false), (_ecc, true)),
                             new TestCertificateSource(_rsa), NoPrompt);
                break;
            case Source.PasswordRemovedSinceOpening:
                model = Load(Save(FilePassword), new TestCertificateSource(), () => FilePassword);
                Root(model).PasswordString = "";
                break;
            case Source.CertificatePasswordOnly:
                model = Load(SaveCertificateOnly(_ecc, withPassword: true),
                             new TestCertificateSource(_ecc), () => FilePassword);
                break;
            case Source.CertificatePasswordOnlyPasswordChangedSinceOpening:
                model = Load(SaveCertificateOnly(_ecc, withPassword: true),
                             new TestCertificateSource(_ecc), () => FilePassword);
                Root(model).PasswordString = "another file password of some length";
                break;
            case Source.PasswordAndCertificatePassword:
                model = Load(Save(FilePassword, (_ecc, true)), new TestCertificateSource(_ecc), () => FilePassword);
                break;
            case Source.CertificateOnlyPasswordSetSinceOpening:
                model = Load(SaveCertificateOnly(_rsa), new TestCertificateSource(_rsa), NoPrompt);
                Root(model).PasswordString = FilePassword;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(source), source, null);
        }

        return (Root(model), model.FileCryptography);
    }

    private static string ExportXml(ConnectionTreeModel open, SaveFormat format)
    {
        RootNodeInfo root = Root(open);
        return Export.CreateXmlExportSerializer(root, new SaveFilter(), format, open.FileCryptography)
                     .Serialize(root);
    }

    private string Save(string? filePassword, params (X509Certificate2 Certificate, bool WithPassword)[] slots)
    {
        var source = new TestCertificateSource(_rsa, _ecc);
        var fileCryptography = ConfVersion30FileCryptography.Create(
            filePassword, ConfVersion30Iterations.Minimum, EncryptionScope.FullFile);
        foreach ((X509Certificate2 certificate, bool withPassword) in slots)
        {
            fileCryptography = fileCryptography.WithCertificateSlot(
                certificate, withPassword, ConfVersion30Iterations.Minimum, source);
        }

        return Serialize(BuildModel(filePassword), fileCryptography);
    }

    /// <summary>A file whose only slot is the certificate's: the password slot removed after adding it.</summary>
    private string SaveCertificateOnly(X509Certificate2 certificate, bool withPassword = false)
    {
        var source = new TestCertificateSource(_rsa, _ecc);
        ConfVersion30FileCryptography fileCryptography =
            ConfVersion30FileCryptography.Create(
                    FilePassword, ConfVersion30Iterations.Minimum, EncryptionScope.FullFile)
                .WithCertificateSlot(certificate, withPassword, ConfVersion30Iterations.Minimum, source);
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
            Hostname = Hostname,
            Password = ConnectionPassword
        };
        connection.Inheritance.TurnOffInheritanceCompletely();
        root.AddChild(connection);
        var model = new ConnectionTreeModel();
        model.AddRootNode(root);
        return model;
    }

    private static ConnectionTreeModel Load(string xml, ICertificateSource source, Func<string?> prompt)
    {
        return TryLoad(xml, source, prompt) ?? throw new AssertionException("The file did not load.");
    }

    /// <summary>The file, or null when no slot opened it.</summary>
    private static ConnectionTreeModel? TryLoad(string xml, ICertificateSource source, Func<string?> prompt)
    {
        var deserializer = new XmlConnectionsDeserializer(prompt)
        {
            CertificateSource = source,
            PasswordKeyDerivation = new ConfVersion30FileCryptographyTests.CountingKeyDerivation()
        };
        return deserializer.Deserialize(xml);
    }

    /// <summary>The file-key id that the first slot of <paramref name="type"/> in the file opens to.</summary>
    private static string OpenSlot(string xml, string type, string password, ICertificateSource source)
    {
        var slots = SlotElements(xml).Select(KeySlotXml.Parse).ToList();
        KeySlot slot = slots[SlotTypes(xml).ToList().IndexOf(type)];
        byte[]? secret = slot.Certificate == null ? null : CertificateKeySlots.RecoverSecret(slot.Certificate, source);
        return ConfVersion30FileCryptography.Open(
                slots, slot, password, secret, EncryptionScope.FullFile, Pbkdf2HmacSha512KeyDerivation.Instance)
            .FileKeyId;
    }

    private static string? NoPrompt()
    {
        throw new AssertionException("The load asked for a password.");
    }

    private static RootNodeInfo Root(ConnectionTreeModel model)
    {
        return (RootNodeInfo)model.RootNodes[0];
    }

    private static string PasswordOf(ConnectionTreeModel model)
    {
        return model.GetRecursiveChildList().Single().Password;
    }

    private static string KeyId(ConnectionTreeModel model)
    {
        return ((ConfVersion30FileCryptography)model.FileCryptography!).FileKeyId;
    }

    private static List<XmlElement> SlotElements(string xml)
    {
        var document = new XmlDocument();
        document.LoadXml(xml);
        return document.DocumentElement!.ChildNodes.OfType<XmlElement>()
            .Where(element => element.Name == "KeySlot")
            .ToList();
    }

    private static string[] SlotTypes(string xml)
    {
        return SlotElements(xml).Select(slot => slot.GetAttribute("Type")).ToArray();
    }

    private static string[] ThumbprintsOf(string xml)
    {
        return SlotElements(xml).Select(slot => slot.GetAttribute("Thumbprint")).ToArray();
    }
}
