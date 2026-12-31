using System.Security.Cryptography;
using System.Text;

using mRemoteUG.Security;

using NUnit.Framework;

namespace mRemoteUG.Tests.Security;

/// <summary>
/// Format 3.0's cryptography (ADR-0051): the random file key, its HKDF subkeys and id, the
/// password and obfuscated slots, and the per-value envelope.
/// </summary>
/// <remarks>
/// The known-answer vectors were computed outside this code: the PBKDF2 and HKDF ones with
/// Python's hashlib and hmac (NFKC through unicodedata), and the envelope with
/// <see cref="System.Security.Cryptography.AesGcm"/> called directly, with the associated data
/// and the layout written out by hand. A change that alters one of them changes what a 3.0 file
/// looks like on disk.
/// </remarks>
public class ConfVersion30FileCryptographyTests
{
    /// <summary>The file key of the vectors: bytes 0x40 to 0x5f.</summary>
    private static readonly byte[] s_vectorFileKey = Sequence(0x40, 32);

    /// <summary>The nonce of the envelope vector: bytes 0x70 to 0x7b.</summary>
    private static readonly byte[] s_vectorNonce = Sequence(0x70, 12);

    private static readonly byte[] s_vectorSalt = Sequence(0x00, 16);

    private const string VectorFileKeyId = "319767b7016361779dae23de7e51491f";
    private const string VectorPassword = "pässwörd ✓";
    private const string VectorPasswordEnvelope = "A3BxcnN0dXZ3eHl6e5zaI/eP6QP9ALefiQRpYDUojovvh4bbSb7Lr8dBLw==";

    [TestCase("correct horse", 1000, "5e9c74ed68d5c78bc222fae60518fcb8ea1556d1aa26ab54bf62796e18b3490b")]
    [TestCase("pässwörd ✓", 1000, "f307403d1634b6a62d7f658b4752159d1b108717afba5317fd0ab3ce633e6dac")]
    [TestCase("ﬁle é Ⅸ", 1000, "7f3a567750d74ac74e5154a12283bcedbe6d1ba3028587a1a1ce2877697376f8")]
    [TestCase("file é IX", 1000, "7f3a567750d74ac74e5154a12283bcedbe6d1ba3028587a1a1ce2877697376f8")]
    [TestCase("correct horse", 210_000, "978a6aaf4515ab18961276c60c157ffe1cde55c07b660b059ebe59f926582188")]
    public void ThePasswordSlotKeyIsPbkdf2HmacSha512OverNfkcUtf8(string password, int iterations, string expected)
    {
        byte[] key = Pbkdf2HmacSha512KeyDerivation.Instance.DeriveKey(
            FilePasswordEncoding.Encode(password), s_vectorSalt, iterations);

        Assert.That(Convert.ToHexStringLower(key), Is.EqualTo(expected));
    }

    /// <summary>
    /// A lone surrogate is not a password: NFKC throws on it, and a lenient encoder would turn it
    /// into U+FFFD, so two different passwords would derive the same key.
    /// </summary>
    [Test]
    public void APasswordThatIsNotValidUnicodeIsRefused()
    {
        Assert.That(() => FilePasswordEncoding.Encode("pass\uD800word"), Throws.ArgumentException);
    }

    [Test]
    public void TheFileKeyIdIsTheFirst16BytesOfItsHkdfSubkeyInLowercaseHex()
    {
        ConfVersion30FileCryptography file = CreateWithVectorKey();

        Assert.That(file.FileKeyId, Is.EqualTo(VectorFileKeyId));
    }

    /// <summary>
    /// The value envelope is 0x03, nonce, ciphertext, tag, under the value subkey, with
    /// "mRemoteUG/3.0|AES-256-GCM|file-key id|attribute name" as associated data.
    /// </summary>
    [Test]
    public void AValueEncryptsToTheKnownAnswer()
    {
        ConfVersion30FileCryptography file = CreateWithVectorKey(s_vectorNonce);

        Assert.That(file.EncryptValue("Password", VectorPassword), Is.EqualTo(VectorPasswordEnvelope));
    }

