namespace mRemoteUG.Security;

/// <summary>
/// Thrown when a connections file names a cipher, mode or key derivation this build does not
/// know at all, as opposed to <see cref="UnsupportedEncryptionException"/>, which is a name it
/// knows and no longer implements.
/// </summary>
/// <remarks>
/// Deliberately not an <see cref="EncryptionException"/>: the load treats an EncryptionException
/// from a decryption as a wrong password and prompts, and a file that names an unknown cipher
/// is not a password problem (ADR-0051).
/// </remarks>
[Serializable]
public class UnknownEncryptionNameException : Exception
{
    /// <summary>The root attribute that carries the name, such as EncryptionEngine.</summary>
    public string AttributeName { get; }

    /// <summary>The name as the file writes it.</summary>
    public string DeclaredName { get; }

    public UnknownEncryptionNameException(string attributeName, string declaredName)
        : base($"The connections file declares {attributeName} '{declaredName}', which this build does not know.")
    {
        AttributeName = attributeName;
        DeclaredName = declaredName;
    }

    /// <summary>For a name this build knows of but does not implement, such as a reserved slot type.</summary>
    public UnknownEncryptionNameException(string attributeName, string declaredName, string message)
        : base(message)
    {
        AttributeName = attributeName;
        DeclaredName = declaredName;
    }
}
