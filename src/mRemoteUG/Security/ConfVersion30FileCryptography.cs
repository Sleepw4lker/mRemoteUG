using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace mRemoteUG.Security;

/// <summary>
/// A 3.0 file (ADR-0051): a random 256-bit file key, wrapped by one key slot, with the values and
/// the document encrypted under HKDF subkeys of it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Keys.</b> Every subkey is HKDF-Expand with SHA-256 over the file key, with the info
/// <c>mRemoteUG/3.0|value</c> for the values, <c>mRemoteUG/3.0|document</c> for the document, and
/// <c>mRemoteUG/3.0|file-key-id</c> for the file-key id: its first 16 bytes in lowercase hex. The id
/// names the key without revealing it, is never written to the file, and is what the values'
/// associated data binds, so a value from a file with another key does not decrypt here.
/// </para>
/// <para>
/// <b>Envelope.</b> Values, the document and the slot's wrap share one envelope: 0x03, a 12-byte
/// random nonce, the AES-256-GCM ciphertext, and the 16-byte tag, in base64 where it is an
/// attribute. A value's associated data is <c>mRemoteUG/3.0|AES-256-GCM|file-key id|attribute
/// name</c>; the document's names <see cref="DocumentName"/> in the last place. The connection Id is
/// not bound, because the reader makes one up when it is missing. An empty value stays empty.
/// </para>
/// <para>
/// <b>Lifetime.</b> One object per open file, kept for the session, so that a save derives nothing
/// (<see cref="ForSave"/>). It holds the file key in memory as long as it lives; protecting it there
/// is #339. The keys that wrap the file key and the encoded password are zeroed after use
/// (ADR-0048).
/// </para>
/// </remarks>
public sealed class ConfVersion30FileCryptography : IConnectionsFileCryptography
{
    /// <summary>The first field of every associated-data string and HKDF info.</summary>
    public const string Domain = "mRemoteUG/3.0";

    /// <summary>The cipher as the associated data names it.</summary>
    public const string CipherName = "AES-256-GCM";

    /// <summary>The element that carries a fully encrypted document, and the name its associated data binds.</summary>
    public const string DocumentName = "EncryptedContent";

    internal const byte EnvelopeVersion = 0x03;
    internal const int SaltBytes = 16;
    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private const int FileKeyIdBytes = 16;

    /// <summary>
    /// The obfuscated slot's wrapping key: HKDF with SHA-256 over "mR3m", the default password
    /// of 2.9, with an empty salt and the info <c>mRemoteUG/3.0|obfuscated</c>. It is public by
    /// construction; the slot only spares the loader a prompt and a derivation.
    /// </summary>
    private static readonly byte[] s_obfuscatedSlotKey = HKDF.DeriveKey(
        HashAlgorithmName.SHA256,
        Encoding.ASCII.GetBytes("mR3m"),
        KeyBytes,
        [],
        Encoding.ASCII.GetBytes(Domain + "|obfuscated"));

    private readonly byte[] _fileKey;
    private readonly byte[] _valueKey;
    private readonly byte[] _documentKey;
    private readonly string? _password;
    private readonly IPasswordKeyDerivation _keyDerivation;
    private readonly Func<int, byte[]> _randomBytes;

    private ConfVersion30FileCryptography(
        byte[] fileKey,
        IReadOnlyList<KeySlot> slots,
        string? password,
        bool passwordKnown,
        EncryptionScope scope,
        IPasswordKeyDerivation keyDerivation,
        Func<int, byte[]> randomBytes)
    {
        if (slots.Count == 0)
        {
            throw new ArgumentException("A 3.0 file needs at least one key slot.", nameof(slots));
        }

        _fileKey = fileKey;
        _valueKey = Subkey(fileKey, "value", KeyBytes);
        _documentKey = Subkey(fileKey, "document", KeyBytes);
        FileKeyId = Convert.ToHexStringLower(Subkey(fileKey, "file-key-id", FileKeyIdBytes));
        Slots = slots;
        _password = password;
        PasswordKnown = passwordKnown;
        _keyDerivation = keyDerivation;
        _randomBytes = randomBytes;
        Profile = EncryptionProfile.ForConfVersion30(
            slots.FirstOrDefault(slot => slot.NeedsPassword)?.Iterations ?? 0, scope);
    }

    public EncryptionProfile Profile { get; }

    /// <summary>The first slot the file writes: the password or obfuscated slot, when it has one.</summary>
    public KeySlot Slot => Slots[0];

    /// <summary>Every slot that wraps this file's key, in the order the file writes them. Any one opens it.</summary>
    public IReadOnlyList<KeySlot> Slots { get; }

    /// <summary>
    /// Whether this object knows the file password, or that there is none. False for a file opened
    /// with a certificate slot that also has a slot needing a password: nobody typed it, and a save
    /// leaves those slots as they are.
    /// </summary>
    public bool PasswordKnown { get; }

