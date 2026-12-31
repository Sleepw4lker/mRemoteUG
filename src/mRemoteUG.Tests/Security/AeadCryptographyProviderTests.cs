using System.Text;

using mRemoteUG.Security;
using mRemoteUG.Security.Factories;
using mRemoteUG.Security.SymmetricEncryption;

using NUnit.Framework;


namespace mRemoteUG.Tests.Security;

public class AeadCryptographyProviderTests
{
    // NUnit builds the fixture once and no test here reassigns any of these, so they are
    // initialized where they are declared. That retires a [SetUp] whose only job was to
    // assign them, and a [TearDown] that nulled one of them for no one: NUnit discards
    // the fixture regardless.
    private readonly AeadCryptographyProvider _cryptographyProvider = new AeadCryptographyProvider();
    private readonly string _encryptionKey = "mypassword111111";
    private readonly string _plainText = "MySecret!";

    [Test]
    public void EncryptionOutputsBase64String()
    {
        string cipherText = _cryptographyProvider.Encrypt(_plainText, _encryptionKey);
        byte[] buffer = new byte[cipherText.Length];
        Assert.That(Convert.TryFromBase64String(cipherText, buffer, out _), Is.True);
    }

    [Test]
    public void DecryptedTextIsEqualToOriginalPlainText()
    {
        ICryptographyProvider cryptoProvider =
            new CryptoProviderFactory(BlockCipherEngines.AES, BlockCipherModes.GCM).Build();
        string cipherText = cryptoProvider.Encrypt(_plainText, _encryptionKey);
        string? decryptedCipherText = cryptoProvider.Decrypt(cipherText, _encryptionKey);
        Assert.That(decryptedCipherText, Is.EqualTo(_plainText));
    }

    [Test]
    public void EncryptingTheSameValueReturnsNewCipherTextEachTime()
    {
        string cipherText1 = _cryptographyProvider.Encrypt(_plainText, _encryptionKey);
        string cipherText2 = _cryptographyProvider.Encrypt(_plainText, _encryptionKey);
        Assert.That(cipherText1, Is.Not.EqualTo(cipherText2));
    }

    [Test]
    public void DecryptionFailureThrowsException()
    {
        string cipherText = _cryptographyProvider.Encrypt(_plainText, _encryptionKey);
        Func<string?> decryptMethod =
            () => _cryptographyProvider.Decrypt(cipherText, "wrongKey");
        Assert.That(decryptMethod, Throws.TypeOf<EncryptionException>());
    }

    /// <summary>
    /// A key of spaces is refused by the password check, saying so, before any key is derived;
    /// it does not get as far as failing to authenticate.
    /// </summary>
    [Test]
    public void DecryptingWithAWhitespaceKeyIsRejectedBeforeDecryption()
    {
        string cipherText = _cryptographyProvider.Encrypt(_plainText, _encryptionKey);
        var provider = new KeyCapturingProvider();

        Assert.Multiple(() =>
        {
            // No key made only of spaces can authenticate anything, so it is rejected the way a wrong
            // key is: PasswordAuthenticator reads EncryptionException as "ask again" (#199).
            Assert.That(() => provider.Decrypt(cipherText, "   "),
                        Throws.TypeOf<EncryptionException>().With.Message.Contains("Must have a password"));
            Assert.That(provider.DerivedKeys, Is.Empty);
        });
    }

    /// <summary>A derived key of the wrong length is the provider's own mistake, not a wrong password.</summary>
    [Test]
    public void DecryptingWithADerivedKeyOfTheWrongLengthIsRefused()
    {
        string cipherText = _cryptographyProvider.Encrypt(_plainText, _encryptionKey);

        Assert.That(() => new ShortKeyProvider().Decrypt(cipherText, _encryptionKey),
                    Throws.ArgumentException.With.Message.Contains("Key needs to be 256 bit"));
    }

    [Test]
    public void AOneCharacterKeyRoundTrips()
    {
        string key = "k";

        string cipherText = _cryptographyProvider.Encrypt(_plainText, key);

        Assert.That(_cryptographyProvider.Decrypt(cipherText, key), Is.EqualTo(_plainText));
    }

