using mRemoteUG.Security;
using mRemoteUG.Security.Authentication;
using mRemoteUG.Security.Factories;
using mRemoteUG.Tree.Root;

namespace mRemoteUG.Config.Serializers;

public class XmlConnectionsDecryptor
{
    private readonly ICryptographyProvider _cryptographyProvider;
    private readonly RootNodeInfo _rootNodeInfo;

    public Func<string?>? AuthenticationRequestor { get; set; }

    public int KeyDerivationIterations
    {
        get { return _cryptographyProvider.KeyDerivationIterations; }
        set { _cryptographyProvider.KeyDerivationIterations = value; }
    }


    public XmlConnectionsDecryptor(
        BlockCipherEngines blockCipherEngine,
        BlockCipherModes blockCipherMode,
        RootNodeInfo rootNodeInfo)
    {
        _cryptographyProvider = new CryptoProviderFactory(blockCipherEngine, blockCipherMode).Build();
        _rootNodeInfo = rootNodeInfo;
    }

    /// <summary>
    /// The file's cryptography, for decrypting its document and its values. Called once
    /// <see cref="ConnectionsFileIsAuthentic"/> has answered true: its key is the password that
    /// opened the file.
    /// </summary>
    /// <remarks>
    /// This is the 2.9 decoder. The deserializer chooses it by the root's ConfVersion alone
    /// (ADR-0051); a 3.0 file is opened through its key slot instead
    /// (<see cref="ConfVersion30FileCryptography"/>).
    /// </remarks>
    /// <param name="scope">What the file says is encrypted.</param>
    public IConnectionsFileCryptography OpenFile(EncryptionScope scope)
    {
        var profile = EncryptionProfile.ForConfVersion29(KeyDerivationIterations, scope);
        return new ConfVersion29FileCryptography(profile, _rootNodeInfo.PasswordString);
    }

    public bool ConnectionsFileIsAuthentic(string protectedString)
    {
        bool connectionsFileIsNotEncrypted = false;
        try
        {
            connectionsFileIsNotEncrypted =
                _cryptographyProvider.Decrypt(protectedString, _rootNodeInfo.PasswordString)
                == "ThisIsNotProtected";
        }
        catch (EncryptionException)
        {
            // Expected, and the answer to the question being asked: the file did not
            // decrypt with the default password, so it is protected with another one.
            // Fall through to Authenticate, which prompts for it.
        }
        return connectionsFileIsNotEncrypted
            || Authenticate(protectedString, _rootNodeInfo.PasswordString);
    }

    private bool Authenticate(string cipherText, string password)
    {
        // Without a requestor nobody can be asked for the password. The import path builds its
        // deserializer that way, and PasswordAuthenticator refused the null with an
        // ArgumentNullException on this same line; this keeps the throw and names the cause.
        Func<string?> authenticationRequestor = AuthenticationRequestor
            ?? throw new InvalidOperationException(
                "The connections file is protected with a password and there is no way to ask for it.");
        var authenticator = new PasswordAuthenticator(_cryptographyProvider, cipherText, authenticationRequestor);
        bool authenticated = authenticator.Authenticate(password);

        if (!authenticated)
        {
            return false;
        }

        // Not null: Authenticate returned true, which its [MemberNotNullWhen] says sets it. The
        // compiler applies that attribute only to calls on `this`, not on another instance.
        _rootNodeInfo.PasswordString = authenticator.LastAuthenticatedPassword!;
        return true;
    }
}