    [Test]
    public void TheKnownAnswerDecrypts()
    {
        ConfVersion30FileCryptography file = CreateWithVectorKey();

        Assert.That(file.DecryptValue("Password", VectorPasswordEnvelope), Is.EqualTo(VectorPassword));
    }

    [Test]
    public void TheObfuscatedSlotKeyIsHkdfOfTheOldDefaultPassword()
    {
        Assert.That(
            Convert.ToHexStringLower(ConfVersion30FileCryptography.ObfuscatedSlotKey()),
            Is.EqualTo("be9b2752551ab55007d7a67a63bbe6aae6efdd97f32e2d1fac8b4cb57c69fd3d"));
    }

    private static readonly (string Name, string Value)[] s_vectorRootAttributes =
        [("Name", "Verbindungen ü"), ("ConfVersion", "3.0"), ("FullFileEncryption", "true")];

    private static readonly (string Name, string Value)[][] s_vectorSlots =
        [[("Type", "obfuscated"), ("WrappedKey", "AA==")]];

    /// <summary>
    /// The header MAC's canonical form (#358): length-prefixed UTF-8 fields, the root's attributes
    /// and each slot's sorted by name (ordinal), the slots in document order.
    /// </summary>
    [Test]
    public void TheHeaderCanonicalFormIsTheKnownAnswer()
    {
        byte[] canonical = ConfVersion30Header.Canonicalize(s_vectorRootAttributes, s_vectorSlots);

        Assert.That(
            Encoding.UTF8.GetString(canonical),
            Is.EqualTo("24:mRemoteUG/3.0|header-mac4:root1:311:ConfVersion3:3.018:FullFileEncryption4:true" +
                       "4:Name15:Verbindungen ü5:slots1:11:24:Type10:obfuscated10:WrappedKey4:AA=="));
    }

    /// <summary>HMAC-SHA256 under HKDF-Expand(file key, "mRemoteUG/3.0|header-mac"), in base64.</summary>
    [Test]
    public void TheHeaderMacIsTheKnownAnswer()
    {
        ConfVersion30FileCryptography file = CreateWithVectorKey();

        Assert.Multiple(() =>
        {
            Assert.That(file.ComputeHeaderMac(s_vectorRootAttributes, s_vectorSlots),
                        Is.EqualTo("8UjxRRkexfaNHlwpQiWTB4gDD+A0cvx8l1bpMsU/cPY="));
            Assert.That(file.HeaderMacMatches(
                            "8UjxRRkexfaNHlwpQiWTB4gDD+A0cvx8l1bpMsU/cPY=", s_vectorRootAttributes, s_vectorSlots),
                        Is.True);
        });
    }

    [TestCase("")]
    [TestCase("not base64!")]
    [TestCase("9UjxRRkexfaNHlwpQiWTB4gDD+A0cvx8l1bpMsU/cPY=")]
    public void AnotherHeaderMacDoesNotMatch(string declared)
    {
        ConfVersion30FileCryptography file = CreateWithVectorKey();

        Assert.That(file.HeaderMacMatches(declared, s_vectorRootAttributes, s_vectorSlots), Is.False);
    }

    /// <summary>A length prefix on every field: moving a character between two values changes the form.</summary>
    [Test]
    public void TheCanonicalFormCannotBeShiftedBetweenFields()
    {
        byte[] one = ConfVersion30Header.Canonicalize([("A", "xy"), ("B", "z")], []);
        byte[] other = ConfVersion30Header.Canonicalize([("A", "x"), ("B", "yz")], []);

        Assert.That(one, Is.Not.EqualTo(other));
    }

    [Test]
    public void TheEnvelopeIsVersionNonceCipherTextTag()
    {
        ConfVersion30FileCryptography file = Create("pw");

        byte[] envelope = Convert.FromBase64String(file.EncryptValue("Password", "abc"));

        Assert.Multiple(() =>
        {
            Assert.That(envelope[0], Is.EqualTo(0x03));
            Assert.That(envelope, Has.Length.EqualTo(1 + 12 + 3 + 16));
        });
    }

