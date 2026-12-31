using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using mRemoteUG.Security;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// A certificate source with the test's own certificates. It can refuse RSA-OAEP with SHA-256 as a
/// CryptoAPI key or some smartcard providers do, and counts the private key operations.
/// </summary>
internal sealed class TestCertificateSource : ICertificateSource
{
    private readonly List<X509Certificate2> _certificates;

    public TestCertificateSource(params X509Certificate2[] certificates)
    {
        _certificates = [.. certificates];
    }

    /// <summary>Whether RSA decryption with OAEP-SHA256 is refused, as RSACryptoServiceProvider refuses it.</summary>
    public bool RefuseOaepSha256 { get; init; }

    /// <summary>
    /// Whether every RSA decryption is refused with NTE_BAD_KEY, as the Smart Card Key Storage
    /// Provider refuses a key the card keeps for signing only (a YubiKey's PIV slot 9c).
    /// </summary>
    public bool SignOnly { get; init; }

    /// <summary>When set, every lookup answers with this certificate's key: the wrong private key.</summary>
    public X509Certificate2? Impostor { get; init; }

    /// <summary>How many times a private key was handed out.</summary>
    public int PrivateKeyUses { get; private set; }

    public IReadOnlyList<X509Certificate2> Certificates()
    {
        return _certificates.Select(Copy).ToList();
    }

    public X509Certificate2? Find(string thumbprint)
    {
        X509Certificate2? found = _certificates.FirstOrDefault(
            certificate => string.Equals(certificate.Thumbprint, thumbprint, StringComparison.OrdinalIgnoreCase));
        return found == null ? null : Copy(found);
    }

    public RSA? RsaPrivateKey(X509Certificate2 certificate)
    {
        PrivateKeyUses++;
        RSA? key = (Impostor ?? certificate).GetRSAPrivateKey();
        if (key == null)
        {
            return null;
        }

        if (SignOnly)
        {
            return new SignOnlyRsa(key);
        }

        return RefuseOaepSha256 ? new Sha1OnlyRsa(key) : key;
    }

    public ECDiffieHellman? EcdhPrivateKey(X509Certificate2 certificate)
    {
        PrivateKeyUses++;
        return (Impostor ?? certificate).GetECDiffieHellmanPrivateKey();
    }

    private static X509Certificate2 Copy(X509Certificate2 certificate)
    {
        return new X509Certificate2(certificate);
    }

    /// <summary>An RSA key that refuses every decryption with NTE_BAD_KEY, like a smart card's signing key.</summary>
    private sealed class SignOnlyRsa : RSA
    {
        private const int NteBadKey = unchecked((int)0x80090003);

        private readonly RSA _inner;

        public SignOnlyRsa(RSA inner)
        {
            _inner = inner;
            KeySizeValue = inner.KeySize;
        }

        public override byte[] Decrypt(byte[] data, RSAEncryptionPadding padding)
        {
            throw new CryptographicException(NteBadKey);
        }

        public override byte[] Encrypt(byte[] data, RSAEncryptionPadding padding)
        {
            return _inner.Encrypt(data, padding);
        }

        public override RSAParameters ExportParameters(bool includePrivateParameters)
        {
            return _inner.ExportParameters(includePrivateParameters);
        }

        public override void ImportParameters(RSAParameters parameters)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>An RSA key that decrypts OAEP with SHA-1 and PKCS#1 only, like RSACryptoServiceProvider.</summary>
    private sealed class Sha1OnlyRsa : RSA
    {
        private readonly RSA _inner;

        public Sha1OnlyRsa(RSA inner)
        {
            _inner = inner;
            KeySizeValue = inner.KeySize;
        }

        public override byte[] Decrypt(byte[] data, RSAEncryptionPadding padding)
        {
            if (padding != RSAEncryptionPadding.OaepSHA1 && padding != RSAEncryptionPadding.Pkcs1)
            {
                throw new CryptographicException("The padding mode is not supported.");
            }

            return _inner.Decrypt(data, padding);
        }

        public override byte[] Encrypt(byte[] data, RSAEncryptionPadding padding)
        {
            return _inner.Encrypt(data, padding);
        }

        public override RSAParameters ExportParameters(bool includePrivateParameters)
        {
            return _inner.ExportParameters(includePrivateParameters);
        }

        public override void ImportParameters(RSAParameters parameters)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
