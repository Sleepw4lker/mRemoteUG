using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace mRemoteUG.Security;

/// <summary>
/// <c>CurrentUser\My</c>, opened read-only: the user's certificates, smartcard certificates
/// included while Windows has them propagated into the store (ADR-0056).
/// </summary>
public sealed class CurrentUserCertificateSource : ICertificateSource
{
    public static CurrentUserCertificateSource Instance { get; } = new CurrentUserCertificateSource();

    private CurrentUserCertificateSource()
    {
    }

    public IReadOnlyList<X509Certificate2> Certificates()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        var withKey = new List<X509Certificate2>();
        foreach (X509Certificate2 certificate in store.Certificates)
        {
            if (certificate.HasPrivateKey)
            {
                withKey.Add(certificate);
            }
            else
            {
                certificate.Dispose();
            }
        }

        return withKey;
    }

    public X509Certificate2? Find(string thumbprint)
    {
        ArgumentException.ThrowIfNullOrEmpty(thumbprint);

        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        X509Certificate2Collection found = store.Certificates.Find(
            X509FindType.FindByThumbprint, thumbprint, validOnly: false);
        X509Certificate2? match = null;
        foreach (X509Certificate2 certificate in found)
        {
            if (match == null && certificate.HasPrivateKey)
            {
                match = certificate;
            }
            else
            {
                certificate.Dispose();
            }
        }

        return match;
    }

    public RSA? RsaPrivateKey(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        return certificate.GetRSAPrivateKey();
    }

    public ECDiffieHellman? EcdhPrivateKey(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        try
        {
            // Null for a CNG key in the ECDSA algorithm group, which cannot do ECDH.
            return certificate.GetECDiffieHellmanPrivateKey();
        }
        catch (NotSupportedException)
        {
            // A legacy CryptoAPI key: CryptoAPI has no ECDH.
            return null;
        }
    }
}