    [Test]
    public void AnEmptyValueStaysEmpty()
    {
        ConfVersion30FileCryptography file = Create("pw");

        Assert.Multiple(() =>
        {
            Assert.That(file.EncryptValue("Password", ""), Is.Empty);
            Assert.That(file.DecryptValue("Password", ""), Is.Empty);
        });
    }

    /// <summary>The attribute name is bound: a Password moved into RDGatewayPassword does not decrypt.</summary>
    [Test]
    public void AValueDoesNotDecryptUnderAnotherAttributeName()
    {
        ConfVersion30FileCryptography file = Create("pw");
        string cipherText = file.EncryptValue("Password", "secret");

        Assert.That(() => file.DecryptValue("RDGatewayPassword", cipherText), Throws.TypeOf<EncryptionException>());
    }

    [Test]
    public void AValueDoesNotDecryptUnderAnotherFileKey()
    {
        string cipherText = Create("pw").EncryptValue("Password", "secret");

        Assert.That(() => Create("pw").DecryptValue("Password", cipherText), Throws.TypeOf<EncryptionException>());
    }

    /// <summary>The document and the values have separate subkeys.</summary>
    [Test]
    public void TheDocumentDoesNotDecryptAsAValue()
    {
        ConfVersion30FileCryptography file = Create("pw");
        string cipherText = file.EncryptDocument("<Node />");

        Assert.Multiple(() =>
        {
            Assert.That(file.DecryptDocument(cipherText), Is.EqualTo("<Node />"));
            Assert.That(() => file.DecryptValue("EncryptedContent", cipherText), Throws.TypeOf<EncryptionException>());
        });
    }

    [TestCase("")]
    [TestCase("not base64!")]
    [TestCase("AAAA")]
    public void AMalformedEnvelopeIsAnEncryptionFailure(string cipherText)
    {
        ConfVersion30FileCryptography file = Create("pw");

        Assert.That(() => file.DecryptDocument(cipherText), Throws.TypeOf<EncryptionException>());
    }

    [Test]
    public void AValueThatIsNotBase64SaysSo()
    {
        ConfVersion30FileCryptography file = Create("pw");

        Assert.That(
            () => file.DecryptValue("Password", "not base64!"),
            Throws.TypeOf<EncryptionException>()
                  .With.Message.Contains("not base64")
                  .And.InnerException.TypeOf<FormatException>());
    }

    [Test]
    public void AnEnvelopeOfAnotherVersionIsRefused()
    {
        ConfVersion30FileCryptography file = Create("pw");
        byte[] envelope = Convert.FromBase64String(file.EncryptValue("Password", "secret"));
        envelope[0] = 0x02;

        Assert.That(() => file.DecryptValue("Password", Convert.ToBase64String(envelope)),
                    Throws.TypeOf<EncryptionException>());
    }

    [Test]
    public void ThePasswordSlotOpensWithItsPasswordAndGivesTheSameFileKey()
    {
        ConfVersion30FileCryptography created = Create("pässwörd ✓");

        var opened = ConfVersion30FileCryptography.Open(
            created.Slot, "pässwörd ✓", EncryptionScope.FullFile, new CountingKeyDerivation());

        Assert.Multiple(() =>
        {
            Assert.That(opened.FileKeyId, Is.EqualTo(created.FileKeyId));
            Assert.That(opened.DecryptValue("Password", created.EncryptValue("Password", "x")), Is.EqualTo("x"));
        });
    }

    /// <summary>NFKC: the ligature and the composed form are the same password.</summary>
    [Test]
    public void ThePasswordSlotOpensWithAnNfkcEquivalentPassword()
    {
        ConfVersion30FileCryptography created = Create("ﬁle é");

        var opened = ConfVersion30FileCryptography.Open(
            created.Slot, "file é", EncryptionScope.FullFile, new CountingKeyDerivation());

        Assert.That(opened.FileKeyId, Is.EqualTo(created.FileKeyId));
    }

