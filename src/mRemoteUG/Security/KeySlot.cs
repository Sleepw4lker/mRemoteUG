using System.Globalization;

namespace mRemoteUG.Security;

/// <summary>
/// One key slot of a 3.0 file: how the file key is wrapped, and the wrapped key (ADR-0051).
/// </summary>
/// <remarks>
/// The slot's parameters are the associated data of its wrap (<see cref="AssociatedData"/>), so a
/// changed parameter fails to unwrap rather than opening the file under different terms. Values
/// never carry slot data: a new slot or a new password changes no value's associated data.
/// </remarks>
/// <param name="Type">What wraps the file key.</param>
/// <param name="Kdf">The key derivation of a password or certificate+password slot; null otherwise.</param>
/// <param name="Iterations">The derivation's iteration count; 0 without a password.</param>
/// <param name="Salt">The derivation's salt; empty without a password.</param>
/// <param name="WrappedKey">The file key in the 3.0 envelope: 0x03, nonce, ciphertext, tag.</param>
public sealed record KeySlot(
    KeySlotType Type,
    KeyDerivationFunction? Kdf,
    int Iterations,
    byte[] Salt,
    byte[] WrappedKey)
{
    /// <summary>The certificate, its key method and secret; null unless the slot is a certificate slot.</summary>
    public CertificateSlotData? Certificate { get; init; }

    /// <summary>Whether opening the slot takes the file password.</summary>
    public bool NeedsPassword => Type is KeySlotType.Password or KeySlotType.CertificatePassword;

    /// <summary>Whether opening the slot takes a certificate's private key.</summary>
    public bool NeedsCertificate => Type is KeySlotType.Certificate or KeySlotType.CertificatePassword;

    /// <summary>
    /// The associated data of the wrap, with binary fields in base64 and
    /// <c>hash</c> the certificate's SHA-256 in lowercase hex:
    /// <list type="bullet">
    /// <item><c>mRemoteUG/3.0|key-slot|password|Kdf|iterations|salt</c></item>
    /// <item><c>mRemoteUG/3.0|key-slot|obfuscated</c></item>
    /// <item><c>mRemoteUG/3.0|key-slot|certificate|method|hash|exchange</c></item>
    /// <item><c>mRemoteUG/3.0|key-slot|certificate+password|method|hash|exchange|Kdf|iterations|salt</c></item>
    /// </list>
    /// </summary>
    /// <exception cref="InvalidOperationException">A certificate slot without its certificate data.</exception>
    public string AssociatedData()
    {
        string prefix = $"{ConfVersion30FileCryptography.Domain}|key-slot|{KeySlotTypes.NameOf(Type)}";
        if (NeedsCertificate)
        {
            CertificateSlotData certificate = Certificate
                ?? throw new InvalidOperationException("A certificate key slot has no certificate.");
            prefix = $"{prefix}|{CertificateKeyMethods.NameOf(certificate.Method)}|{certificate.CertificateHash}|" +
                     Convert.ToBase64String(certificate.KeyExchange);
        }

        return NeedsPassword
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{prefix}|{Kdf}|{Iterations}|{Convert.ToBase64String(Salt)}")
            : prefix;
    }
}
