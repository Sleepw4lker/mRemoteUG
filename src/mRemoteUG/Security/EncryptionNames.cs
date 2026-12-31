namespace mRemoteUG.Security;

/// <summary>Reads the names a connections file gives its cipher, mode and key derivation.</summary>
/// <remarks>
/// An unknown name is refused by name, never read as the enum's first member (ADR-0051). In 2.9
/// an unparseable engine or mode name silently became AES/GCM, so a file from a later format
/// that names another cipher would have been decrypted as AES and shown as a wrong password.
/// <see cref="Enum.TryParse{TEnum}(string?, bool, out TEnum)"/> is not used: it also accepts a
/// number ("1" is Twofish, "7" is no member at all), a comma-separated list and surrounding
/// blanks, none of which is a name.
/// </remarks>
public static class EncryptionNames
{
    /// <summary>
    /// The member of <typeparamref name="TEnum"/> named <paramref name="declaredName"/>, ignoring case.
    /// </summary>
    /// <param name="attributeName">Where the file declares it, named in the refusal.</param>
    /// <param name="declaredName">The name as the file writes it.</param>
    /// <exception cref="UnknownEncryptionNameException">No member has that name.</exception>
    public static TEnum Parse<TEnum>(string attributeName, string declaredName) where TEnum : struct, Enum
    {
        foreach (string name in Enum.GetNames<TEnum>())
        {
            if (string.Equals(name, declaredName, StringComparison.OrdinalIgnoreCase))
            {
                return Enum.Parse<TEnum>(name);
            }
        }

        throw new UnknownEncryptionNameException(attributeName, declaredName);
    }
}