    [Test]
    public void ThePasswordSlotRefusesAnotherPassword()
    {
        ConfVersion30FileCryptography created = Create("right");

        Assert.That(
            () => ConfVersion30FileCryptography.Open(
                created.Slot, "wrong", EncryptionScope.FullFile, new CountingKeyDerivation()),
            Throws.TypeOf<EncryptionException>());
    }

    /// <summary>
    /// The slot's parameters are the associated data of its wrap. Iterations and salt change the
    /// derived key anyway; the KDF name does not, and the binding is what refuses it.
    /// </summary>
    [Test]
    public void AChangedSlotParameterIsRefused()
    {
        ConfVersion30FileCryptography created = Create("right");
        KeySlot changedIterations = created.Slot with { Iterations = created.Slot.Iterations + 1 };
        byte[] otherSalt = (byte[])created.Slot.Salt.Clone();
        otherSalt[0] ^= 1;
        KeySlot changedSalt = created.Slot with { Salt = otherSalt };

        Assert.Multiple(() =>
        {
            foreach (KeySlot slot in new[] { changedIterations, changedSalt })
            {
                Assert.That(
                    () => ConfVersion30FileCryptography.Open(
                        slot, "right", EncryptionScope.FullFile, new CountingKeyDerivation()),
                    Throws.TypeOf<EncryptionException>());
            }
        });
    }

    /// <summary>The obfuscated slot opens without a password and without a key derivation.</summary>
    [Test]
    public void TheObfuscatedSlotOpensWithoutAPasswordOrADerivation()
    {
        var derivations = new CountingKeyDerivation();
        var created = ConfVersion30FileCryptography.Create(
            null, 210_000, EncryptionScope.PerValue, derivations, RandomNumberGenerator.GetBytes);

        var opened = ConfVersion30FileCryptography.Open(
            created.Slot, null, EncryptionScope.PerValue, derivations);

        Assert.Multiple(() =>
        {
            Assert.That(created.Slot.Type, Is.EqualTo(KeySlotType.Obfuscated));
            Assert.That(opened.FileKeyId, Is.EqualTo(created.FileKeyId));
            Assert.That(derivations.Count, Is.Zero);
        });
    }

    /// <summary>A slot whose type was changed from password to obfuscated does not open.</summary>
    [Test]
    public void APasswordSlotRelabelledAsObfuscatedDoesNotOpen()
    {
        ConfVersion30FileCryptography created = Create("right");
        KeySlot relabelled = created.Slot with { Type = KeySlotType.Obfuscated };

        Assert.That(
            () => ConfVersion30FileCryptography.Open(
                relabelled, null, EncryptionScope.FullFile, new CountingKeyDerivation()),
            Throws.TypeOf<EncryptionException>());
    }

    /// <summary>
    /// A password slot with no password is refused before any derivation, and says why. Without
    /// the check a null password would fail as malformed Unicode and an empty one as a wrong
    /// password: the same exception type, so only the message and the count tell them apart.
    /// </summary>
    [TestCase(null)]
    [TestCase("")]
    public void APasswordSlotWithoutAPasswordIsRefusedBeforeAnyDerivation(string? password)
    {
        ConfVersion30FileCryptography created = Create("right");
        var derivations = new CountingKeyDerivation();

        Assert.Multiple(() =>
        {
            Assert.That(
                () => ConfVersion30FileCryptography.Open(created.Slot, password, EncryptionScope.FullFile, derivations),
                Throws.TypeOf<EncryptionException>().With.Message.Contains("needs a password"));
            Assert.That(derivations.Count, Is.Zero);
        });
    }

