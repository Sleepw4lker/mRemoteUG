using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace mRemoteUG.Security;

/// <summary>
/// Where certificate slots find certificates and their private keys: <c>CurrentUser\My</c>
/// (<see cref="CurrentUserCertificateSource"/>), or a test's own certificates.
/// </summary>
/// <remarks>
/// The private key operation runs wherever the key lives: CNG, a legacy CryptoAPI provider, or a
/// smartcard key storage provider, which asks for its PIN itself. Nothing here handles a PIN.
/// </remarks>
public interface ICertificateSource
{
    /// <summary>The certificates with a private key, for choosing one; the caller disposes them.</summary>
    IReadOnlyList<X509Certificate2> Certificates();

    /// <summary>
    /// The certificate with this SHA-1 thumbprint and a private key, or null when it is not
    /// present; the caller disposes it.
    /// </summary>
    X509Certificate2? Find(string thumbprint);

    /// <summary>The RSA private key, or null when the certificate has none.</summary>
    RSA? RsaPrivateKey(X509Certificate2 certificate);

    /// <summary>The ECDH private key, or null when the certificate has none, or one that cannot do ECDH.</summary>
    ECDiffieHellman? EcdhPrivateKey(X509Certificate2 certificate);
}
