using mRemoteUG.Security;

using NUnit.Framework;

namespace mRemoteUG.Tests.Security;

public class EncryptionNamesTests
{
    [TestCase("AES", BlockCipherEngines.AES)]
    [TestCase("aes", BlockCipherEngines.AES)]
#pragma warning disable CS0618 // Twofish is obsolete: a known name, refused later as unsupported.
    [TestCase("Twofish", BlockCipherEngines.Twofish)]
#pragma warning restore CS0618
    public void AKnownCipherNameIsReadIgnoringCase(string declared, BlockCipherEngines expected)
    {
        Assert.That(EncryptionNames.Parse<BlockCipherEngines>("EncryptionEngine", declared), Is.EqualTo(expected));
    }

    [TestCase("Pbkdf2HmacSha1")]
    [TestCase("pbkdf2hmacsha1")]
    public void AKnownKeyDerivationNameIsRead(string declared)
    {
        Assert.That(EncryptionNames.Parse<KeyDerivationFunction>("Kdf", declared),
                    Is.EqualTo(KeyDerivationFunction.Pbkdf2HmacSha1));
    }

    /// <summary>
    /// Anything that is not one of the enum's names is refused, naming the attribute and the
    /// name as written: an unknown cipher or key derivation is never read as the first
    /// member. Enum.TryParse would accept a number, a comma list and surrounding blanks.
    /// </summary>
    [TestCase("ChaCha20")]
    [TestCase("0")]
    [TestCase("1")]
    [TestCase("AES, Twofish")]
    [TestCase(" AES")]
    [TestCase("")]
    public void AnUnknownCipherNameIsRefusedByName(string declared)
    {
        UnknownEncryptionNameException? refused = Assert.Throws<UnknownEncryptionNameException>(
            () => EncryptionNames.Parse<BlockCipherEngines>("EncryptionEngine", declared));

        Assert.Multiple(() =>
        {
            Assert.That(refused?.AttributeName, Is.EqualTo("EncryptionEngine"));
            Assert.That(refused?.DeclaredName, Is.EqualTo(declared));
            Assert.That(refused?.Message, Does.Contain("EncryptionEngine").And.Contain($"'{declared}'"));
        });
    }

    [TestCase("Argon2id")]
    [TestCase("Pbkdf2HmacSha256")]
    public void AnUnknownKeyDerivationNameIsRefusedByName(string declared)
    {
        UnknownEncryptionNameException? refused = Assert.Throws<UnknownEncryptionNameException>(
            () => EncryptionNames.Parse<KeyDerivationFunction>("Kdf", declared));

        Assert.That(refused?.Message, Does.Contain("Kdf").And.Contain($"'{declared}'"));
    }

    /// <summary>
    /// The refusal is a statement about the file, not a wrong password: the load treats an
    /// EncryptionException from a decryption as one and prompts.
    /// </summary>
    [Test]
    public void TheRefusalIsNotAnEncryptionFailure()
    {
        Exception refused = new UnknownEncryptionNameException("EncryptionEngine", "ChaCha20");

        Assert.That(refused, Is.Not.InstanceOf<EncryptionException>());
    }
}
