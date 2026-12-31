namespace mRemoteUG.Security;

/// <summary>
/// How a certificate slot's secret is recovered with the certificate's private key (ADR-0056).
/// The names a file writes are in <see cref="CertificateKeyMethods"/>.
/// </summary>
public enum CertificateKeyMethod
{
    /// <summary>RSA-OAEP with SHA-256 encrypts the slot's 32-byte secret.</summary>
    RsaOaepSha256,

    /// <summary>
    /// RSA-OAEP with SHA-1, for a key whose provider cannot decrypt OAEP with SHA-256, such as a
    /// legacy CryptoAPI key. Chosen only when the provider refused SHA-256 when the slot was added.
    /// PKCS#1 v1.5 is never used.
    /// </summary>
    RsaOaepSha1,

    /// <summary>ECDH on P-256 between a fresh ephemeral key and the certificate's key.</summary>
    EcdhP256,

    /// <summary>ECDH on P-384 between a fresh ephemeral key and the certificate's key.</summary>
    EcdhP384
}
