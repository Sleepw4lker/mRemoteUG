using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using mRemoteUG.Security;
using mRemoteUG.Tests.TestHelpers;

using NUnit.Framework;

namespace mRemoteUG.Tests.Security;

/// <summary>
/// The certificate and certificate+password slots (ADR-0056), with certificates and keys made in
/// the test: RSA-OAEP, the OAEP-SHA1 fallback, ECDH on P-256 and P-384, and the HKDF that makes
/// the wrapping key.
/// </summary>
/// <remarks>
/// The HKDF vectors were computed outside this code, with Python's hmac and hashlib. RSA-OAEP and
/// an ephemeral ECDH key are random by design, so the rest are round trips, with the ECDH secret
/// checked against the raw shared secret computed on the other side.
/// </remarks>
public class CertificateKeySlotTests
{
    private const string FilePassword = "file password";

    public static IEnumerable<TestCaseData> Keys()
    {
        yield return new TestCaseData("RSA").SetName("{m}(RSA)");
        yield return new TestCaseData("P-256").SetName("{m}(P-256)");
        yield return new TestCaseData("P-384").SetName("{m}(P-384)");
    }

    [Test]
    public void TheCertificateWrappingKeyIsHkdfOverTheSecret()
    {
        byte[] key = CertificateKeySlots.WrappingKey(KeySlotType.Certificate, Sequence(0x20, 32), null);

        Assert.That(Convert.ToHexStringLower(key),
                    Is.EqualTo("e0bdf019bafc08de0b5fab0e6491ae4e18a2afe118d75cc25631b41cfcd44680"));
    }

    [Test]
    public void TheCertificatePasswordWrappingKeyIsHkdfOverTheSecretThenThePasswordKey()
    {
        byte[] key = CertificateKeySlots.WrappingKey(
            KeySlotType.CertificatePassword, Sequence(0x20, 32), Sequence(0x60, 32));

        Assert.That(Convert.ToHexStringLower(key),
                    Is.EqualTo("727c580c6b63f06c49619cc2bf0f85601a9d25720a627bf48978c1036bb8858c"));
    }

