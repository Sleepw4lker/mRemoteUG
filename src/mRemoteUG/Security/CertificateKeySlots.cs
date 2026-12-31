using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace mRemoteUG.Security;

/// <summary>
/// The certificate half of a certificate or certificate+password slot (ADR-0056): which
/// certificates qualify, the 32-byte secret only the private key recovers, and the wrapping key
/// made from it.
/// </summary>
/// <remarks>
/// <para>
/// <b>RSA:</b> a random 32-byte secret, encrypted with RSA-OAEP-SHA256, or RSA-OAEP-SHA1 for a key
/// whose provider refuses SHA-256. Never PKCS#1 v1.5.
/// </para>
/// <para>
/// <b>ECDH:</b> a fresh ephemeral key on the certificate's curve (P-256 or P-384); the secret is
/// SHA-256 over the shared secret, as CNG's <c>BCRYPT_KDF_HASH</c> computes it
/// (<see cref="ECDiffieHellman.DeriveKeyFromHash(ECDiffieHellmanPublicKey, HashAlgorithmName)"/>
/// with nothing prepended or appended). That KDF is the one smartcard minidrivers list; the raw
/// secret is not. The slot keeps the ephemeral public key as a SubjectPublicKeyInfo.
/// </para>
/// <para>
/// <b>Wrapping key:</b> HKDF-SHA256 with an empty salt over the secret, or over the secret followed
/// by the 32-byte PBKDF2 password key for certificate+password, with the info
/// <c>mRemoteUG/3.0|key-slot|certificate</c> or <c>mRemoteUG/3.0|key-slot|certificate+password</c>.
/// It wraps the file key in the 3.0 envelope, with the slot's parameters as associated data
/// (<see cref="KeySlot.AssociatedData"/>).
/// </para>
/// </remarks>
public static class CertificateKeySlots
{
    /// <summary>The length of the secret, and of the keys made from it.</summary>
    public const int SecretBytes = 32;

    private const string RsaOid = "1.2.840.113549.1.1.1";
    private const string EcOid = "1.2.840.10045.2.1";

    /// <summary>
    /// The method a new slot for <paramref name="certificate"/> starts with, or null when the
    /// certificate cannot hold a slot: an RSA key whose key usage allows key encipherment, or a
    /// P-256 or P-384 key whose key usage allows key agreement. A certificate without a key usage
    /// extension allows both (RFC 5280).
    /// </summary>
    public static CertificateKeyMethod? MethodFor(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        X509KeyUsageFlags? usage = certificate.Extensions.OfType<X509KeyUsageExtension>()
            .Select(extension => (X509KeyUsageFlags?)extension.KeyUsages)
            .FirstOrDefault();
        string keyAlgorithm = certificate.GetKeyAlgorithm();
        if (keyAlgorithm == RsaOid)
        {
            return usage == null || usage.Value.HasFlag(X509KeyUsageFlags.KeyEncipherment)
                ? CertificateKeyMethod.RsaOaepSha256
                : null;
        }

        if (keyAlgorithm != EcOid || (usage != null && !usage.Value.HasFlag(X509KeyUsageFlags.KeyAgreement)))
        {
            return null;
        }

        using ECDiffieHellman? publicKey = certificate.GetECDiffieHellmanPublicKey();
        return publicKey == null ? null : MethodForCurve(publicKey.ExportParameters(false).Curve);
    }

    /// <summary>
    /// A new secret for a slot: the secret itself, and what the slot keeps of it (the RSA ciphertext
    /// or the ephemeral public key). Needs only the certificate's public key.
    /// </summary>
    /// <exception cref="CryptographicException">The certificate's key does not fit the method.</exception>
    public static (byte[] Kept, byte[] Secret) CreateSecret(
        X509Certificate2 certificate,
        CertificateKeyMethod method,
        Func<int, byte[]> randomBytes)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        ArgumentNullException.ThrowIfNull(randomBytes);

        if (CertificateKeyMethods.IsRsa(method))
        {
            using RSA publicKey = certificate.GetRSAPublicKey()
                ?? throw new CryptographicException("The certificate has no RSA key.");
            byte[] secret = randomBytes(SecretBytes);
            return (publicKey.Encrypt(secret, Padding(method)), secret);
        }

        using ECDiffieHellman certificateKey = certificate.GetECDiffieHellmanPublicKey()
            ?? throw new CryptographicException("The certificate has no EC key.");
        ECCurve curve = CurveOf(method);
        if (MethodForCurve(certificateKey.ExportParameters(false).Curve) != method)
        {
            throw new CryptographicException(
                $"The certificate's key is not on the curve {CertificateKeyMethods.NameOf(method)} names.");
        }

