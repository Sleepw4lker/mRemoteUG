namespace mRemoteUG.Security;

/// <summary>
/// What opening a file through one way in takes (ADR-0057): the file password, the private key of
/// one certificate, both, or nothing. A key slot is one way in; a 2.9 file has one, its password
/// or nothing.
/// </summary>
/// <param name="Password">Whether the file password is needed.</param>
/// <param name="Thumbprint">The thumbprint of the certificate whose private key is needed, or null.</param>
internal readonly record struct KeySlotNeeds(bool Password, string? Thumbprint)
{
    /// <summary>Anyone can open it: an obfuscated slot, or a 2.9 file without a password.</summary>
    public static KeySlotNeeds Nothing => new(false, null);

    /// <summary>The file password alone: a password slot, or a 2.9 file with a password.</summary>
    public static KeySlotNeeds PasswordAlone => new(true, null);

    /// <summary>What <paramref name="slot"/> needs.</summary>
    /// <param name="slot">The slot.</param>
    public static KeySlotNeeds Of(KeySlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);

        return Of(slot.Type, slot.Certificate);
    }

    /// <summary>What a slot of <paramref name="type"/> for <paramref name="certificate"/> needs.</summary>
    /// <param name="type">The slot type.</param>
    /// <param name="certificate">The slot's certificate, or null for a slot without one.</param>
    /// <exception cref="ArgumentException">A certificate slot without its certificate.</exception>
    public static KeySlotNeeds Of(KeySlotType type, CertificateSlotData? certificate)
    {
        if (type is not (KeySlotType.Certificate or KeySlotType.CertificatePassword))
        {
            return new KeySlotNeeds(type == KeySlotType.Password, null);
        }

        if (certificate == null)
        {
            throw new ArgumentException("A certificate slot carries its certificate.", nameof(certificate));
        }

        return new KeySlotNeeds(
            type == KeySlotType.CertificatePassword, certificate.Thumbprint.ToUpperInvariant());
    }

    /// <summary>
    /// Whether whoever has what <paramref name="other"/> needs has all this needs, too: this needs
    /// no more than <paramref name="other"/>.
    /// </summary>
    /// <param name="other">The other way in.</param>
    public bool IsMetBy(KeySlotNeeds other)
    {
        return (!Password || other.Password)
               && (Thumbprint == null || string.Equals(Thumbprint, other.Thumbprint, StringComparison.Ordinal));
    }
}