    /// <summary>
    /// Whether the file has a password and this object knows it, as a certificate+password slot needs.
    /// </summary>
    public bool PasswordAvailable => PasswordKnown && _password != null;

    /// <summary>Whether the file has no password and no certificate, so that anyone can open it.</summary>
    public bool IsOnlyObfuscated => Slots.All(slot => slot.Type == KeySlotType.Obfuscated);

    /// <summary>The file-key id the values' associated data binds; see the remarks on the class.</summary>
    public string FileKeyId { get; }

    /// <summary>
    /// A new file: a new random file key, in a password slot or, without a password, an obfuscated one.
    /// </summary>
    /// <param name="password">The file password, or null for a file without one.</param>
    /// <param name="iterations">The password slot's PBKDF2 count; ignored for an obfuscated slot.</param>
    /// <param name="scope">Whether the document is encrypted as well as the values.</param>
    /// <exception cref="ArgumentException">The password is empty or not well-formed UTF-16.</exception>
    public static ConfVersion30FileCryptography Create(string? password, int iterations, EncryptionScope scope)
    {
        return Create(password, iterations, scope, Pbkdf2HmacSha512KeyDerivation.Instance,
                      RandomNumberGenerator.GetBytes);
    }

    /// <summary>
    /// Takes the derivation, so that a test can count it, and the source of the key, salt and
    /// nonces, so that a test can fix them and compare a saved file with a committed one.
    /// </summary>
    /// <remarks>
    /// Internal and test-only: a fixed nonce under a fixed key is exactly what GCM must never
    /// see, so nothing outside the tests may choose it.
    /// </remarks>
    internal static ConfVersion30FileCryptography Create(
        string? password,
        int iterations,
        EncryptionScope scope,
        IPasswordKeyDerivation keyDerivation,
        Func<int, byte[]> randomBytes)
    {
        ArgumentNullException.ThrowIfNull(keyDerivation);

        ArgumentNullException.ThrowIfNull(randomBytes);

        if (password != null)
        {
            ArgumentException.ThrowIfNullOrEmpty(password);

            ArgumentOutOfRangeException.ThrowIfLessThan(iterations, ConfVersion30Iterations.Minimum);

            ArgumentOutOfRangeException.ThrowIfGreaterThan(iterations, ConfVersion30Iterations.ReadMaximum);
        }

        byte[] fileKey = RandomBytes(randomBytes, KeyBytes);
        KeySlot slot = password == null
            ? WrapObfuscated(fileKey, randomBytes)
            : WrapWithPassword(fileKey, password, iterations, keyDerivation, randomBytes);
        return new ConfVersion30FileCryptography(fileKey, [slot], password, true, scope, keyDerivation, randomBytes);
    }

    /// <summary>An existing file, opened through <paramref name="slot"/>.</summary>
    /// <param name="slot">The slot as the file declares it.</param>
    /// <param name="password">The password for a password slot; ignored for an obfuscated one.</param>
    /// <param name="scope">What the file says is encrypted.</param>
    /// <exception cref="EncryptionException">
    /// The slot does not open: a wrong password, or a slot that was changed.
    /// </exception>
    public static ConfVersion30FileCryptography Open(KeySlot slot, string? password, EncryptionScope scope)
    {
        return Open(slot, password, scope, Pbkdf2HmacSha512KeyDerivation.Instance);
    }

    /// <summary>Takes the derivation, so that a test can count it.</summary>
    internal static ConfVersion30FileCryptography Open(
        KeySlot slot,
        string? password,
        EncryptionScope scope,
        IPasswordKeyDerivation keyDerivation)
    {
        ArgumentNullException.ThrowIfNull(slot);

        return Open([slot], slot, password, null, scope, keyDerivation);
    }

