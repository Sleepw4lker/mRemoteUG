namespace mRemoteUG.Security;

/// <summary>The names a 3.0 file writes for <see cref="CertificateKeyMethod"/>.</summary>
public static class CertificateKeyMethods
{
    /// <summary>Where a file declares the method, named in a refusal.</summary>
    public const string AttributeName = "KeySlot Method";

    private static readonly (CertificateKeyMethod Method, string Name)[] s_names =
    [
        (CertificateKeyMethod.RsaOaepSha256, "RSA-OAEP-SHA256"),
        (CertificateKeyMethod.RsaOaepSha1, "RSA-OAEP-SHA1"),
        (CertificateKeyMethod.EcdhP256, "ECDH-P256"),
        (CertificateKeyMethod.EcdhP384, "ECDH-P384"),
    ];

    public static string NameOf(CertificateKeyMethod method)
    {
        foreach ((CertificateKeyMethod known, string name) in s_names)
        {
            if (known == method)
            {
                return name;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(method), method, "Not a certificate key method.");
    }

    /// <summary>
    /// The method a file declares, compared exactly: PKCS#1 v1.5, or anything else, is refused by name.
    /// </summary>
    /// <exception cref="UnknownEncryptionNameException">Not a method this build reads.</exception>
    public static CertificateKeyMethod Parse(string declaredName)
    {
        ArgumentNullException.ThrowIfNull(declaredName);

        foreach ((CertificateKeyMethod method, string name) in s_names)
        {
            if (string.Equals(declaredName, name, StringComparison.Ordinal))
            {
                return method;
            }
        }

        throw new UnknownEncryptionNameException(AttributeName, declaredName);
    }

    /// <summary>Whether the method is RSA rather than ECDH.</summary>
    public static bool IsRsa(CertificateKeyMethod method)
    {
        return method is CertificateKeyMethod.RsaOaepSha256 or CertificateKeyMethod.RsaOaepSha1;
    }
}
