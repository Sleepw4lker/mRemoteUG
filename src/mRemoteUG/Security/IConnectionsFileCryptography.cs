namespace mRemoteUG.Security;

/// <summary>
/// The cryptography of one connections file: one object per file, holding what opens it, through
/// which the serializers and the deserializer encrypt and decrypt everything in it.
/// </summary>
/// <remarks>
/// A writer is given one; the reader makes one once the file has been authenticated
/// (<see cref="Config.Serializers.XmlConnectionsDecryptor.OpenFile"/>). The serializers never
/// see a password or a key, so a format whose key is not the password (ADR-0051: a random file
/// key, wrapped by key slots) is another implementation of this interface rather than a change to
/// them. The value methods take the attribute's name because 3.0 binds it into the associated
/// data. Nothing here assumes the object is dropped after a load or a save, so one can be kept
/// for as long as the file is open.
/// </remarks>
public interface IConnectionsFileCryptography
{
    EncryptionProfile Profile { get; }

    /// <summary>Encrypts the value stored in the attribute <paramref name="attributeName"/>.</summary>
    string EncryptValue(string attributeName, string plainText);

    /// <summary>Decrypts the value stored in the attribute <paramref name="attributeName"/>.</summary>
    /// <exception cref="EncryptionException">The value cannot be authenticated with this file's key.</exception>
    string DecryptValue(string attributeName, string cipherText);

    /// <summary>Encrypts the document's content, for <see cref="EncryptionScope.FullFile"/>.</summary>
    string EncryptDocument(string content);

    /// <summary>Decrypts the document's content, for <see cref="EncryptionScope.FullFile"/>.</summary>
    /// <exception cref="EncryptionException">The content cannot be authenticated with this file's key.</exception>
    string DecryptDocument(string cipherText);
}