    /// <summary>
    /// A password slot that declares another key derivation is a malformed file, not a wrong
    /// password: refused before the password is derived, naming what it declares.
    /// </summary>
    [TestCase(KeyDerivationFunction.Pbkdf2HmacSha1, "Kdf 'Pbkdf2HmacSha1'")]
    [TestCase(null, "Kdf ''")]
    public void APasswordSlotWithAnotherKdfIsMalformed(KeyDerivationFunction? kdf, string declared)
    {
        ConfVersion30FileCryptography created = Create("right");
        KeySlot foreign = created.Slot with { Kdf = kdf };
        var derivations = new CountingKeyDerivation();

        Assert.Multiple(() =>
        {
            Assert.That(
                () => ConfVersion30FileCryptography.Open(foreign, "right", EncryptionScope.FullFile, derivations),
                Throws.TypeOf<InvalidDataException>().With.Message.Contains(declared));
            Assert.That(derivations.Count, Is.Zero);
        });
    }

    /// <summary>
    /// A password with a lone surrogate cannot have set any slot. It is refused like a wrong
    /// password, as an <see cref="EncryptionException"/> that says why, without a derivation.
    /// </summary>
    [Test]
    public void APasswordThatIsNotValidUnicodeDoesNotOpenAPasswordSlot()
    {
        ConfVersion30FileCryptography created = Create("right");
        var derivations = new CountingKeyDerivation();

        Assert.Multiple(() =>
        {
            Assert.That(
                () => ConfVersion30FileCryptography.Open(
                    created.Slot, "pass\uD800word", EncryptionScope.FullFile, derivations),
                Throws.TypeOf<EncryptionException>()
                      .With.Message.Contains("not well-formed Unicode")
                      .And.InnerException.InstanceOf<ArgumentException>());
            Assert.That(derivations.Count, Is.Zero);
        });
    }

    /// <summary>
    /// The file key is kept for the session: a save with the same password and scope neither
    /// derives nor re-wraps, so an autosave costs no PBKDF2.
    /// </summary>
    [Test]
    public void SavingWithTheSamePasswordKeepsTheKeyAndTheSlotWithoutADerivation()
    {
        var derivations = new CountingKeyDerivation();
        var file = ConfVersion30FileCryptography.Create(
            "pw", 100_000, EncryptionScope.FullFile, derivations,
            RandomNumberGenerator.GetBytes);
        int afterCreate = derivations.Count;

        ConfVersion30FileCryptography forSave = file.ForSave("pw", 210_000, EncryptionScope.FullFile);

        Assert.Multiple(() =>
        {
            Assert.That(forSave, Is.SameAs(file));
            Assert.That(forSave.Slot.Iterations, Is.EqualTo(100_000), "The file keeps its own strength.");
            Assert.That(derivations.Count, Is.EqualTo(afterCreate));
        });
    }

    [Test]
    public void SavingWithAnotherScopeKeepsTheKeyAndTheSlot()
    {
        ConfVersion30FileCryptography file = Create("pw");

        ConfVersion30FileCryptography forSave = file.ForSave("pw", 210_000, EncryptionScope.PerValue);

        Assert.Multiple(() =>
        {
            Assert.That(forSave.Profile.Scope, Is.EqualTo(EncryptionScope.PerValue));
            Assert.That(forSave.FileKeyId, Is.EqualTo(file.FileKeyId));
            Assert.That(forSave.Slot, Is.SameAs(file.Slot));
        });
    }

    /// <summary>
    /// A new password gets a new file key, not the old one re-wrapped: whoever knew the old
    /// password, or read the key out of an obfuscated file, must not open the next save.
    /// </summary>
    [TestCase("old", "new")]
    [TestCase(null, "new")]
    [TestCase("old", null)]
    public void SavingWithAnotherPasswordReplacesTheFileKey(string? oldPassword, string? newPassword)
    {
        ConfVersion30FileCryptography file = Create(oldPassword);

        ConfVersion30FileCryptography forSave = file.ForSave(newPassword, 100_000, EncryptionScope.FullFile);

        Assert.Multiple(() =>
        {
            Assert.That(forSave.FileKeyId, Is.Not.EqualTo(file.FileKeyId));
            Assert.That(forSave.Slot.Type,
                        Is.EqualTo(newPassword == null ? KeySlotType.Obfuscated : KeySlotType.Password));
            Assert.That(forSave.Slot.Iterations, Is.EqualTo(newPassword == null ? 0 : 100_000));
        });
    }

