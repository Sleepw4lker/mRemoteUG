namespace mRemoteUG.Security;

/// <summary>
/// How one connections file is protected: its format version, cipher, key derivation and work
/// factor, and whether the whole document or only each password is encrypted.
/// </summary>
/// <remarks>
/// It describes a file, not the settings: a file is read with the profile it declares. A 2.9
/// file is saved with the profile the settings give (<see cref="ForConfVersion29"/>); a 3.0 file
/// keeps its own (<see cref="ForConfVersion30"/>). In 3.0 the key derivation and its parameters
/// belong to the key slot (<see cref="KeySlot"/>), which authenticates them itself; the profile
/// repeats the slot's count for information only.
/// </remarks>
/// <param name="FormatVersion">The file's ConfVersion, always written as X.Y (ADR-0051).</param>
/// <param name="CipherEngine">The block cipher.</param>
/// <param name="CipherMode">The cipher mode.</param>
/// <param name="KeyDerivationFunction">How the key is derived from the password.</param>
/// <param name="KeyDerivationIterations">The derivation's iteration count.</param>
/// <param name="Scope">Whether only the passwords, or the whole document as well, are encrypted.</param>
public sealed record EncryptionProfile(
    string FormatVersion,
    BlockCipherEngines CipherEngine,
    BlockCipherModes CipherMode,
    KeyDerivationFunction KeyDerivationFunction,
    int KeyDerivationIterations,
    EncryptionScope Scope)
{
    /// <summary>The ConfVersion of format 2.9, which this build reads and still writes by default.</summary>
    public const string ConfVersion29 = "2.9";

    /// <summary>
    /// The ConfVersion of format 3.0 (ADR-0051): a random file key wrapped in key slots. This
    /// build reads it, and writes it for a file read as 3.0 or, when the format setting says so,
    /// for a new file.
    /// </summary>
    public const string ConfVersion30 = "3.0";

    /// <summary>
    /// A 3.0 file: AES-256-GCM under subkeys of a random file key. The iteration count is the
    /// password slot's, or 0 for an obfuscated slot, which derives nothing.
    /// </summary>
    public static EncryptionProfile ForConfVersion30(int keyDerivationIterations, EncryptionScope scope)
    {
        return new EncryptionProfile(
            ConfVersion30,
            BlockCipherEngines.AES,
            BlockCipherModes.GCM,
            KeyDerivationFunction.Pbkdf2HmacSha512,
            keyDerivationIterations,
            scope);
    }

    /// <summary>
    /// A 2.9 file: AES-GCM, with a PBKDF2-HMAC-SHA1 derivation per value at
    /// <paramref name="keyDerivationIterations"/>.
    /// </summary>
    public static EncryptionProfile ForConfVersion29(int keyDerivationIterations, EncryptionScope scope)
    {
        return new EncryptionProfile(
            ConfVersion29,
            BlockCipherEngines.AES,
            BlockCipherModes.GCM,
            KeyDerivationFunction.Pbkdf2HmacSha1,
            keyDerivationIterations,
            scope);
    }
}