    /// <summary>
    /// An existing file with all its <paramref name="slots"/>, opened through
    /// <paramref name="opening"/>, one of them. A save writes every slot back.
    /// </summary>
    /// <param name="slots">Every slot the file declares, in its order.</param>
    /// <param name="opening">The slot that opens it.</param>
    /// <param name="password">The password, for a slot that needs one; ignored otherwise.</param>
    /// <param name="certificateSecret">
    /// The certificate's secret (<see cref="CertificateKeySlots.RecoverSecret"/>), for a slot that
    /// needs a certificate; ignored otherwise.
    /// </param>
    /// <param name="scope">What the file says is encrypted.</param>
    /// <param name="keyDerivation">The password derivation, so that a test can count it.</param>
    /// <exception cref="EncryptionException">The slot does not open with these secrets.</exception>
    internal static ConfVersion30FileCryptography Open(
        IReadOnlyList<KeySlot> slots,
        KeySlot opening,
        string? password,
        byte[]? certificateSecret,
        EncryptionScope scope,
        IPasswordKeyDerivation keyDerivation)
    {
        ArgumentNullException.ThrowIfNull(slots);

        ArgumentNullException.ThrowIfNull(opening);

        ArgumentNullException.ThrowIfNull(keyDerivation);

        if (!slots.Contains(opening))
        {
            throw new ArgumentException("The opening slot is not one of the file's slots.", nameof(opening));
        }

        byte[] fileKey = Unwrap(opening, password, certificateSecret, keyDerivation);

        // The password is known when the slot took it, or when no slot needs one.
        bool passwordKnown = opening.NeedsPassword || !slots.Any(slot => slot.NeedsPassword);
        string? keptPassword = opening.NeedsPassword ? password : null;
        return new ConfVersion30FileCryptography(
            fileKey, [.. slots], keptPassword, passwordKnown, scope, keyDerivation, RandomNumberGenerator.GetBytes);
    }

    /// <summary>The file key out of one slot.</summary>
    /// <exception cref="EncryptionException">The slot does not open with these secrets.</exception>
    private static byte[] Unwrap(
        KeySlot slot,
        string? password,
        byte[]? certificateSecret,
        IPasswordKeyDerivation keyDerivation)
    {
        byte[] wrappingKey = WrappingKeyFor(slot, password, certificateSecret, keyDerivation);
        byte[] fileKey;
        try
        {
            fileKey = OpenEnvelope(wrappingKey, slot.AssociatedData(), slot.WrappedKey);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrappingKey);
        }

        if (fileKey.Length != KeyBytes)
        {
            throw new EncryptionException($"The key slot holds a {fileKey.Length}-byte key, not a 32-byte one.");
        }

