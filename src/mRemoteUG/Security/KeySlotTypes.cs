namespace mRemoteUG.Security;

/// <summary>The slot type names a 3.0 file writes, and the ones it may not use yet.</summary>
public static class KeySlotTypes
{
    /// <summary>Where a file declares the type, named in a refusal.</summary>
    public const string AttributeName = "KeySlot Type";

    public const string PasswordName = "password";

    public const string ObfuscatedName = "obfuscated";

    public const string CertificateName = "certificate";

    public const string CertificatePasswordName = "certificate+password";

    /// <summary>
    /// Reserved by ADR-0051 for a later build: a file with one of these is refused by name, saying
    /// that the type is not supported yet, never read as another slot type.
    /// </summary>
    public static readonly IReadOnlyList<string> Reserved = ["mlkem-hybrid"];

    /// <summary>The name a file writes for <paramref name="type"/>.</summary>
    public static string NameOf(KeySlotType type)
    {
        return type switch
        {
            KeySlotType.Password => PasswordName,
            KeySlotType.Obfuscated => ObfuscatedName,
            KeySlotType.Certificate => CertificateName,
            KeySlotType.CertificatePassword => CertificatePasswordName,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not a key slot type.")
        };
    }

    /// <summary>The slot type a file declares, ignoring case as the other encryption names do.</summary>
    /// <exception cref="UnknownEncryptionNameException">
    /// The name is reserved for a later build, or not a slot type at all.
    /// </exception>
    public static KeySlotType Parse(string declaredName)
    {
        ArgumentNullException.ThrowIfNull(declaredName);

        if (string.Equals(declaredName, PasswordName, StringComparison.OrdinalIgnoreCase))
        {
            return KeySlotType.Password;
        }

        if (string.Equals(declaredName, ObfuscatedName, StringComparison.OrdinalIgnoreCase))
        {
            return KeySlotType.Obfuscated;
        }

        if (string.Equals(declaredName, CertificateName, StringComparison.OrdinalIgnoreCase))
        {
            return KeySlotType.Certificate;
        }

        if (string.Equals(declaredName, CertificatePasswordName, StringComparison.OrdinalIgnoreCase))
        {
            return KeySlotType.CertificatePassword;
        }

        if (Reserved.Contains(declaredName, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnknownEncryptionNameException(
                AttributeName,
                declaredName,
                $"The connections file has a key slot of type '{declaredName}', which is not supported " +
                "yet: the name is reserved for a later version.");
        }

        throw new UnknownEncryptionNameException(AttributeName, declaredName);
    }
}