    /// <summary>
    /// A new strength set in Options re-wraps the same file key in a new password slot at the new
    /// count (ADR-0051): nobody gains or loses access, so the key and the values stay as they are,
    /// and it costs the one derivation of the new slot.
    /// </summary>
    [Test]
    public void ANewStrengthReWrapsTheSameKeyAtTheNewCount()
    {
        var derivations = new CountingKeyDerivation();
        var file = ConfVersion30FileCryptography.Create(
            "pw", 100_000, EncryptionScope.FullFile, derivations, RandomNumberGenerator.GetBytes);
        string value = file.EncryptValue("Password", "secret");
        int afterCreate = derivations.Count;

        ConfVersion30FileCryptography rewrapped = file.WithIterations(150_000);

        Assert.Multiple(() =>
        {
            Assert.That(rewrapped.FileKeyId, Is.EqualTo(file.FileKeyId));
            Assert.That(rewrapped.Slot.Iterations, Is.EqualTo(150_000));
            Assert.That(rewrapped.Slot.Salt, Is.Not.EqualTo(file.Slot.Salt));
            Assert.That(rewrapped.Profile.KeyDerivationIterations, Is.EqualTo(150_000));
            Assert.That(rewrapped.Profile.Scope, Is.EqualTo(EncryptionScope.FullFile));
            Assert.That(rewrapped.DecryptValue("Password", value), Is.EqualTo("secret"));
            Assert.That(derivations.Count, Is.EqualTo(afterCreate + 1));
        });

        var reopened = ConfVersion30FileCryptography.Open(
            rewrapped.Slot, "pw", EncryptionScope.FullFile, new CountingKeyDerivation());
        Assert.That(reopened.FileKeyId, Is.EqualTo(file.FileKeyId));
    }

    [Test]
    public void TheSameStrengthIsNoReWrap()
    {
        ConfVersion30FileCryptography file = Create("pw");

        Assert.That(file.WithIterations(file.Slot.Iterations), Is.SameAs(file));
    }

    [Test]
    public void AnObfuscatedSlotHasNoStrengthToChange()
    {
        ConfVersion30FileCryptography file = Create(null);

        Assert.That(file.WithIterations(150_000), Is.SameAs(file));
    }

