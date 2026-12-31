using mRemoteUG.Security;
using mRemoteUG.Security.SymmetricEncryption;

using NUnit.Framework;

namespace mRemoteUG.Tests.Security;

public class ConfVersion29FileCryptographyTests
{
    private const string FilePassword = "file pw";

    [TestCase(EncryptionScope.PerValue)]
    [TestCase(EncryptionScope.FullFile)]
    public void ItKeepsTheProfileItWasGiven(EncryptionScope scope)
    {
        var profile = EncryptionProfile.ForConfVersion29(5000, scope);

        var fileCryptography = new ConfVersion29FileCryptography(profile, FilePassword);

        Assert.That(fileCryptography.Profile, Is.EqualTo(profile));
    }

    /// <summary>
    /// A value and a document are each the provider's envelope under the file password, at the
    /// profile's iteration count: what any 2.9 reader decrypts.
    /// </summary>
    [Test]
    public void ValuesAndDocumentsAreTheProvidersEnvelopeUnderTheFilePassword()
    {
        var fileCryptography = new ConfVersion29FileCryptography(
            EncryptionProfile.ForConfVersion29(5000, EncryptionScope.FullFile), FilePassword);
        var reader = new AeadCryptographyProvider { KeyDerivationIterations = 5000 };

        string value = fileCryptography.EncryptValue("Password", "secret");
        string document = fileCryptography.EncryptDocument("<Node />");

        Assert.Multiple(() =>
        {
            Assert.That(reader.Decrypt(value, FilePassword), Is.EqualTo("secret"));
            Assert.That(reader.Decrypt(document, FilePassword), Is.EqualTo("<Node />"));
            Assert.That(fileCryptography.DecryptValue("Password", value), Is.EqualTo("secret"));
            Assert.That(fileCryptography.DecryptDocument(document), Is.EqualTo("<Node />"));
        });
    }

    [Test]
    public void AValueUnderAnotherPasswordIsAnEncryptionException()
    {
        string otherFilesValue = new AeadCryptographyProvider().Encrypt("secret", "another password");
        var fileCryptography = new ConfVersion29FileCryptography(
            EncryptionProfile.ForConfVersion29(1000, EncryptionScope.PerValue), FilePassword);

        Assert.That(() => fileCryptography.DecryptValue("Password", otherFilesValue),
                    Throws.InstanceOf<EncryptionException>());
    }

    /// <summary>An empty attribute is an empty value, as the reader always took it.</summary>
    [Test]
    public void AnEmptyValueDecryptsToEmpty()
    {
        var fileCryptography = new ConfVersion29FileCryptography(
            EncryptionProfile.ForConfVersion29(1000, EncryptionScope.FullFile), FilePassword);

        Assert.Multiple(() =>
        {
            Assert.That(fileCryptography.DecryptValue("Password", ""), Is.Empty);
            Assert.That(fileCryptography.DecryptDocument(""), Is.Empty);
        });
    }

    [Test]
    public void AProfileOfAnotherVersionIsRefused()
    {
        EncryptionProfile profile =
            EncryptionProfile.ForConfVersion29(1000, EncryptionScope.PerValue) with { FormatVersion = "3.0" };

        Assert.That(() => new ConfVersion29FileCryptography(profile, FilePassword),
                    Throws.ArgumentException.With.Message.Contains("3.0"));
    }

#pragma warning disable CS0618 // Twofish is obsolete: it is kept only so that it can be refused.
    [Test]
    public void AProfileWithAnotherCipherIsRefused()
    {
        EncryptionProfile profile =
            EncryptionProfile.ForConfVersion29(1000, EncryptionScope.PerValue) with
            {
                CipherEngine = BlockCipherEngines.Twofish
            };

        Assert.That(() => new ConfVersion29FileCryptography(profile, FilePassword),
                    Throws.InstanceOf<UnsupportedEncryptionException>());
    }
#pragma warning restore CS0618
}
