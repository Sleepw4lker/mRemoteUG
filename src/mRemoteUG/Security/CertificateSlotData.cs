using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace mRemoteUG.Security;

/// <summary>
/// What a certificate slot carries besides the wrapped key (ADR-0056): the certificate, how its
/// key recovers the slot's secret, and the public half of that exchange.
/// </summary>
/// <remarks>
/// The whole certificate is kept, not only its thumbprint: the slot can then be wrapped again for a
/// new file key (a new password, a removed slot) from the public key alone, without the token, and
/// its expiry is known without the certificate store. The thumbprint locates the private key in
/// <c>CurrentUser\My</c>; the subject is for people.
/// </remarks>
public sealed record CertificateSlotData
{
    /// <param name="certificate">The certificate, DER.</param>
    /// <param name="method">How its key recovers the secret.</param>
    /// <param name="keyExchange">
    /// The RSA-OAEP ciphertext of the slot's secret, or the ephemeral ECDH public key as a
    /// SubjectPublicKeyInfo, DER.
    /// </param>
    /// <exception cref="CryptographicException">The certificate is not DER that .NET can read.</exception>
    public CertificateSlotData(byte[] certificate, CertificateKeyMethod method, byte[] keyExchange)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        ArgumentNullException.ThrowIfNull(keyExchange);

        using X509Certificate2 parsed = X509CertificateLoader.LoadCertificate(certificate);
        Certificate = certificate;
        Method = method;
        KeyExchange = keyExchange;
        Thumbprint = parsed.Thumbprint;
        Subject = parsed.Subject;
        NotAfter = parsed.NotAfter;
        CertificateHash = Convert.ToHexStringLower(SHA256.HashData(certificate));
    }

    /// <summary>The certificate, DER.</summary>
    public byte[] Certificate { get; }

    public CertificateKeyMethod Method { get; }

    /// <summary>The RSA-OAEP ciphertext, or the ephemeral ECDH public key (SubjectPublicKeyInfo).</summary>
    public byte[] KeyExchange { get; }

    /// <summary>The SHA-1 thumbprint, uppercase hex, as the certificate store finds it.</summary>
    public string Thumbprint { get; }

    /// <summary>The subject's distinguished name, as Windows formats it.</summary>
    public string Subject { get; }

    /// <summary>When the certificate expires, in local time.</summary>
    public DateTime NotAfter { get; }

    /// <summary>SHA-256 over the certificate's DER, lowercase hex: what the slot's associated data binds.</summary>
    public string CertificateHash { get; }

    /// <summary>The certificate as an object; the caller disposes it.</summary>
    public X509Certificate2 LoadCertificate()
    {
        return X509CertificateLoader.LoadCertificate(Certificate);
    }
}
