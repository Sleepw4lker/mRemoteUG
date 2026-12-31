using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using System.Xml.Schema;

using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Security;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config.Serializers.ConnectionSerializers.Xml;

public class ValidateXmlSchemas
{
    private static readonly string[] s_slotTypes =
        ["password", "obfuscated", "certificate", "certificate+password", "mlkem-hybrid"];

    private readonly XmlConnectionsSerializer _serializer;
    private readonly ConnectionTreeModel _connectionTreeModel;
    private readonly XmlReaderSettings _xmlReaderSettings;

    public ValidateXmlSchemas()
    {
        _connectionTreeModel = ConnectionTreeModelBuilder.Build();
        IConnectionsFileCryptography fileCryptography = TestFileCryptography.ConfVersion29(
            _connectionTreeModel.RootNodes.OfType<RootNodeInfo>().First().PasswordString);
        var connectionNodeSerializer = new XmlConnectionNodeSerializer(fileCryptography, new SaveFilter());
        _serializer = new XmlConnectionsSerializer(fileCryptography, connectionNodeSerializer);
        _xmlReaderSettings = new XmlReaderSettings
        {
            ValidationType = ValidationType.Schema,
            ValidationFlags = XmlSchemaValidationFlags.ProcessInlineSchema |
                              XmlSchemaValidationFlags.ProcessSchemaLocation |
                              XmlSchemaValidationFlags.ReportValidationWarnings
        };
    }

    [Test]
    public void ValidateSchema()
    {
        var sb = new StringBuilder();
        string xml = _serializer.Serialize(_connectionTreeModel);

        string schemaFile = GetTargetPath("mremoteng_confcons_v2_9.xsd");
        _xmlReaderSettings.Schemas.Add("http://mremoteng.org", schemaFile);
        _xmlReaderSettings.ValidationEventHandler += (sender, args) =>
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{args.Severity}: {args.Message}");
        };

        using (Stream stream = GenerateStreamFromString(xml))
        {
            var reader = XmlReader.Create(stream, _xmlReaderSettings);
            while (reader.Read())
            {
                ;
            }
        }

        Assert.That(sb.ToString(), Is.Empty);
    }

    /// <summary>
    /// A 3.0 file, per-value and fully encrypted, against the 3.0 schema: the key slot first,
    /// then the connections or the one encrypted element, in the same XML namespace as 2.9
    /// (ADR-0024).
    /// </summary>
    [TestCase(EncryptionScope.PerValue, null)]
    [TestCase(EncryptionScope.FullFile, null)]
    [TestCase(EncryptionScope.FullFile, "file password")]
    public void ValidateSchema30(EncryptionScope scope, string? filePassword)
    {
        Assert.That(SchemaErrors30(ConfVersion30FileCryptography.Create(filePassword, 100_000, scope)), Is.Empty);
    }

    /// <summary>A 3.0 file with an RSA certificate slot and an ECC certificate+password slot (ADR-0056).</summary>
    [Test]
    public void ValidateSchema30WithCertificateSlots()
    {
        using X509Certificate2 rsa = TestCertificates.Rsa();
        using X509Certificate2 ecc = TestCertificates.Ecdh(ECCurve.NamedCurves.nistP256);
        var source = new TestCertificateSource(rsa, ecc);
        ConfVersion30FileCryptography fileCryptography =
            ConfVersion30FileCryptography.Create("file password", 100_000, EncryptionScope.FullFile)
                .WithCertificateSlot(rsa, false, 100_000, source)
                .WithCertificateSlot(ecc, true, 100_000, source);

        Assert.That(SchemaErrors30(fileCryptography), Is.Empty);
    }

    private string SchemaErrors30(IConnectionsFileCryptography fileCryptography)
    {
        var errors = new StringBuilder();
        var connectionNodeSerializer = new XmlConnectionNodeSerializer(fileCryptography, new SaveFilter());
        string xml = new XmlConnectionsSerializer(fileCryptography, connectionNodeSerializer)
            .Serialize(_connectionTreeModel);
        var settings = new XmlReaderSettings
        {
            ValidationType = ValidationType.Schema,
            ValidationFlags = XmlSchemaValidationFlags.ReportValidationWarnings
        };
        settings.Schemas.Add("http://mremoteng.org", GetTargetPath("mremoteng_confcons_v3_0.xsd"));
        settings.ValidationEventHandler += (sender, args) =>
        {
            errors.AppendLine(CultureInfo.InvariantCulture, $"{args.Severity}: {args.Message}");
        };

        using (Stream stream = GenerateStreamFromString(xml))
        {
            var reader = XmlReader.Create(stream, settings);
            while (reader.Read())
            {
                ;
            }
        }

        return errors.ToString();
    }

    /// <summary>
    /// The 3.0 schema names every slot type, the reserved one included, so a file with one still
    /// validates.
    /// </summary>
    [Test]
    public void TheSchema30NamesEverySlotType()
    {
        string schema = File.ReadAllText(GetTargetPath("mremoteng_confcons_v3_0.xsd"));

        Assert.Multiple(() =>
        {
            foreach (string slotType in s_slotTypes)
            {
                Assert.That(schema, Does.Contain($"<xs:enumeration value=\"{slotType}\" />"));
            }
        });
    }

    public static string GetTargetPath(string fileName, [CallerFilePath] string sourceFilePath = "")
    {
        const string debugOrRelease =
#if DEBUG
            "Debug";
#else
            "Release";
#endif

        string? path = Path.GetDirectoryName(sourceFilePath);
        string filePath = $@"{path}\..\..\..\..\bin\{debugOrRelease}\Schemas\{fileName}";
        return filePath;
    }

    private static MemoryStream GenerateStreamFromString(string s)
    {
        var stream = new MemoryStream();
        var writer = new StreamWriter(stream);
        writer.Write(s);
        writer.Flush();
        stream.Position = 0;
        return stream;
    }
}
