using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;


namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Certificates made in the test, with ephemeral in-memory keys, and a certificate source that
/// holds only them: no test touches the user's certificate store.
/// </summary>
internal static class TestCertificates
{
    /// <summary>An RSA certificate whose key usage allows key encipherment.</summary>
    public static X509Certificate2 Rsa(
        string subject = "CN=mRemoteUG test RSA",
        X509KeyUsageFlags usage = X509KeyUsageFlags.KeyEncipherment,
        bool expired = false,
        int keySize = 2048)
    {
        using var key = RSA.Create(keySize);
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, true));
        (DateTimeOffset notBefore, DateTimeOffset notAfter) = Validity(expired);
        return request.CreateSelfSigned(notBefore, notAfter);
    }

    /// <summary>
    /// An EC certificate whose private key is an ECDH key, as a smartcard's key agreement key is,
    /// signed by a throwaway issuer.
    /// </summary>
    public static X509Certificate2 Ecdh(
        ECCurve curve,
        string subject = "CN=mRemoteUG test ECC",
        X509KeyUsageFlags usage = X509KeyUsageFlags.KeyAgreement,
        bool expired = false,
        bool withPrivateKey = true)
    {
        using var key = ECDiffieHellman.Create(curve);
        using var issuerKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(
            new X500DistinguishedName(subject), new PublicKey(key), HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, true));
        (DateTimeOffset notBefore, DateTimeOffset notAfter) = Validity(expired);
        X509Certificate2 publicOnly = request.Create(
            new X500DistinguishedName("CN=mRemoteUG test issuer"),
            X509SignatureGenerator.CreateForECDsa(issuerKey),
            notBefore,
            notAfter,
            RandomNumberGenerator.GetBytes(8));
        if (!withPrivateKey)
        {
            return publicOnly;
        }

        using (publicOnly)
        {
            return publicOnly.CopyWithPrivateKey(key);
        }
    }

    private static (DateTimeOffset NotBefore, DateTimeOffset NotAfter) Validity(bool expired)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        return expired ? (now.AddYears(-2), now.AddDays(-1)) : (now.AddDays(-1), now.AddYears(1));
    }
}