    [Test]
    public void TheWrappingKeyRefusesAPasswordKeyForACertificateSlotAndNeedsOneForCertificatePassword()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => CertificateKeySlots.WrappingKey(KeySlotType.Certificate, new byte[32], new byte[32]),
                        Throws.ArgumentException);
            Assert.That(() => CertificateKeySlots.WrappingKey(KeySlotType.CertificatePassword, new byte[32], null),
                        Throws.ArgumentException);
        });
    }

    [TestCaseSource(nameof(Keys))]
    public void ACertificateSlotOpensTheSameFileKeyAsThePasswordSlot(string key)
    {
        using X509Certificate2 certificate = Make(key);
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography file = Create(FilePassword);

        ConfVersion30FileCryptography withCertificate = file.WithCertificateSlot(certificate, false, 100_000, source);
        KeySlot slot = withCertificate.Slots[1];
        ConfVersion30FileCryptography opened = OpenWithCertificate(withCertificate.Slots, slot, null, source);

        Assert.Multiple(() =>
        {
            Assert.That(withCertificate.Slots.Select(s => s.Type),
                        Is.EqualTo(new[] { KeySlotType.Password, KeySlotType.Certificate }));
            Assert.That(withCertificate.FileKeyId, Is.EqualTo(file.FileKeyId),
                        "An added slot keeps the key (ADR-0052).");
            Assert.That(opened.FileKeyId, Is.EqualTo(file.FileKeyId));
            Assert.That(opened.DecryptValue("Password", file.EncryptValue("Password", "secret")), Is.EqualTo("secret"));
            Assert.That(slot.Certificate!.Method,
                        Is.EqualTo(key switch
                        {
                            "RSA" => CertificateKeyMethod.RsaOaepSha256,
                            "P-256" => CertificateKeyMethod.EcdhP256,
                            _ => CertificateKeyMethod.EcdhP384
                        }));
            Assert.That(slot.Certificate.Thumbprint, Is.EqualTo(certificate.Thumbprint));
            Assert.That(slot.Certificate.Subject, Is.EqualTo(certificate.Subject));
        });
    }

    [TestCaseSource(nameof(Keys))]
    public void ACertificatePasswordSlotOpensWithTheCertificateAndThePassword(string key)
    {
        using X509Certificate2 certificate = Make(key);
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography file = WithSlot(certificate, true, source);
        KeySlot slot = file.Slots[1];

        ConfVersion30FileCryptography opened = OpenWithCertificate(file.Slots, slot, FilePassword, source);

        Assert.Multiple(() =>
        {
            Assert.That(slot.Type, Is.EqualTo(KeySlotType.CertificatePassword));
            Assert.That(slot.Iterations, Is.EqualTo(100_000));
            Assert.That(opened.FileKeyId, Is.EqualTo(file.FileKeyId));
            Assert.That(opened.PasswordAvailable, Is.True);
        });
    }

    [TestCaseSource(nameof(Keys))]
    public void ACertificatePasswordSlotDoesNotOpenWithTheCertificateAlone(string key)
    {
        using X509Certificate2 certificate = Make(key);
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography file = WithSlot(certificate, true, source);
        KeySlot slot = file.Slots[1];

        Assert.Multiple(() =>
        {
            Assert.That(() => OpenWithCertificate(file.Slots, slot, null, source),
                        Throws.TypeOf<EncryptionException>());
            Assert.That(() => OpenWithCertificate(file.Slots, slot, "wrong password", source),
                        Throws.TypeOf<EncryptionException>());
        });
    }

    [TestCaseSource(nameof(Keys))]
    public void ACertificatePasswordSlotDoesNotOpenWithThePasswordAlone(string key)
    {
        using X509Certificate2 certificate = Make(key);
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography file = WithSlot(certificate, true, source);
        KeySlot slot = file.Slots[1];

        Assert.Multiple(() =>
        {
            Assert.That(() => ConfVersion30FileCryptography.Open(
                            file.Slots, slot, FilePassword, null, EncryptionScope.FullFile,
                            Pbkdf2HmacSha512KeyDerivation.Instance),
                        Throws.TypeOf<EncryptionException>());
            Assert.That(() => ConfVersion30FileCryptography.Open(
                            file.Slots, slot, FilePassword, new byte[32], EncryptionScope.FullFile,
                            Pbkdf2HmacSha512KeyDerivation.Instance),
                        Throws.TypeOf<EncryptionException>());
            Assert.That(() => CertificateKeySlots.RecoverSecret(slot.Certificate!, new TestCertificateSource()),
                        Throws.TypeOf<CertificateNotFoundException>());
        });
    }

    /// <summary>Another certificate's private key does not open the slot.</summary>
    [TestCaseSource(nameof(Keys))]
    public void AWrongCertificateDoesNotOpen(string key)
    {
        using X509Certificate2 certificate = Make(key);
        using X509Certificate2 other = Make(key);
        ConfVersion30FileCryptography file = Create(FilePassword)
            .WithCertificateSlot(certificate, false, 100_000, new TestCertificateSource(certificate));
        var impostor = new TestCertificateSource(certificate) { Impostor = other };

        Assert.That(() => OpenWithCertificate(file.Slots, file.Slots[1], null, impostor),
                    Throws.InstanceOf<CryptographicException>().Or.InstanceOf<EncryptionException>());
    }

    /// <summary>
    /// A slot the private key cannot open is never added (ADR-0056): the new slot is opened with
    /// the private key before the file that holds it is returned. Without that check the user
    /// could save a file whose new slot locks them out once the password slot is removed. An EC
    /// key has one method, so the private key is asked for once.
    /// </summary>
    [TestCase("P-256", false)]
    [TestCase("P-384", false)]
    [TestCase("P-256", true)]
    public void AnEcCertificateWhosePrivateKeyCannotOpenTheNewSlotIsNotAdded(string key, bool withPassword)
    {
        using X509Certificate2 certificate = Make(key);
        using X509Certificate2 other = Make(key);
        var source = new TestCertificateSource(certificate) { Impostor = other };

        Assert.Multiple(() =>
        {
            Assert.That(() => Create(FilePassword).WithCertificateSlot(certificate, withPassword, 100_000, source),
                        Throws.InstanceOf<CryptographicException>().With.Message.Contains("ECDH"));
            Assert.That(source.PrivateKeyUses, Is.EqualTo(1), "An EC slot has no second method to try.");
        });
    }

    /// <summary>
    /// An RSA key that opens the new slot with neither OAEP-SHA256 nor the OAEP-SHA1 retry is
    /// refused after both were tried.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void AnRsaCertificateWhosePrivateKeyOpensNeitherPaddingIsNotAdded(bool withPassword)
    {
        using X509Certificate2 certificate = Make("RSA");
        using X509Certificate2 other = Make("RSA");
        var source = new TestCertificateSource(certificate) { Impostor = other };

        Assert.Multiple(() =>
        {
            Assert.That(() => Create(FilePassword).WithCertificateSlot(certificate, withPassword, 100_000, source),
                        Throws.InstanceOf<CryptographicException>().With.Message.Contains("neither"));
            Assert.That(source.PrivateKeyUses, Is.EqualTo(2), "OAEP-SHA256, then OAEP-SHA1.");
        });
    }

    [Test]
    public void AnRsaKeyThatRefusesOaepSha256GetsOaepSha1()
    {
        using X509Certificate2 certificate = Make("RSA");
        var source = new TestCertificateSource(certificate) { RefuseOaepSha256 = true };

        ConfVersion30FileCryptography file = WithSlot(certificate, false, source);
        ConfVersion30FileCryptography opened = OpenWithCertificate(file.Slots, file.Slots[1], null, source);

        Assert.Multiple(() =>
        {
            Assert.That(file.Slots[1].Certificate!.Method, Is.EqualTo(CertificateKeyMethod.RsaOaepSha1));
            Assert.That(opened.FileKeyId, Is.EqualTo(file.FileKeyId));
        });
    }

    [Test]
    public void AnRsaKeyThatTakesOaepSha256KeepsIt()
    {
        using X509Certificate2 certificate = Make("RSA");
        var source = new TestCertificateSource(certificate);

        ConfVersion30FileCryptography file = WithSlot(certificate, false, source);

        Assert.That(file.Slots[1].Certificate!.Method, Is.EqualTo(CertificateKeyMethod.RsaOaepSha256));
    }

    /// <summary>
    /// The ECDH secret is SHA-256 over the raw shared secret (CNG's BCRYPT_KDF_HASH), computed here
    /// the other way round: from the certificate's key and the slot's ephemeral public key.
    /// </summary>
    [TestCase("P-256")]
    [TestCase("P-384")]
    public void TheEcdhSecretIsSha256OverTheRawSharedSecret(string curve)
    {
        using X509Certificate2 certificate = Make(curve);
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography file = WithSlot(certificate, false, source);
        CertificateSlotData slot = file.Slots[1].Certificate!;

        using ECDiffieHellman certificateKey = certificate.GetECDiffieHellmanPrivateKey()!;
        using var ephemeral = ECDiffieHellman.Create();
        ephemeral.ImportSubjectPublicKeyInfo(slot.KeyExchange, out _);
        byte[] raw = certificateKey.DeriveRawSecretAgreement(ephemeral.PublicKey);

        Assert.That(CertificateKeySlots.RecoverSecret(slot, source), Is.EqualTo(SHA256.HashData(raw)));
    }

    [TestCaseSource(nameof(Keys))]
    public void AnExpiredCertificateStillOpensTheFile(string key)
    {
        using X509Certificate2 certificate = Make(key, expired: true);
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography file = WithSlot(certificate, false, source);

        ConfVersion30FileCryptography opened = OpenWithCertificate(file.Slots, file.Slots[1], null, source);

        Assert.Multiple(() =>
        {
            Assert.That(opened.FileKeyId, Is.EqualTo(file.FileKeyId));
            Assert.That(CertificateKeySlots.StatusOf(file.Slots[1].Certificate!, DateTime.Now),
                        Is.EqualTo(CertificateSlotStatus.Expired));
        });
    }

    [Test]
    public void ACurrentCertificateIsCurrent()
    {
        using X509Certificate2 certificate = Make("RSA");
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography file = WithSlot(certificate, false, source);

        Assert.That(CertificateKeySlots.StatusOf(file.Slots[1].Certificate!, DateTime.Now),
                    Is.EqualTo(CertificateSlotStatus.Current));
    }

    /// <summary>A certificate is valid up to and including its NotAfter (RFC 5280), and expired after it.</summary>
    [Test]
    public void ACertificateIsCurrentAtItsNotAfterAndExpiredAfterIt()
    {
        using X509Certificate2 certificate = Make("RSA");
        var source = new TestCertificateSource(certificate);
        CertificateSlotData slot = WithSlot(certificate, false, source).Slots[1].Certificate!;

        Assert.Multiple(() =>
        {
            Assert.That(CertificateKeySlots.StatusOf(slot, slot.NotAfter), Is.EqualTo(CertificateSlotStatus.Current));
            Assert.That(CertificateKeySlots.StatusOf(slot, slot.NotAfter.AddSeconds(1)),
                        Is.EqualTo(CertificateSlotStatus.Expired));
        });
    }

    [Test]
    public void OnlyCertificatesThatCanEncipherOrAgreeKeysQualify()
    {
        using X509Certificate2 rsaSigning = TestCertificates.Rsa(usage: X509KeyUsageFlags.DigitalSignature);
        using X509Certificate2 ecSigning = TestCertificates.Ecdh(
            ECCurve.NamedCurves.nistP256, usage: X509KeyUsageFlags.DigitalSignature, withPrivateKey: false);
        using X509Certificate2 p521 = TestCertificates.Ecdh(ECCurve.NamedCurves.nistP521, withPrivateKey: false);
        using X509Certificate2 rsa = Make("RSA");
        using X509Certificate2 p256 = Make("P-256");

        Assert.Multiple(() =>
        {
            Assert.That(CertificateKeySlots.MethodFor(rsaSigning), Is.Null);
            Assert.That(CertificateKeySlots.MethodFor(ecSigning), Is.Null);
            Assert.That(CertificateKeySlots.MethodFor(p521), Is.Null);
            Assert.That(CertificateKeySlots.MethodFor(rsa), Is.EqualTo(CertificateKeyMethod.RsaOaepSha256));
            Assert.That(CertificateKeySlots.MethodFor(p256), Is.EqualTo(CertificateKeyMethod.EcdhP256));
            Assert.That(() => Create(FilePassword).WithCertificateSlot(
                            rsaSigning, false, 100_000, new TestCertificateSource(rsaSigning)),
                        Throws.ArgumentException);
        });
    }

    /// <summary>
    /// A slot whose bound parameters were changed does not open: the wrap's associated data covers them.
    /// </summary>
    [Test]
    public void AChangedCertificateSlotParameterDoesNotOpen()
    {
        using X509Certificate2 certificate = Make("RSA");
        using X509Certificate2 other = Make("RSA");
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography file = WithSlot(certificate, true, source);
        KeySlot slot = file.Slots[1];
        byte[] secret = CertificateKeySlots.RecoverSecret(slot.Certificate!, source);
        CertificateSlotData data = slot.Certificate!;
        KeySlot[] changed =
        [
            slot with { Iterations = 100_001 },
            slot with { Type = KeySlotType.Certificate },
            slot with { Certificate = new CertificateSlotData(other.RawData, data.Method, data.KeyExchange) },
            slot with
            {
                Certificate = new CertificateSlotData(
                    data.Certificate, CertificateKeyMethod.RsaOaepSha1, data.KeyExchange)
            },
        ];

        Assert.Multiple(() =>
        {
            foreach (KeySlot tampered in changed)
            {
                Assert.That(() => ConfVersion30FileCryptography.Open(
                                [tampered], tampered, FilePassword, secret, EncryptionScope.FullFile,
                                Pbkdf2HmacSha512KeyDerivation.Instance),
                            Throws.TypeOf<EncryptionException>(), tampered.ToString());
            }
        });
    }

    [Test]
    public void TheSameSlotForTheSameCertificateIsRefused()
    {
        using X509Certificate2 certificate = Make("RSA");
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography file = WithSlot(certificate, false, source);

        Assert.That(() => file.WithCertificateSlot(certificate, false, 100_000, source),
                    Throws.InvalidOperationException);
    }

    /// <summary>
    /// A certificate+password slot is refused, saying why, for a file without a password and for one
    /// opened with a certificate, whose password is not known.
    /// </summary>
    [Test]
    public void ACertificatePasswordSlotNeedsAFilePassword()
    {
        using X509Certificate2 certificate = Make("RSA");
        using X509Certificate2 other = Make("RSA");
        var source = new TestCertificateSource(certificate, other);
        ConfVersion30FileCryptography file = WithSlot(other, false, source);
        ConfVersion30FileCryptography openedWithCertificate =
            OpenWithCertificate(file.Slots, file.Slots[1], null, source);

        Assert.Multiple(() =>
        {
            foreach (ConfVersion30FileCryptography withoutPassword in new[] { Create(null), openedWithCertificate })
            {
                Assert.That(() => withoutPassword.WithCertificateSlot(certificate, true, 100_000, source),
                            Throws.InvalidOperationException.With.Message.Contains(
                                "certificate+password slot needs the file password"));
            }
        });
    }

    [TestCase(ConfVersion30Iterations.Minimum - 1)]
    [TestCase(ConfVersion30Iterations.ReadMaximum + 1)]
    public void ACertificatePasswordSlotOutsideTheStrengthRangeIsRefused(int iterations)
    {
        using X509Certificate2 certificate = Make("RSA");
        var source = new TestCertificateSource(certificate);

        Assert.That(() => Create(FilePassword).WithCertificateSlot(certificate, true, iterations, source),
                    Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    /// <summary>
    /// A new strength re-wraps the password slot only: the certificate+password slot keeps the
    /// count it was made with, and the key stays the same.
    /// </summary>
    [Test]
    public void ANewStrengthReWrapsThePasswordSlotAndLeavesTheCertificatePasswordSlot()
    {
        using X509Certificate2 certificate = Make("RSA");
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography file = WithSlot(certificate, true, source);

        ConfVersion30FileCryptography rewrapped = file.WithIterations(150_000);

        Assert.Multiple(() =>
        {
            Assert.That(rewrapped, Is.Not.SameAs(file));
            Assert.That(rewrapped.Slots.Select(s => s.Type),
                        Is.EqualTo(new[] { KeySlotType.Password, KeySlotType.CertificatePassword }));
            Assert.That(rewrapped.Slots[0].Iterations, Is.EqualTo(150_000));
            Assert.That(rewrapped.Slots[1], Is.SameAs(file.Slots[1]));
            Assert.That(rewrapped.FileKeyId, Is.EqualTo(file.FileKeyId));
        });
    }

    /// <summary>
    /// Opened with a certificate, a file does not know its password. Setting a new one makes it
    /// known, for a save and for an export alike, so a certificate+password slot can follow.
    /// </summary>
    [Test]
    public void ANewPasswordOnAFileOpenedWithACertificateIsKnown()
    {
        using X509Certificate2 certificate = Make("RSA");
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography file = WithSlot(certificate, false, source);
        ConfVersion30FileCryptography opened = OpenWithCertificate(file.Slots, file.Slots[1], null, source);

        ConfVersion30FileCryptography saved = opened.ForSave("new password", 100_000, EncryptionScope.FullFile);
        ConfVersion30FileCryptography exported = opened.ForExport("new password", 100_000, EncryptionScope.FullFile);

        Assert.Multiple(() =>
        {
            Assert.That(opened.PasswordKnown, Is.False);
            Assert.That(saved.PasswordKnown, Is.True);
            Assert.That(saved.PasswordAvailable, Is.True);
            Assert.That(exported.PasswordKnown, Is.True);
            Assert.That(exported.PasswordAvailable, Is.True);
        });
    }

    /// <summary>
    /// The obfuscated key is public, so a certificate added to an obfuscated file gets a new file
    /// key, and the obfuscated slot goes: it would open the file for anyone.
    /// </summary>
    [Test]
    public void ACertificateAddedToAnObfuscatedFileReplacesItsSlotAndKey()
    {
        using X509Certificate2 certificate = Make("P-256");
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography file = Create(null);

        ConfVersion30FileCryptography withCertificate = file.WithCertificateSlot(certificate, false, 100_000, source);

        Assert.Multiple(() =>
        {
            Assert.That(withCertificate.Slots.Select(s => s.Type), Is.EqualTo(new[] { KeySlotType.Certificate }));
            Assert.That(withCertificate.FileKeyId, Is.Not.EqualTo(file.FileKeyId));
            Assert.That(withCertificate.IsOnlyObfuscated, Is.False);
        });
    }

    /// <summary>
    /// A new password gets a new file key (ADR-0052); the certificate slot is wrapped again from
    /// the public key, without the private key, and still opens.
    /// </summary>
    [Test]
    public void ANewPasswordKeepsTheCertificateSlotsUnderTheNewKeyWithoutThePrivateKey()
    {
        using X509Certificate2 rsa = Make("RSA");
        using X509Certificate2 ecc = Make("P-384");
        var source = new TestCertificateSource(rsa, ecc);
        ConfVersion30FileCryptography file = Create(FilePassword)
            .WithCertificateSlot(rsa, false, 100_000, source)
            .WithCertificateSlot(ecc, true, 100_000, source);
        int usesBefore = source.PrivateKeyUses;

        ConfVersion30FileCryptography saved = file.ForSave("new password", 100_000, EncryptionScope.FullFile);

        Assert.Multiple(() =>
        {
            Assert.That(source.PrivateKeyUses, Is.EqualTo(usesBefore), "No private key is needed to re-wrap.");
            Assert.That(saved.FileKeyId, Is.Not.EqualTo(file.FileKeyId));
            Assert.That(saved.Slots.Select(s => s.Type),
                        Is.EqualTo(new[]
                        {
                            KeySlotType.Password, KeySlotType.Certificate, KeySlotType.CertificatePassword
                        }));
            Assert.That(OpenWithCertificate(saved.Slots, saved.Slots[1], null, source).FileKeyId,
                        Is.EqualTo(saved.FileKeyId));
            Assert.That(OpenWithCertificate(saved.Slots, saved.Slots[2], "new password", source).FileKeyId,
                        Is.EqualTo(saved.FileKeyId));
            Assert.That(() => OpenWithCertificate(saved.Slots, saved.Slots[2], FilePassword, source),
                        Throws.TypeOf<EncryptionException>());
        });
    }

    /// <summary>
    /// Removing the password leaves the certificate slot and no obfuscated slot, and drops the
    /// certificate+password slot, which needs the password.
    /// </summary>
    [Test]
    public void RemovingThePasswordLeavesTheCertificateSlotAndNoObfuscatedSlot()
    {
        using X509Certificate2 rsa = Make("RSA");
        using X509Certificate2 ecc = Make("P-256");
        var source = new TestCertificateSource(rsa, ecc);
        ConfVersion30FileCryptography file = Create(FilePassword)
            .WithCertificateSlot(rsa, false, 100_000, source)
            .WithCertificateSlot(ecc, true, 100_000, source);

        ConfVersion30FileCryptography saved = file.ForSave(null, 100_000, EncryptionScope.FullFile);

        Assert.Multiple(() =>
        {
            Assert.That(saved.Slots.Select(s => s.Type), Is.EqualTo(new[] { KeySlotType.Certificate }));
            Assert.That(saved.IsOnlyObfuscated, Is.False);
            Assert.That(saved.FileKeyId, Is.Not.EqualTo(file.FileKeyId));
        });
    }

    [Test]
    public void APasswordSetOnACertificateOnlyFileAddsAPasswordSlot()
    {
        using X509Certificate2 rsa = Make("RSA");
        var source = new TestCertificateSource(rsa);
        ConfVersion30FileCryptography file = Create(FilePassword)
            .WithCertificateSlot(rsa, false, 100_000, source)
            .ForSave(null, 100_000, EncryptionScope.FullFile);

        ConfVersion30FileCryptography saved = file.ForSave(FilePassword, 100_000, EncryptionScope.FullFile);

        Assert.That(saved.Slots.Select(s => s.Type),
                    Is.EqualTo(new[] { KeySlotType.Password, KeySlotType.Certificate }));
    }

    /// <summary>
    /// Opened with a certificate, the file does not know its password: a save without one changes
    /// nothing, rather than removing the password slot nobody asked to remove.
    /// </summary>
    [Test]
    public void AFileOpenedWithACertificateKeepsItsPasswordSlotOnSave()
    {
        using X509Certificate2 rsa = Make("RSA");
        var source = new TestCertificateSource(rsa);
        ConfVersion30FileCryptography file = Create(FilePassword).WithCertificateSlot(rsa, false, 100_000, source);
        ConfVersion30FileCryptography opened = OpenWithCertificate(file.Slots, file.Slots[1], null, source);

        ConfVersion30FileCryptography saved = opened.ForSave(null, 100_000, EncryptionScope.FullFile);

        Assert.Multiple(() =>
        {
            Assert.That(opened.PasswordKnown, Is.False);
            Assert.That(saved, Is.SameAs(opened));
            Assert.That(saved.Slots, Is.EqualTo(file.Slots));
        });
    }

    [Test]
    public void RemovingASlotGivesANewKeyThatTheOtherSlotsStillOpen()
    {
        using X509Certificate2 rsa = Make("RSA");
        using X509Certificate2 ecc = Make("P-256");
        var source = new TestCertificateSource(rsa, ecc);
        ConfVersion30FileCryptography file = Create(FilePassword)
            .WithCertificateSlot(rsa, false, 100_000, source)
            .WithCertificateSlot(ecc, true, 100_000, source);

        ConfVersion30FileCryptography removed = file.WithoutSlot(file.Slots[1]);

        Assert.Multiple(() =>
        {
            Assert.That(removed.Slots.Select(s => s.Type),
                        Is.EqualTo(new[] { KeySlotType.Password, KeySlotType.CertificatePassword }));
            Assert.That(removed.FileKeyId, Is.Not.EqualTo(file.FileKeyId));
            Assert.That(removed.PasswordKnown, Is.True);
            Assert.That(removed.PasswordAvailable, Is.True);
            Assert.That(ConfVersion30FileCryptography.Open(removed.Slots, removed.Slots[0], FilePassword, null,
                            EncryptionScope.FullFile, Pbkdf2HmacSha512KeyDerivation.Instance).FileKeyId,
                        Is.EqualTo(removed.FileKeyId));
            Assert.That(OpenWithCertificate(removed.Slots, removed.Slots[1], FilePassword, source).FileKeyId,
                        Is.EqualTo(removed.FileKeyId));
        });
    }

    [Test]
    public void TheLastSlotCannotBeRemoved()
    {
        ConfVersion30FileCryptography file = Create(FilePassword);

        Assert.That(() => file.WithoutSlot(file.Slots[0]), Throws.InvalidOperationException);
    }

    [Test]
    public void ASlotThatNeedsTheUnknownPasswordCannotBeWrappedAgain()
    {
        using X509Certificate2 rsa = Make("RSA");
        using X509Certificate2 ecc = Make("P-256");
        var source = new TestCertificateSource(rsa, ecc);
        ConfVersion30FileCryptography file = Create(FilePassword)
            .WithCertificateSlot(rsa, false, 100_000, source)
            .WithCertificateSlot(ecc, false, 100_000, source);
        ConfVersion30FileCryptography opened = OpenWithCertificate(file.Slots, file.Slots[1], null, source);

        Assert.That(() => opened.WithoutSlot(opened.Slots[2]),
                    Throws.InvalidOperationException.With.Message.Contains("Open the file with its password"));
    }

    /// <summary>
    /// Opened with a certificate, a file does not know its password; once its password slot is
    /// removed, no slot needs one, so the file knows it has none.
    /// </summary>
    [Test]
    public void RemovingThePasswordSlotFromAFileOpenedWithACertificateLeavesNoPasswordToKnow()
    {
        using X509Certificate2 rsa = Make("RSA");
        using X509Certificate2 ecc = Make("P-256");
        var source = new TestCertificateSource(rsa, ecc);
        ConfVersion30FileCryptography file = Create(FilePassword)
            .WithCertificateSlot(rsa, false, 100_000, source)
            .WithCertificateSlot(ecc, false, 100_000, source);
        ConfVersion30FileCryptography opened = OpenWithCertificate(file.Slots, file.Slots[1], null, source);

        ConfVersion30FileCryptography removed = opened.WithoutSlot(opened.Slots[0]);

        Assert.Multiple(() =>
        {
            Assert.That(opened.PasswordKnown, Is.False);
            Assert.That(removed.Slots.Select(s => s.Type),
                        Is.EqualTo(new[] { KeySlotType.Certificate, KeySlotType.Certificate }));
            Assert.That(removed.PasswordKnown, Is.True);
            Assert.That(removed.PasswordAvailable, Is.False);
        });
    }

    /// <summary>
    /// #470: opened with its password, a file whose password slot is removed, leaving no slot that
    /// needs the password, no longer has one. It used to keep the old password in memory.
    /// </summary>
    [Test]
    public void RemovingThePasswordSlotWhenNoOtherSlotNeedsItForgetsThePassword()
    {
        using X509Certificate2 rsa = Make("RSA");
        var source = new TestCertificateSource(rsa);
        ConfVersion30FileCryptography file = Create(FilePassword).WithCertificateSlot(rsa, false, 100_000, source);

        ConfVersion30FileCryptography removed = file.WithoutSlot(file.Slots[0]);

        Assert.Multiple(() =>
        {
            Assert.That(removed.Slots.Select(s => s.Type), Is.EqualTo(new[] { KeySlotType.Certificate }));
            Assert.That(removed.PasswordKnown, Is.True);
            Assert.That(removed.PasswordAvailable, Is.False);
        });
    }

    /// <summary>#470: the forgotten password cannot make a certificate+password slot.</summary>
    [Test]
    public void AfterThePasswordSlotIsRemovedNoCertificatePasswordSlotCanBeAdded()
    {
        using X509Certificate2 rsa = Make("RSA");
        using X509Certificate2 ecc = Make("P-256");
        var source = new TestCertificateSource(rsa, ecc);
        ConfVersion30FileCryptography file = Create(FilePassword).WithCertificateSlot(rsa, false, 100_000, source);
        ConfVersion30FileCryptography removed = file.WithoutSlot(file.Slots[0]);

        Assert.That(() => removed.WithCertificateSlot(ecc, true, 100_000, source),
                    Throws.InvalidOperationException);
    }

    /// <summary>
    /// #470: after the password slot is removed, setting the same password again is a change, and
    /// writes a password slot that opens the file.
    /// </summary>
    [Test]
    public void AfterThePasswordSlotIsRemovedTheSamePasswordWritesAPasswordSlotAgain()
    {
        using X509Certificate2 rsa = Make("RSA");
        var source = new TestCertificateSource(rsa);
        ConfVersion30FileCryptography file = Create(FilePassword).WithCertificateSlot(rsa, false, 100_000, source);
        ConfVersion30FileCryptography removed = file.WithoutSlot(file.Slots[0]);

        ConfVersion30FileCryptography saved = removed.ForSave(FilePassword, 100_000, EncryptionScope.FullFile);

        Assert.Multiple(() =>
        {
            Assert.That(saved.Slots.Select(s => s.Type),
                        Is.EqualTo(new[] { KeySlotType.Password, KeySlotType.Certificate }));
            Assert.That(ConfVersion30FileCryptography.Open(saved.Slots, saved.Slots[0], FilePassword, null,
                            EncryptionScope.FullFile, Pbkdf2HmacSha512KeyDerivation.Instance).FileKeyId,
                        Is.EqualTo(saved.FileKeyId));
            Assert.That(saved.PasswordAvailable, Is.True);
        });
    }

    /// <summary>A certificate+password slot that remains still needs the password, so it is kept.</summary>
    [Test]
    public void RemovingThePasswordSlotBesideACertificatePasswordSlotKeepsThePassword()
    {
        using X509Certificate2 ecc = Make("P-256");
        var source = new TestCertificateSource(ecc);
        ConfVersion30FileCryptography file = Create(FilePassword).WithCertificateSlot(ecc, true, 100_000, source);

        ConfVersion30FileCryptography removed = file.WithoutSlot(file.Slots[0]);

        Assert.Multiple(() =>
        {
            Assert.That(removed.Slots.Select(s => s.Type), Is.EqualTo(new[] { KeySlotType.CertificatePassword }));
            Assert.That(removed.PasswordAvailable, Is.True);
            Assert.That(OpenWithCertificate(removed.Slots, removed.Slots[0], FilePassword, source).FileKeyId,
                        Is.EqualTo(removed.FileKeyId));
        });
    }

    /// <summary>#470: the last slot that needs the password need not be a plain password slot.</summary>
    [Test]
    public void RemovingTheLastCertificatePasswordSlotForgetsThePassword()
    {
        using X509Certificate2 rsa = Make("RSA");
        using X509Certificate2 ecc = Make("P-256");
        var source = new TestCertificateSource(rsa, ecc);
        ConfVersion30FileCryptography file = Create(FilePassword)
            .WithCertificateSlot(rsa, false, 100_000, source)
            .WithCertificateSlot(ecc, true, 100_000, source);
        ConfVersion30FileCryptography withoutPasswordSlot = file.WithoutSlot(file.Slots[0]);
        Assume.That(withoutPasswordSlot.PasswordAvailable, Is.True);

        ConfVersion30FileCryptography removed = withoutPasswordSlot.WithoutSlot(withoutPasswordSlot.Slots[1]);

        Assert.Multiple(() =>
        {
            Assert.That(removed.Slots.Select(s => s.Type), Is.EqualTo(new[] { KeySlotType.Certificate }));
            Assert.That(removed.PasswordKnown, Is.True);
            Assert.That(removed.PasswordAvailable, Is.False);
        });
    }

    [TestCase("RSA-OAEP-SHA256", CertificateKeyMethod.RsaOaepSha256)]
    [TestCase("RSA-OAEP-SHA1", CertificateKeyMethod.RsaOaepSha1)]
    [TestCase("ECDH-P256", CertificateKeyMethod.EcdhP256)]
    [TestCase("ECDH-P384", CertificateKeyMethod.EcdhP384)]
    public void TheMethodNamesRoundTrip(string name, CertificateKeyMethod method)
    {
        Assert.Multiple(() =>
        {
            Assert.That(CertificateKeyMethods.Parse(name), Is.EqualTo(method));
            Assert.That(CertificateKeyMethods.NameOf(method), Is.EqualTo(name));
        });
    }

    [TestCase("RSA-PKCS1")]
    [TestCase("RSA-PKCS1-v1_5")]
    [TestCase("rsa-oaep-sha256")]
    [TestCase("ECDH-P521")]
    [TestCase("")]
    public void AnyOtherMethodIsRefusedByName(string name)
    {
        Assert.That(() => CertificateKeyMethods.Parse(name), Throws.TypeOf<UnknownEncryptionNameException>());
    }

    internal static X509Certificate2 Make(string key, bool expired = false)
    {
        return key switch
        {
            "RSA" => TestCertificates.Rsa(expired: expired),
            "P-256" => TestCertificates.Ecdh(ECCurve.NamedCurves.nistP256, expired: expired),
            "P-384" => TestCertificates.Ecdh(ECCurve.NamedCurves.nistP384, expired: expired),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Not a test key.")
        };
    }

    /// <summary>A file under the file password with one more slot, for the certificate.</summary>
    private static ConfVersion30FileCryptography WithSlot(
        X509Certificate2 certificate,
        bool withPassword,
        ICertificateSource source)
    {
        return Create(FilePassword).WithCertificateSlot(certificate, withPassword, 100_000, source);
    }

    private static ConfVersion30FileCryptography Create(string? password)
    {
        return ConfVersion30FileCryptography.Create(
            password, 100_000, EncryptionScope.FullFile, Pbkdf2HmacSha512KeyDerivation.Instance,
            RandomNumberGenerator.GetBytes);
    }

    private static ConfVersion30FileCryptography OpenWithCertificate(
        IReadOnlyList<KeySlot> slots,
        KeySlot slot,
        string? password,
        ICertificateSource source)
    {
        byte[] secret = CertificateKeySlots.RecoverSecret(slot.Certificate!, source);
        return ConfVersion30FileCryptography.Open(
            slots, slot, password, secret, EncryptionScope.FullFile, Pbkdf2HmacSha512KeyDerivation.Instance);
    }

    private static byte[] Sequence(int start, int count)
    {
        return Enumerable.Range(start, count).Select(value => (byte)value).ToArray();
    }
}
