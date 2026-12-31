using System.Globalization;
using System.Xml.Linq;

using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Security;
using mRemoteUG.Security.SymmetricEncryption;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config.Serializers.ConnectionSerializers.Xml;

public class XmlRootNodeSerializerTests
{
    // Rebuilt for every test in Setup: tests change the password.
    private readonly AeadCryptographyProvider _cryptographyProvider = new AeadCryptographyProvider();
    private RootNodeInfo _rootNodeInfo = null!;

    [SetUp]
    public void Setup()
    {
        _rootNodeInfo = new RootNodeInfo(RootNodeType.Connection);
    }

    [Test]
    public void RootElementNamedConnections()
    {
        XElement element = XmlRootNodeSerializer.SerializeRootNodeInfo(_rootNodeInfo, FileCryptography());
        Assert.That(element.Name.LocalName, Is.EqualTo("Connections"));
    }

    [Test]
    public void RootElementDeclaresTheMrngNamespacePrefix()
    {
        XElement element = XmlRootNodeSerializer.SerializeRootNodeInfo(_rootNodeInfo, FileCryptography());
        string? attributeValue = element.Attribute(XNamespace.Xmlns + "mrng")?.Value;
        Assert.That(attributeValue, Is.EqualTo("http://mremoteng.org"));
    }

    [Test]
    public void RootNodeInfoNameSerialized()
    {
        XElement element = XmlRootNodeSerializer.SerializeRootNodeInfo(_rootNodeInfo, FileCryptography());
        string? attributeValue = element.Attribute(XName.Get("Name"))?.Value;
        Assert.That(attributeValue, Is.EqualTo("Connections"));
    }

    [Test]
    public void EncryptionEngineSerialized()
    {
        XElement element = XmlRootNodeSerializer.SerializeRootNodeInfo(_rootNodeInfo, FileCryptography());
        string? attributeValue = element.Attribute(XName.Get("EncryptionEngine"))?.Value;
        Assert.That(attributeValue, Is.EqualTo(BlockCipherEngines.AES.ToString()));
    }

    [Test]
    public void EncryptionModeSerialized()
    {
        XElement element = XmlRootNodeSerializer.SerializeRootNodeInfo(_rootNodeInfo, FileCryptography());
        string? attributeValue = element.Attribute(XName.Get("BlockCipherMode"))?.Value;
        Assert.That(attributeValue, Is.EqualTo(BlockCipherModes.GCM.ToString()));
    }

    [TestCase(1000)]
    [TestCase(1234)]
    [TestCase(9999)]
    [TestCase(10000)]
    public void KdfIterationsSerialized(int iterations)
    {
        XElement element = XmlRootNodeSerializer.SerializeRootNodeInfo(_rootNodeInfo, FileCryptography(iterations));
        string? attributeValue = element.Attribute(XName.Get("KdfIterations"))?.Value;
        Assert.That(attributeValue, Is.EqualTo(iterations.ToString(CultureInfo.InvariantCulture)));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FullFileEncryptionFlagSerialized(bool fullFileEncryption)
    {
        XElement element =
            XmlRootNodeSerializer.SerializeRootNodeInfo(
                _rootNodeInfo,
                FileCryptography(scope: fullFileEncryption ? EncryptionScope.FullFile : EncryptionScope.PerValue));
        string attributeValue = element.Attribute(XName.Get("FullFileEncryption"))?.Value
                                ?? throw new AssertionException("The FullFileEncryption attribute is missing.");
        Assert.That(bool.Parse(attributeValue), Is.EqualTo(fullFileEncryption));
    }

    [TestCase("", "ThisIsNotProtected")]
    [TestCase(null, "ThisIsNotProtected")]
    [TestCase("mR3m", "ThisIsNotProtected")]
    [TestCase("customPassword1", "ThisIsProtected")]
    public void ProtectedStringSerialized(string customPassword, string expectedPlainText)
    {
        _rootNodeInfo.PasswordString = customPassword;
        XElement element = XmlRootNodeSerializer.SerializeRootNodeInfo(_rootNodeInfo, FileCryptography());
        string attributeValue = element.Attribute(XName.Get("Protected"))?.Value
                                ?? throw new AssertionException("The Protected attribute is missing.");
        string? attributeValuePlainText =
            _cryptographyProvider.Decrypt(attributeValue, _rootNodeInfo.PasswordString);
        Assert.That(attributeValuePlainText, Is.EqualTo(expectedPlainText));
    }

    /// <summary>
    /// Every format this build writes, it can read (ADR-0051). Writing a version this build
    /// then refuses would make every file it saves unopenable, and the failure would only show
    /// up on the next start. The cases are every profile the saver and the export build.
    /// </summary>
    [TestCaseSource(nameof(ProfilesThisBuildWrites))]
    public void EveryConfVersionThisBuildWritesIsReadable(EncryptionProfile profile)
    {
        IConnectionsFileCryptography fileCryptography = profile.FormatVersion == EncryptionProfile.ConfVersion30
            ? ConfVersion30FileCryptography.Create(null, profile.KeyDerivationIterations, profile.Scope)
            : new ConfVersion29FileCryptography(profile, _rootNodeInfo.PasswordString);

        XElement element = XmlRootNodeSerializer.SerializeRootNodeInfo(_rootNodeInfo, fileCryptography);
        string attributeValue = element.Attribute(XName.Get("ConfVersion"))?.Value ?? "";

        Assert.That(XmlConnectionsDeserializer.IsReadableConfVersion(attributeValue), Is.True,
                    $"ConfVersion \"{attributeValue}\" is written but not read.");
    }

    private static IEnumerable<EncryptionProfile> ProfilesThisBuildWrites()
    {
        yield return EncryptionProfile.ForConfVersion29(1000, EncryptionScope.PerValue);
        yield return EncryptionProfile.ForConfVersion29(1000, EncryptionScope.FullFile);
        yield return EncryptionProfile.ForConfVersion30(210_000, EncryptionScope.PerValue);
        yield return EncryptionProfile.ForConfVersion30(210_000, EncryptionScope.FullFile);
    }

    /// <summary>The file's cryptography, under the root's password as it is when called.</summary>
    private IConnectionsFileCryptography FileCryptography(
        int iterations = 1000,
        EncryptionScope scope = EncryptionScope.PerValue)
    {
        return TestFileCryptography.ConfVersion29(_rootNodeInfo.PasswordString, iterations, scope);
    }
}
