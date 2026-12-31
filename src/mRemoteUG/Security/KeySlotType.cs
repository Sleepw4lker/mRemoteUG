namespace mRemoteUG.Security;

/// <summary>What a key slot of a 3.0 file wraps the file key with (ADR-0051).</summary>
/// <remarks>
/// The names a file writes are in <see cref="KeySlotTypes"/>. The certificate and ML-KEM slot
/// types are reserved by name there and refused, so they have no member here until a build
/// implements them (#327).
/// </remarks>
public enum KeySlotType
{
    /// <summary>A key derived from the file password: PBKDF2-HMAC-SHA512.</summary>
    Password,

    /// <summary>
    /// For a file without a password: a fixed key anyone can compute from the public source, so
    /// the file is only obfuscated. The loader knows from the type that it needs no prompt and no
    /// key derivation.
    /// </summary>
    Obfuscated,

    /// <summary>
    /// A secret only the private key of an X.509 certificate recovers: RSA-OAEP or ECDH
    /// (<see cref="CertificateKeySlots"/>, ADR-0056). The private key stays in the Windows
    /// certificate store, CNG or a smartcard.
    /// </summary>
    Certificate,

    /// <summary>
    /// Both the certificate's secret and the file password, combined through HKDF: opening needs
    /// the private key and the password (ADR-0056).
    /// </summary>
    CertificatePassword
}