    [Test]
    public void EncryptZeroesTheDerivedKey()
    {
        var provider = new KeyCapturingProvider();

        provider.Encrypt(_plainText, _encryptionKey);

        AssertEveryKeyWasDerivedAndZeroed(provider);
    }

    [Test]
    public void DecryptZeroesTheDerivedKey()
    {
        string cipherText = _cryptographyProvider.Encrypt(_plainText, _encryptionKey);
        var provider = new KeyCapturingProvider();

        Assert.That(provider.Decrypt(cipherText, _encryptionKey), Is.EqualTo(_plainText));
        AssertEveryKeyWasDerivedAndZeroed(provider);
    }

    [Test]
    public void DecryptWithAWrongKeyStillZeroesTheDerivedKey()
    {
        string cipherText = _cryptographyProvider.Encrypt(_plainText, _encryptionKey);
        var provider = new KeyCapturingProvider();

        Assert.Throws<EncryptionException>(() => provider.Decrypt(cipherText, "wrongKey"));
        AssertEveryKeyWasDerivedAndZeroed(provider);
    }

    private static void AssertEveryKeyWasDerivedAndZeroed(KeyCapturingProvider provider)
    {
        Assert.That(provider.DerivedKeys, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            // The copy taken at derivation shows there was a key to wipe, so an all-zero array
            // afterwards means it was wiped, not that it never held anything.
            Assert.That(provider.KeysAsDerived[0], Has.Some.Not.EqualTo(0));
            Assert.That(provider.DerivedKeys[0], Has.Length.EqualTo(32));
            Assert.That(provider.DerivedKeys[0], Is.All.EqualTo(0));
        });
    }

    /// <summary>Derives a 128-bit key where the provider expects 256 bits.</summary>
    private sealed class ShortKeyProvider : AeadCryptographyProvider
    {
        protected override byte[] DeriveKey(string password, byte[] salt)
        {
            return base.DeriveKey(password, salt)[..16];
        }
    }

    /// <summary>Keeps the derived key arrays, to look at them after the provider is done.</summary>
    private sealed class KeyCapturingProvider : AeadCryptographyProvider
    {
        public List<byte[]> DerivedKeys { get; } = [];
        public List<byte[]> KeysAsDerived { get; } = [];

        protected override byte[] DeriveKey(string password, byte[] salt)
        {
            byte[] key = base.DeriveKey(password, salt);
            DerivedKeys.Add(key);
            KeysAsDerived.Add((byte[])key.Clone());
            return key;
        }
    }

    [Test]
    public void EncryptZeroesThePlainTextBytes()
    {
        var provider = new PlainTextCapturingProvider();

        provider.Encrypt(_plainText, _encryptionKey);

        AssertThePlainTextWasZeroed(provider.PlainTexts, provider.PlainTextsAsSeen);
    }

    [Test]
    public void EncryptThatFailsStillZeroesThePlainTextBytes()
    {
        var provider = new PlainTextCapturingProvider();

        // The key is refused after the plain text has been encoded.
        Assert.Throws<ArgumentException>(() => provider.Encrypt(_plainText, " "));
        AssertThePlainTextWasZeroed(provider.PlainTexts, provider.PlainTextsAsSeen);
    }

    [Test]
    public void DecryptZeroesThePlainTextBytes()
    {
        string cipherText = _cryptographyProvider.Encrypt(_plainText, _encryptionKey);
        var provider = new PlainTextCapturingProvider();

        Assert.That(provider.Decrypt(cipherText, _encryptionKey), Is.EqualTo(_plainText));
        AssertThePlainTextWasZeroed(provider.PlainTexts, provider.PlainTextsAsSeen);
    }

    [Test]
    public void DecryptThatFailsAfterDecryptingStillZeroesThePlainTextBytes()
    {
        // A wrong key or a bad tag cannot test this: AesGcm is documented to clear its output
        // itself when the tag does not match, and the array never reaches DecodePlainText. A decode
        // failure is the failure that happens while the buffer holds the decrypted bytes.
        // Latin-1 'é' is 0xE9, which strict UTF-8 refuses.
        string cipherText = new AeadCryptographyProvider(Encoding.Latin1).Encrypt("é", _encryptionKey);
        var provider = new PlainTextCapturingProvider(new UTF8Encoding(false, throwOnInvalidBytes: true));

        Assert.Throws<DecoderFallbackException>(() => provider.Decrypt(cipherText, _encryptionKey));
        AssertThePlainTextWasZeroed(provider.PlainTexts, provider.PlainTextsAsSeen);
    }

    private static void AssertThePlainTextWasZeroed(List<byte[]> plainTexts, List<byte[]> plainTextsAsSeen)
    {
        Assert.That(plainTexts, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            // As with the key: the copy shows the array held the plain text, so all zeros
            // afterwards means it was wiped.
            Assert.That(plainTextsAsSeen[0], Has.Some.Not.EqualTo(0));
            Assert.That(plainTexts[0], Is.All.EqualTo(0));
        });
    }

    /// <summary>Keeps the plain text byte arrays, to look at them after the provider is done.</summary>
    private sealed class PlainTextCapturingProvider : AeadCryptographyProvider
    {
        public PlainTextCapturingProvider()
        {
        }

        public PlainTextCapturingProvider(Encoding encoding)
            : base(encoding)
        {
        }

        public List<byte[]> PlainTexts { get; } = [];
        public List<byte[]> PlainTextsAsSeen { get; } = [];

        protected override byte[] EncodePlainText(string plainText)
        {
            byte[] bytes = base.EncodePlainText(plainText);
            PlainTexts.Add(bytes);
            PlainTextsAsSeen.Add((byte[])bytes.Clone());
            return bytes;
        }

        protected override string DecodePlainText(byte[] plainText)
        {
            PlainTexts.Add(plainText);
            PlainTextsAsSeen.Add((byte[])plainText.Clone());
            return base.DecodePlainText(plainText);
        }
    }

    [Test]
    public void GetCipherEngine()
    {
        ICryptographyProvider cryptoProvider =
            new CryptoProviderFactory(BlockCipherEngines.AES, BlockCipherModes.GCM).Build();
        Assert.That(cryptoProvider.CipherEngine, Is.EqualTo(BlockCipherEngines.AES));
    }

    [Test]
    public void GetCipherMode()
    {
        ICryptographyProvider cryptoProvider =
            new CryptoProviderFactory(BlockCipherEngines.AES, BlockCipherModes.GCM).Build();
        Assert.That(cryptoProvider.CipherMode, Is.EqualTo(BlockCipherModes.GCM));
    }

    [Test]
    public void TamperedCipherTextIsRejected()
    {
        string cipherText = _cryptographyProvider.Encrypt(_plainText, _encryptionKey);
        byte[] raw = Convert.FromBase64String(cipherText);

        // Flip a bit inside the ciphertext body, past the 16-byte salt and 12-byte nonce.
        raw[30] ^= 0x01;

        Assert.Throws<EncryptionException>(
            () => _cryptographyProvider.Decrypt(Convert.ToBase64String(raw), _encryptionKey));
    }

    [Test]
    public void TamperedAuthenticationTagIsRejected()
    {
        string cipherText = _cryptographyProvider.Encrypt(_plainText, _encryptionKey);
        byte[] raw = Convert.FromBase64String(cipherText);

        // The tag is the last 16 bytes.
        raw[raw.Length - 1] ^= 0x01;

        Assert.Throws<EncryptionException>(
            () => _cryptographyProvider.Decrypt(Convert.ToBase64String(raw), _encryptionKey));
    }

    /// <summary>
    /// Pins the on-disk envelope: salt 16, nonce 12, ciphertext, tag 16. The nonce length is
    /// not a free choice - AesGcm accepts 12 bytes and nothing else - so a change here means
    /// every stored password has become unreadable, which should fail loudly rather than in
    /// the field.
    /// </summary>
    [Test]
    public void EnvelopeIsSaltThenNonceThenCipherTextThenTag()
    {
        byte[] raw = Convert.FromBase64String(_cryptographyProvider.Encrypt(_plainText, _encryptionKey));
        Assert.That(raw.Length, Is.EqualTo(16 + 12 + _plainText.Length + 16));
    }
}