    [TestCase(99_999)]
    [TestCase(10_000_001)]
    public void AStrengthOutsideTheRangeIsRefused(int iterations)
    {
        ConfVersion30FileCryptography file = Create("pw");

        Assert.That(() => file.WithIterations(iterations), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void TheProfileIsFormat30AesGcmPbkdf2HmacSha512()
    {
        EncryptionProfile profile = Create("pw").Profile;

        Assert.Multiple(() =>
        {
            Assert.That(profile.FormatVersion, Is.EqualTo("3.0"));
            Assert.That(profile.CipherEngine, Is.EqualTo(BlockCipherEngines.AES));
            Assert.That(profile.CipherMode, Is.EqualTo(BlockCipherModes.GCM));
            Assert.That(profile.KeyDerivationFunction, Is.EqualTo(KeyDerivationFunction.Pbkdf2HmacSha512));
            Assert.That(profile.KeyDerivationIterations, Is.EqualTo(100_000));
        });
    }

    /// <summary>
    /// The shortest envelope is the version byte, the nonce and the tag: the encryption of an
    /// empty document. One byte less is too short, and says so, rather than failing on its length
    /// further in.
    /// </summary>
    [Test]
    public void AnEnvelopeOneByteShorterThanTheShortestIsTooShort()
    {
        ConfVersion30FileCryptography file = Create("pw");
        string emptyDocument = file.EncryptDocument("");
        byte[] shortest = Convert.FromBase64String(emptyDocument);

        Assert.Multiple(() =>
        {
            Assert.That(shortest, Has.Length.EqualTo(29));
            Assert.That(file.DecryptDocument(emptyDocument), Is.Empty);
            Assert.That(() => file.DecryptDocument(Convert.ToBase64String(shortest[..^1])),
                        Throws.TypeOf<EncryptionException>().With.Message.Contains("28-byte value is too short"));
        });
    }

    /// <summary>
    /// The file password is available to a new slot only when the file has one: a file without a
    /// password knows that it has none, but there is nothing to give.
    /// </summary>
    [Test]
    public void OnlyAFileWithAPasswordHasItAvailable()
    {
        ConfVersion30FileCryptography withPassword = Create("pw");
        ConfVersion30FileCryptography withoutPassword = Create(null);

        Assert.Multiple(() =>
        {
            Assert.That(withPassword.PasswordKnown, Is.True);
            Assert.That(withPassword.PasswordAvailable, Is.True);
            Assert.That(withoutPassword.PasswordKnown, Is.True);
            Assert.That(withoutPassword.PasswordAvailable, Is.False);
        });
    }

    /// <summary>
    /// A file is only obfuscated when every slot is: an obfuscated slot beside a password slot
    /// does not make the file one anyone may treat as unprotected.
    /// </summary>
    [Test]
    public void AFileWithAnObfuscatedSlotAndAPasswordSlotIsNotOnlyObfuscated()
    {
        ConfVersion30FileCryptography obfuscated = Create(null);
        KeySlot passwordSlot = Create("pw").Slot;

        var opened = ConfVersion30FileCryptography.Open(
            [obfuscated.Slot, passwordSlot], obfuscated.Slot, null, null, EncryptionScope.FullFile,
            new CountingKeyDerivation());

        Assert.Multiple(() =>
        {
            Assert.That(obfuscated.IsOnlyObfuscated, Is.True);
            Assert.That(opened.IsOnlyObfuscated, Is.False);
        });
    }

    private static ConfVersion30FileCryptography Create(string? password)
    {
        return ConfVersion30FileCryptography.Create(
            password, 100_000, EncryptionScope.FullFile, new CountingKeyDerivation(),
            RandomNumberGenerator.GetBytes);
    }

    /// <summary>
    /// An obfuscated file whose key is the vector's; the next nonce after the slot's wrap is
    /// <paramref name="nextNonce"/>, or random.
    /// </summary>
    private static ConfVersion30FileCryptography CreateWithVectorKey(byte[]? nextNonce = null)
    {
        var queue = new Queue<byte[]>();
        queue.Enqueue(s_vectorFileKey);
        queue.Enqueue(Sequence(0x90, 12));
        if (nextNonce != null)
        {
            queue.Enqueue(nextNonce);
        }

        return ConfVersion30FileCryptography.Create(
            null,
            210_000,
            EncryptionScope.PerValue,
            new CountingKeyDerivation(),
            count => queue.Count > 0 ? queue.Dequeue() : RandomNumberGenerator.GetBytes(count));
    }

    private static byte[] Sequence(int first, int count)
    {
        return Enumerable.Range(first, count).Select(value => (byte)value).ToArray();
    }

    /// <summary>The real derivation, counted.</summary>
    internal sealed class CountingKeyDerivation : IPasswordKeyDerivation
    {
        public int Count { get; private set; }

        public byte[] DeriveKey(byte[] password, byte[] salt, int iterations)
        {
            Count++;
            return Pbkdf2HmacSha512KeyDerivation.Instance.DeriveKey(password, salt, iterations);
        }
    }

    [Test]
    public void TheVectorPasswordIsNotAscii()
    {
        // Guards the vector itself: it exists to cover a password outside ASCII.
        Assert.That(Encoding.UTF8.GetByteCount(VectorPassword), Is.GreaterThan(VectorPassword.Length));
    }
}