        using var ephemeral = ECDiffieHellman.Create(curve);
        byte[] shared = ephemeral.DeriveKeyFromHash(certificateKey.PublicKey, HashAlgorithmName.SHA256);
        return (ephemeral.ExportSubjectPublicKeyInfo(), shared);
    }

    /// <summary>
    /// The slot's secret, recovered with the private key the source holds for its certificate.
    /// Windows may ask for a smartcard's PIN, or for the card, while this runs.
    /// </summary>
    /// <exception cref="CertificateNotFoundException">The certificate, or its private key, is not there.</exception>
    /// <exception cref="CryptographicException">The private key refused, or the user cancelled its prompt.</exception>
    public static byte[] RecoverSecret(CertificateSlotData slot, ICertificateSource source)
    {
        ArgumentNullException.ThrowIfNull(slot);

        ArgumentNullException.ThrowIfNull(source);

        using X509Certificate2 certificate = source.Find(slot.Thumbprint)
            ?? throw new CertificateNotFoundException(slot.Thumbprint, slot.Subject);
        if (CertificateKeyMethods.IsRsa(slot.Method))
        {
            using RSA privateKey = source.RsaPrivateKey(certificate)
                ?? throw new CertificateNotFoundException(slot.Thumbprint, slot.Subject);
            return privateKey.Decrypt(slot.KeyExchange, Padding(slot.Method));
        }

        using ECDiffieHellman privateEcdh = source.EcdhPrivateKey(certificate)
            ?? throw new CertificateNotFoundException(slot.Thumbprint, slot.Subject);
        using var peer = ECDiffieHellman.Create();
        peer.ImportSubjectPublicKeyInfo(slot.KeyExchange, out int read);
        if (read != slot.KeyExchange.Length || MethodForCurve(peer.ExportParameters(false).Curve) != slot.Method)
        {
            throw new CryptographicException(
                $"The slot's ephemeral key is not a {CertificateKeyMethods.NameOf(slot.Method)} public key.");
        }

        return privateEcdh.DeriveKeyFromHash(peer.PublicKey, HashAlgorithmName.SHA256);
    }

    /// <summary>
    /// The key that wraps the file key: HKDF-SHA256 over the secret, and the password key after it
    /// for certificate+password; see the remarks on the class.
    /// </summary>
    /// <param name="type">Certificate or CertificatePassword.</param>
    /// <param name="secret">The certificate's 32-byte secret.</param>
    /// <param name="passwordKey">The 32-byte PBKDF2 key, for CertificatePassword only.</param>
    public static byte[] WrappingKey(KeySlotType type, byte[] secret, byte[]? passwordKey)
    {
        ArgumentNullException.ThrowIfNull(secret);

        if (type is not (KeySlotType.Certificate or KeySlotType.CertificatePassword))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Not a certificate slot type.");
        }

        if ((type == KeySlotType.CertificatePassword) != (passwordKey != null))
        {
            throw new ArgumentException("A certificate+password slot needs the password key, and only it does.");
        }

        byte[] input = passwordKey == null ? (byte[])secret.Clone() : [.. secret, .. passwordKey];
        string info = $"{ConfVersion30FileCryptography.Domain}|key-slot|{KeySlotTypes.NameOf(type)}";
        try
        {
            return HKDF.DeriveKey(HashAlgorithmName.SHA256, input, SecretBytes, [], Encoding.ASCII.GetBytes(info));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(input);
        }
    }

    /// <summary>
    /// Whether the slot's certificate is past its end date or, as far as Windows already knows
    /// without going online, revoked. Neither stops the file from opening.
    /// </summary>
    public static CertificateSlotStatus StatusOf(CertificateSlotData slot, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(slot);

        if (slot.NotAfter < now)
        {
            return CertificateSlotStatus.Expired;
        }

        using X509Certificate2 certificate = slot.LoadCertificate();
        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.Offline;
        chain.ChainPolicy.DisableCertificateDownloads = true;
        chain.ChainPolicy.VerificationFlags = X509VerificationFlags.AllFlags;
        chain.Build(certificate);
        bool revoked = chain.ChainStatus.Any(status => status.Status.HasFlag(X509ChainStatusFlags.Revoked));
        foreach (X509ChainElement element in chain.ChainElements)
        {
            element.Certificate.Dispose();
        }

        return revoked ? CertificateSlotStatus.Revoked : CertificateSlotStatus.Current;
    }

    private static RSAEncryptionPadding Padding(CertificateKeyMethod method)
    {
        return method switch
        {
            CertificateKeyMethod.RsaOaepSha256 => RSAEncryptionPadding.OaepSHA256,
            CertificateKeyMethod.RsaOaepSha1 => RSAEncryptionPadding.OaepSHA1,
            _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Not an RSA method.")
        };
    }

    private static ECCurve CurveOf(CertificateKeyMethod method)
    {
        return method switch
        {
            CertificateKeyMethod.EcdhP256 => ECCurve.NamedCurves.nistP256,
            CertificateKeyMethod.EcdhP384 => ECCurve.NamedCurves.nistP384,
            _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Not an ECDH method.")
        };
    }

    private static CertificateKeyMethod? MethodForCurve(ECCurve curve)
    {
        string? oid = curve.Oid?.Value;
        string? name = curve.Oid?.FriendlyName;
        if (oid == ECCurve.NamedCurves.nistP256.Oid.Value || name is "nistP256" or "ECDSA_P256" or "ECDH_P256")
        {
            return CertificateKeyMethod.EcdhP256;
        }

        if (oid == ECCurve.NamedCurves.nistP384.Oid.Value || name is "nistP384" or "ECDSA_P384" or "ECDH_P384")
        {
            return CertificateKeyMethod.EcdhP384;
        }

        return null;
    }
}