        return fileKey;
    }

    private static byte[] WrappingKeyFor(
        KeySlot slot,
        string? password,
        byte[]? certificateSecret,
        IPasswordKeyDerivation keyDerivation)
    {
        switch (slot.Type)
        {
            case KeySlotType.Obfuscated:
                return (byte[])s_obfuscatedSlotKey.Clone();
            case KeySlotType.Password:
                return PasswordSlotKey(slot, password, keyDerivation);
            case KeySlotType.Certificate:
            case KeySlotType.CertificatePassword:
                if (certificateSecret == null || certificateSecret.Length != CertificateKeySlots.SecretBytes)
                {
                    throw new EncryptionException("The key slot needs its certificate's secret and none was given.");
                }

                byte[]? passwordKey = slot.Type == KeySlotType.CertificatePassword
                    ? PasswordSlotKey(slot, password, keyDerivation)
                    : null;
                try
                {
                    return CertificateKeySlots.WrappingKey(slot.Type, certificateSecret, passwordKey);
                }
                finally
                {
                    if (passwordKey != null)
                    {
                        CryptographicOperations.ZeroMemory(passwordKey);
                    }
                }

            default:
                throw new EncryptionException($"The key slot type {slot.Type} is not supported.");
        }
    }

    /// <summary>
    /// What a save of this file writes with: this object while the password and the scope are
    /// unchanged, so a save derives nothing and the slot is written back as it was read.
    /// </summary>
    /// <remarks>
    /// The file keeps its own iteration count: the setting applies to a new slot only, so a file
    /// someone else wrote at a higher count is not weakened by a save here. A new password, or
    /// adding or removing one, gets a new file key in a new slot, not the old key re-wrapped
    /// (ADR-0052): whoever knew the old password, or read the key out of an obfuscated file, must
    /// not open the next save. That costs the one derivation the new slot needs anyway, and every
    /// value is written under the new key.
    /// </remarks>
    /// <param name="password">The file password now, or null for none.</param>
    /// <param name="iterations">The count for a new password slot.</param>
    /// <param name="scope">What the save encrypts.</param>
    /// <remarks>
    /// <para>
    /// With certificate slots (ADR-0056), a new password keeps the shape of the slot list under the
    /// new key: a certificate slot is wrapped again from its certificate's public key, so no token
    /// is needed; a certificate+password slot is wrapped again with the new password, or dropped
    /// when the password is removed; a file that had only certificates gains a password slot. No
    /// obfuscated slot is ever added beside a certificate slot: it would open the file for anyone.
    /// </para>
    /// <para>
    /// A file opened with a certificate does not know its password (<see cref="PasswordKnown"/>):
    /// a save without a password then changes nothing, and a new password is a change.
    /// </para>
    /// </remarks>
    public ConfVersion30FileCryptography ForSave(string? password, int iterations, EncryptionScope scope)
    {
        bool passwordUnchanged = PasswordKnown
            ? string.Equals(password, _password, StringComparison.Ordinal)
            : password == null;
        if (!passwordUnchanged)
        {
            if (Slots.All(slot => slot.Type is KeySlotType.Password or KeySlotType.Obfuscated))
            {
                return Create(password, iterations, scope, _keyDerivation, _randomBytes);
            }

            return Rekeyed(PlanForPassword(password, iterations), password, true, scope);
        }

        return scope == Profile.Scope
            ? this
            : new ConfVersion30FileCryptography(
                (byte[])_fileKey.Clone(), Slots, _password, PasswordKnown, scope, _keyDerivation, _randomBytes);
    }

    /// <summary>
    /// This file with one more slot, for <paramref name="certificate"/>: the same file key, as
    /// ADR-0052 says for an added slot, so nothing is re-encrypted. A file that was only obfuscated
    /// gets a new file key instead, and loses its obfuscated slot, because anyone could compute
    /// the old key.
    /// </summary>
    /// <remarks>
    /// The new slot is opened once through <paramref name="source"/> before it is returned, so a
    /// slot the private key cannot open is never written; Windows may ask for a smartcard's PIN
    /// here. An RSA key that refuses OAEP with SHA-256 gets OAEP with SHA-1; nothing else is tried.
    /// </remarks>
    /// <param name="certificate">The certificate, as <paramref name="source"/> lists it.</param>
    /// <param name="withPassword">Whether the slot needs the file password as well.</param>
    /// <param name="iterations">The PBKDF2 count of a certificate+password slot.</param>
    /// <param name="source">Where the private key is.</param>
    /// <exception cref="ArgumentException">
    /// The certificate cannot hold a slot (<see cref="CertificateKeySlots.MethodFor"/>).
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The file already has this slot, or a certificate+password slot was asked for and the
    /// password is not known.
    /// </exception>
    /// <exception cref="CryptographicException">The private key could not open the new slot.</exception>
    public ConfVersion30FileCryptography WithCertificateSlot(
        X509Certificate2 certificate,
        bool withPassword,
        int iterations,
        ICertificateSource source)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        ArgumentNullException.ThrowIfNull(source);

        KeySlotType type = withPassword ? KeySlotType.CertificatePassword : KeySlotType.Certificate;
        CertificateKeyMethod method = CertificateKeySlots.MethodFor(certificate)
            ?? throw new ArgumentException(
                "The certificate's key cannot hold a key slot: it needs an RSA key that allows key " +
                "encipherment, or a P-256 or P-384 key that allows key agreement.",
                nameof(certificate));
        if (withPassword && (!PasswordKnown || _password == null))
        {
            throw new InvalidOperationException(
                "A certificate+password slot needs the file password, and this file has none, or it was " +
                "opened without it.");
        }

        if (Slots.Any(slot => slot.Type == type
                              && string.Equals(slot.Certificate?.Thumbprint, certificate.Thumbprint,
                                               StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("The file already has this key slot for this certificate.");
        }

        byte[] fileKey = IsOnlyObfuscated ? RandomBytes(_randomBytes, KeyBytes) : (byte[])_fileKey.Clone();
        string? password = withPassword ? _password : null;
        KeySlot slot = WrapWithCertificate(fileKey, certificate, method, type, password, iterations);
        if (!SlotOpens(slot, fileKey, password, source))
        {
            if (method != CertificateKeyMethod.RsaOaepSha256)
            {
                throw new CryptographicException(
                    "The certificate's private key could not do ECDH with the new slot's ephemeral key.");
            }

            slot = WrapWithCertificate(
                fileKey, certificate, CertificateKeyMethod.RsaOaepSha1, type, password, iterations);
            if (!SlotOpens(slot, fileKey, password, source))
            {
                throw new CryptographicException(
                    "The certificate's private key decrypts neither RSA-OAEP with SHA-256 nor with SHA-1.");
            }
        }

        IReadOnlyList<KeySlot> slots = IsOnlyObfuscated ? [slot] : [.. Slots, slot];
        return new ConfVersion30FileCryptography(
            fileKey, slots, _password, PasswordKnown, Profile.Scope, _keyDerivation, _randomBytes);
    }

    /// <summary>
    /// This file without <paramref name="slot"/>, under a new file key, with every other slot
    /// wrapped again: whoever held the removed slot's secret and kept a copy of the file must not
    /// open the next save (the reasoning of ADR-0052). Each remaining slot keeps its own strength.
    /// </summary>
    /// <remarks>
    /// When no remaining slot needs the password, the file no longer has one, and the result does
    /// not hold it (#470): it is not <see cref="PasswordAvailable"/> for a certificate+password
    /// slot, and a save under that password again is a change that writes a password slot.
    /// <see cref="Connection.ConnectionsService.ChangeKeySlots"/> takes it off the root to match.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// It is the last slot, or a remaining slot needs the password and this file was opened without it.
    /// </exception>
    public ConfVersion30FileCryptography WithoutSlot(KeySlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);

        var remaining = Slots.Where(existing => !ReferenceEquals(existing, slot)).ToList();
        if (remaining.Count == Slots.Count)
        {
            throw new ArgumentException("The slot is not one of this file's slots.", nameof(slot));
        }

        if (remaining.Count == 0)
        {
            throw new InvalidOperationException("The last key slot cannot be removed: nothing could open the file.");
        }

        bool passwordNeeded = remaining.Any(other => other.NeedsPassword);
        if (passwordNeeded && (!PasswordKnown || _password == null))
        {
            throw new InvalidOperationException(
                "The file was opened with a certificate, so its password is not known, and the slots that " +
                "remain need it. Open the file with its password to remove a slot.");
        }

        var plan = remaining.Select(other => new SlotPlan(other.Type, other.Certificate, other.Iterations)).ToList();
        // Known either way: a slot that needs it was guarded above, and with none the file has none.
        return Rekeyed(plan, passwordNeeded ? _password : null, true, Profile.Scope);
    }

    /// <summary>
    /// What an export of this file writes with (ADR-0057): a new file key of the export's own, in
    /// the slots a save of this file under <paramref name="password"/> would have. Every certificate
    /// slot is wrapped again from its certificate's public key; every certificate+password slot,
    /// when <paramref name="password"/> is given, with it; a plain password slot is written only
    /// where this file has one, or has no slot that needs a password (#415). Without any of these,
    /// an obfuscated slot. No private key is used, so no token or PIN is needed.
    /// </summary>
    /// <remarks>
    /// A file protected only by certificate+password slots therefore exports without a password
    /// slot, so the export does not open with the password alone. A file opened with a certificate
    /// does not know its password (ADR-0056), so its password and certificate+password slots are
    /// left out unless a password has been set since; a save would write them with that password.
    /// </remarks>
    /// <param name="password">The password the export is under, or null for none.</param>
    /// <param name="iterations">The PBKDF2 count of the export's password and certificate+password slots.</param>
    /// <param name="scope">What the export encrypts.</param>
    public ConfVersion30FileCryptography ForExport(string? password, int iterations, EncryptionScope scope)
    {
        return Rekeyed(PlanForPassword(password, iterations), password, true, scope);
    }

    /// <summary>
    /// What each way into this file needs (ADR-0057): its slots as they were read, and the slots a
    /// save under <paramref name="password"/> would write, which has a password slot where a password
    /// has been set since. An obfuscated slot a save would fall back to is not counted: it is what
    /// the weaker-export guard looks for, not a way the user chose.
    /// </summary>
    /// <param name="password">The file password now, or null for none.</param>
    internal IReadOnlyList<KeySlotNeeds> WaysIn(string? password)
    {
        return Slots.Select(KeySlotNeeds.Of)
            .Concat(PlanForPassword(password, 0)
                        .Where(planned => planned.Type != KeySlotType.Obfuscated)
                        .Select(planned => KeySlotNeeds.Of(planned.Type, planned.Certificate)))
            .Distinct()
            .ToList();
    }

    /// <summary>What a new file key's slots are to be: the type, the certificate, the PBKDF2 count.</summary>
    private sealed record SlotPlan(KeySlotType Type, CertificateSlotData? Certificate, int Iterations);

    /// <summary>The slot list after a password change; see the remarks on <see cref="ForSave"/>.</summary>
    private List<SlotPlan> PlanForPassword(string? password, int iterations)
    {
        var plan = new List<SlotPlan>();
        foreach (KeySlot slot in Slots)
        {
            switch (slot.Type)
            {
                case KeySlotType.Password:
                case KeySlotType.Obfuscated:
                    if (password != null && !plan.Any(planned => planned.Type == KeySlotType.Password))
                    {
                        plan.Add(new SlotPlan(KeySlotType.Password, null, iterations));
                    }

                    break;
                case KeySlotType.Certificate:
                    plan.Add(new SlotPlan(slot.Type, slot.Certificate, 0));
                    break;
                case KeySlotType.CertificatePassword:
                    if (password != null)
                    {
                        plan.Add(new SlotPlan(slot.Type, slot.Certificate, iterations));
                    }

                    break;
            }
        }

        if (password != null && !plan.Any(planned => planned.Type is KeySlotType.Password
                                                          or KeySlotType.CertificatePassword))
        {
            plan.Insert(0, new SlotPlan(KeySlotType.Password, null, iterations));
        }

        if (plan.Count == 0)
        {
            plan.Add(new SlotPlan(KeySlotType.Obfuscated, null, 0));
        }

        return plan;
    }

    /// <summary>A new file key, wrapped in every planned slot. A certificate slot needs only the public key.</summary>
    private ConfVersion30FileCryptography Rekeyed(
        List<SlotPlan> plan,
        string? password,
        bool passwordKnown,
        EncryptionScope scope)
    {
        byte[] fileKey = RandomBytes(_randomBytes, KeyBytes);
        var slots = new List<KeySlot>();
        foreach (SlotPlan planned in plan)
        {
            switch (planned.Type)
            {
                case KeySlotType.Obfuscated:
                    slots.Add(WrapObfuscated(fileKey, _randomBytes));
                    break;
                case KeySlotType.Password:
                    slots.Add(WrapWithPassword(
                        fileKey, NeedPassword(password), planned.Iterations, _keyDerivation, _randomBytes));
                    break;
                default:
                    // Not null: a certificate slot always carries its certificate.
                    CertificateSlotData data = planned.Certificate!;
                    using (X509Certificate2 certificate = data.LoadCertificate())
                    {
                        slots.Add(WrapWithCertificate(
                            fileKey,
                            certificate,
                            data.Method,
                            planned.Type,
                            planned.Type == KeySlotType.CertificatePassword ? NeedPassword(password) : null,
                            planned.Iterations));
                    }

                    break;
            }
        }

        return new ConfVersion30FileCryptography(
            fileKey, slots, password, passwordKnown, scope, _keyDerivation, _randomBytes);
    }

    private static string NeedPassword(string? password)
    {
        return password ?? throw new InvalidOperationException("The slot needs a password and none is known.");
    }

    /// <summary>
    /// A certificate or certificate+password slot wrapping <paramref name="fileKey"/>, made from the
    /// certificate's public key alone.
    /// </summary>
    private KeySlot WrapWithCertificate(
        byte[] fileKey,
        X509Certificate2 certificate,
        CertificateKeyMethod method,
        KeySlotType type,
        string? password,
        int iterations)
    {
        (byte[] kept, byte[] secret) = CertificateKeySlots.CreateSecret(certificate, method, _randomBytes);
        byte[]? encodedPassword = null;
        byte[]? passwordKey = null;
        try
        {
            var data = new CertificateSlotData(certificate.RawData, method, kept);
            KeySlot slot;
            if (type == KeySlotType.CertificatePassword)
            {
                ArgumentOutOfRangeException.ThrowIfLessThan(iterations, ConfVersion30Iterations.Minimum);

                ArgumentOutOfRangeException.ThrowIfGreaterThan(iterations, ConfVersion30Iterations.ReadMaximum);

                byte[] salt = RandomBytes(_randomBytes, SaltBytes);
                encodedPassword = FilePasswordEncoding.Encode(NeedPassword(password));
                passwordKey = _keyDerivation.DeriveKey(encodedPassword, salt, iterations);
                slot = new KeySlot(type, KeyDerivationFunction.Pbkdf2HmacSha512, iterations, salt, [])
                {
                    Certificate = data
                };
            }
            else
            {
                slot = new KeySlot(type, null, 0, [], []) { Certificate = data };
            }

            byte[] wrappingKey = CertificateKeySlots.WrappingKey(type, secret, passwordKey);
            try
            {
                return slot with { WrappedKey = Seal(wrappingKey, slot.AssociatedData(), fileKey, _randomBytes) };
            }
            finally
            {
                CryptographicOperations.ZeroMemory(wrappingKey);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
            if (encodedPassword != null)
            {
                CryptographicOperations.ZeroMemory(encodedPassword);
            }

            if (passwordKey != null)
            {
                CryptographicOperations.ZeroMemory(passwordKey);
            }
        }
    }

    /// <summary>
    /// Whether the private key opens <paramref name="slot"/> and gives <paramref name="fileKey"/>.
    /// A missing certificate is not a "no": it propagates, so the user is told so.
    /// </summary>
    private bool SlotOpens(KeySlot slot, byte[] fileKey, string? password, ICertificateSource source)
    {
        byte[]? secret = null;
        try
        {
            // Not null: WrapWithCertificate always sets it.
            secret = CertificateKeySlots.RecoverSecret(slot.Certificate!, source);
            byte[] opened = Unwrap(slot, password, secret, _keyDerivation);
            bool same = CryptographicOperations.FixedTimeEquals(opened, fileKey);
            CryptographicOperations.ZeroMemory(opened);
            return same;
        }
        catch (Exception ex) when (ex is CryptographicException or EncryptionException)
        {
            return false;
        }
        finally
        {
            if (secret != null)
            {
                CryptographicOperations.ZeroMemory(secret);
            }
        }
    }

    /// <summary>
    /// This file at another strength: the same file key, re-wrapped in a new password slot with a
    /// new salt at <paramref name="iterations"/>. For a change the user makes in Options, which
    /// ADR-0051 re-wraps; a save does not call it, so a file keeps its own count otherwise.
    /// </summary>
    /// <remarks>
    /// The same key, not a new one as for a new password (ADR-0052): the password is the same, so
    /// nobody gains or loses access, and every value stays as it is. It costs the one derivation of
    /// the new slot. An obfuscated slot has no strength, and the same count changes nothing; both
    /// return this object.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The count is outside what a file is read with.</exception>
    public ConfVersion30FileCryptography WithIterations(int iterations)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, ConfVersion30Iterations.Minimum);

        ArgumentOutOfRangeException.ThrowIfGreaterThan(iterations, ConfVersion30Iterations.ReadMaximum);

        if (_password == null
            || !PasswordKnown
            || Slots.All(slot => slot.Type != KeySlotType.Password || slot.Iterations == iterations))
        {
            return this;
        }

        // Only the password slot: a certificate+password slot keeps the count it was made with.
        var slots = Slots.Select(slot => slot.Type == KeySlotType.Password
                ? WrapWithPassword(_fileKey, _password, iterations, _keyDerivation, _randomBytes)
                : slot)
            .ToList();
        return new ConfVersion30FileCryptography(
            (byte[])_fileKey.Clone(), slots, _password, true, Profile.Scope, _keyDerivation, _randomBytes);
    }

    public string EncryptValue(string attributeName, string plainText)
    {
        ArgumentNullException.ThrowIfNull(plainText);

        return plainText.Length == 0
            ? ""
            : Convert.ToBase64String(
                Seal(_valueKey, AssociatedData(attributeName), Encoding.UTF8.GetBytes(plainText), _randomBytes));
    }

    public string DecryptValue(string attributeName, string cipherText)
    {
        ArgumentNullException.ThrowIfNull(cipherText);

        return cipherText.Length == 0 ? "" : DecryptString(_valueKey, AssociatedData(attributeName), cipherText);
    }

    public string EncryptDocument(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        return Convert.ToBase64String(
            Seal(_documentKey, AssociatedData(DocumentName), Encoding.UTF8.GetBytes(content), _randomBytes));
    }

    public string DecryptDocument(string cipherText)
    {
        ArgumentNullException.ThrowIfNull(cipherText);

        return DecryptString(_documentKey, AssociatedData(DocumentName), cipherText);
    }

    /// <summary>
    /// The header MAC (ADR-0053): HMAC-SHA256 over <see cref="ConfVersion30Header.Canonicalize"/>,
    /// keyed with HKDF-Expand(SHA-256, file key, <c>mRemoteUG/3.0|header-mac</c>), in base64.
    /// </summary>
    internal string ComputeHeaderMac(
        IReadOnlyList<(string Name, string Value)> rootAttributes,
        IReadOnlyList<IReadOnlyList<(string Name, string Value)>> slots)
    {
        return Convert.ToBase64String(HeaderMac(rootAttributes, slots));
    }

    /// <summary>Whether <paramref name="declaredMac"/> is this header's MAC, compared in constant time.</summary>
    internal bool HeaderMacMatches(
        string declaredMac,
        IReadOnlyList<(string Name, string Value)> rootAttributes,
        IReadOnlyList<IReadOnlyList<(string Name, string Value)>> slots)
    {
        ArgumentNullException.ThrowIfNull(declaredMac);

        byte[] declared;
        try
        {
            declared = Convert.FromBase64String(declaredMac);
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(declared, HeaderMac(rootAttributes, slots));
    }

    private byte[] HeaderMac(
        IReadOnlyList<(string Name, string Value)> rootAttributes,
        IReadOnlyList<IReadOnlyList<(string Name, string Value)>> slots)
    {
        byte[] macKey = Subkey(_fileKey, "header-mac", KeyBytes);
        try
        {
            return HMACSHA256.HashData(macKey, ConfVersion30Header.Canonicalize(rootAttributes, slots));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(macKey);
        }
    }

    /// <summary>The obfuscated slot's wrapping key, for its known-answer test.</summary>
    internal static byte[] ObfuscatedSlotKey()
    {
        return (byte[])s_obfuscatedSlotKey.Clone();
    }

    private string AssociatedData(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return $"{Domain}|{CipherName}|{FileKeyId}|{name}";
    }

    private static byte[] Subkey(byte[] fileKey, string label, int length)
    {
        return HKDF.Expand(HashAlgorithmName.SHA256, fileKey, length, Encoding.ASCII.GetBytes($"{Domain}|{label}"));
    }

    private static KeySlot WrapObfuscated(byte[] fileKey, Func<int, byte[]> randomBytes)
    {
        var slot = new KeySlot(KeySlotType.Obfuscated, null, 0, [], []);
        return slot with { WrappedKey = Seal(s_obfuscatedSlotKey, slot.AssociatedData(), fileKey, randomBytes) };
    }

    private static KeySlot WrapWithPassword(
        byte[] fileKey,
        string password,
        int iterations,
        IPasswordKeyDerivation keyDerivation,
        Func<int, byte[]> randomBytes)
    {
        byte[] salt = RandomBytes(randomBytes, SaltBytes);
        var slot = new KeySlot(KeySlotType.Password, KeyDerivationFunction.Pbkdf2HmacSha512, iterations, salt, []);
        byte[] encodedPassword = FilePasswordEncoding.Encode(password);
        byte[] wrappingKey = keyDerivation.DeriveKey(encodedPassword, salt, iterations);
        try
        {
            return slot with { WrappedKey = Seal(wrappingKey, slot.AssociatedData(), fileKey, randomBytes) };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encodedPassword);
            CryptographicOperations.ZeroMemory(wrappingKey);
        }
    }

    private static byte[] PasswordSlotKey(KeySlot slot, string? password, IPasswordKeyDerivation keyDerivation)
    {
        if (slot.Kdf != KeyDerivationFunction.Pbkdf2HmacSha512)
        {
            throw new InvalidDataException(
                $"A password key slot declares Kdf '{slot.Kdf}', which format 3.0 does not use.");
        }

        if (string.IsNullOrEmpty(password))
        {
            throw new EncryptionException("The key slot needs a password and none was given.");
        }

        byte[] encodedPassword = Encode(password);
        try
        {
            return keyDerivation.DeriveKey(encodedPassword, slot.Salt, slot.Iterations);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encodedPassword);
        }

        // A value, not an assignment inside the try: mutation testing removes statements, and a
        // removed assignment would leave the local unassigned and the method unmeasured (#390).
        static byte[] Encode(string password)
        {
            try
            {
                return FilePasswordEncoding.Encode(password);
            }
            catch (ArgumentException ex)
            {
                // Not a password any file could have been saved with: answered like a wrong one.
                throw new EncryptionException("The password is not well-formed Unicode.", ex);
            }
        }
    }

    private static byte[] Seal(byte[] key, string associatedData, byte[] plainText, Func<int, byte[]> randomBytes)
    {
        byte[] nonce = RandomBytes(randomBytes, NonceBytes);
        byte[] envelope = new byte[1 + NonceBytes + plainText.Length + TagBytes];
        envelope[0] = EnvelopeVersion;
        nonce.CopyTo(envelope, 1);
        using var aesGcm = new AesGcm(key, TagBytes);
        aesGcm.Encrypt(
            nonce,
            plainText,
            envelope.AsSpan(1 + NonceBytes, plainText.Length),
            envelope.AsSpan(envelope.Length - TagBytes),
            Encoding.UTF8.GetBytes(associatedData));
        return envelope;
    }

    /// <exception cref="EncryptionException">Not a 3.0 envelope, or not authentic under this key.</exception>
    private static byte[] OpenEnvelope(byte[] key, string associatedData, byte[] envelope)
    {
        if (envelope.Length < 1 + NonceBytes + TagBytes)
        {
            throw new EncryptionException($"A {envelope.Length}-byte value is too short to be a 3.0 envelope.");
        }

        if (envelope[0] != EnvelopeVersion)
        {
            throw new EncryptionException($"The envelope's version byte is {envelope[0]}, not {EnvelopeVersion}.");
        }

        int cipherTextLength = envelope.Length - 1 - NonceBytes - TagBytes;
        byte[] plainText = new byte[cipherTextLength];
        using var aesGcm = new AesGcm(key, TagBytes);
        try
        {
            aesGcm.Decrypt(
                envelope.AsSpan(1, NonceBytes),
                envelope.AsSpan(1 + NonceBytes, cipherTextLength),
                envelope.AsSpan(envelope.Length - TagBytes),
                plainText,
                Encoding.UTF8.GetBytes(associatedData));
        }
        catch (AuthenticationTagMismatchException ex)
        {
            throw new EncryptionException("The value cannot be authenticated with this file's key.", ex);
        }

        return plainText;
    }

    private static string DecryptString(byte[] key, string associatedData, string cipherText)
    {
        byte[] envelope = FromBase64(cipherText);
        return Encoding.UTF8.GetString(OpenEnvelope(key, associatedData, envelope));

        // A value rather than an assignment inside the try, as in PasswordSlotKey (#390).
        static byte[] FromBase64(string cipherText)
        {
            try
            {
                return Convert.FromBase64String(cipherText);
            }
            catch (FormatException ex)
            {
                throw new EncryptionException("The value is not base64.", ex);
            }
        }
    }

    private static byte[] RandomBytes(Func<int, byte[]> randomBytes, int count)
    {
        byte[] bytes = randomBytes(count);
        return bytes.Length == count
            ? bytes
            : throw new InvalidOperationException($"Asked for {count} random bytes and got {bytes.Length}.");
    }
}
