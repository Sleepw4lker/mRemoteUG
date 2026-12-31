using mRemoteUG.Security.Factories;

namespace mRemoteUG.Security;

/// <summary>
/// A 2.9 file, byte for byte as before #323: every value and the document are encrypted on their
/// own by <see cref="SymmetricEncryption.AeadCryptographyProvider"/>, each with its own salt and
/// its own derivation from the file password.
/// </summary>
/// <remarks>
/// The file's key is its password, so that is what this holds. The attribute names are not used:
/// 2.9 binds nothing but the salt into a value. ADR-0051 keeps this path unchanged for as long as
/// 2.9 files are read.
/// </remarks>
public sealed class ConfVersion29FileCryptography : IConnectionsFileCryptography
{
    private readonly ICryptographyProvider _cryptographyProvider;
    private readonly string _password;

    /// <param name="profile">A 2.9 profile.</param>
    /// <param name="password">The file password; the default password for a file without one.</param>
    /// <exception cref="UnsupportedEncryptionException">The profile names a cipher other than AES-GCM.</exception>
    public ConfVersion29FileCryptography(EncryptionProfile profile, string password)
        : this(profile, password, BuildProvider(profile))
    {
    }

    /// <summary>
    /// Takes the provider, so that a test can give it a fixed source of salts and nonces.
    /// </summary>
    internal ConfVersion29FileCryptography(
        EncryptionProfile profile,
        string password,
        ICryptographyProvider cryptographyProvider)
    {
        ArgumentNullException.ThrowIfNull(profile);

        ArgumentNullException.ThrowIfNull(password);

        ArgumentNullException.ThrowIfNull(cryptographyProvider);

        if (profile.FormatVersion != EncryptionProfile.ConfVersion29
            || profile.KeyDerivationFunction != KeyDerivationFunction.Pbkdf2HmacSha1)
        {
            throw new ArgumentException(
                $"Not a 2.9 profile: ConfVersion {profile.FormatVersion}, {profile.KeyDerivationFunction}.",
                nameof(profile));
        }

        cryptographyProvider.KeyDerivationIterations = profile.KeyDerivationIterations;
        Profile = profile;
        _password = password;
        _cryptographyProvider = cryptographyProvider;
    }

    public EncryptionProfile Profile { get; }

    public string EncryptValue(string attributeName, string plainText)
    {
        return _cryptographyProvider.Encrypt(plainText, _password);
    }

    public string DecryptValue(string attributeName, string cipherText)
    {
        return Decrypt(cipherText);
    }

    public string EncryptDocument(string content)
    {
        return _cryptographyProvider.Encrypt(content, _password);
    }

    public string DecryptDocument(string cipherText)
    {
        return Decrypt(cipherText);
    }

    private string Decrypt(string cipherText)
    {
        // An empty attribute is an empty value, not an envelope to authenticate.
        return cipherText == "" ? "" : _cryptographyProvider.Decrypt(cipherText, _password);
    }

    private static ICryptographyProvider BuildProvider(EncryptionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return new CryptoProviderFactory(profile.CipherEngine, profile.CipherMode).Build();
    }
}
