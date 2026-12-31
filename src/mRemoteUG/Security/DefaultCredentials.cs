using System.Security.Cryptography;
using System.Text;

using mRemoteUG.Security.SymmetricEncryption;

namespace mRemoteUG.Security;

/// <summary>
/// The password mRemoteUG falls back to when a Connection carries none of its own.
/// </summary>
/// <remarks>
/// It is held in user.config protected with Windows data protection (DPAPI) for the current
/// user, and this is the one place that knows so (#315). user.config belongs to one user on one
/// machine anyway, so DPAPI not travelling with the file costs nothing here. The connections
/// file is different and deliberately does not use DPAPI.
/// <para>
/// Earlier builds encrypted it with AES-GCM under <c>"mR3m"</c>, the fixed key in the public
/// source, so anyone who could read the profile could decrypt it. The stored value now starts
/// with <see cref="ProtectedPrefix"/>, which tells the two formats apart without trial
/// decryption. Startup converts an old value once (<see cref="ConvertLegacy"/>); the old reader
/// stays for at least two releases, as the format-3.0 decision does for readers.
/// </para>
/// <para>
/// Reading is allowed to fail: that returns empty - the connection then behaves as though no
/// default were set - rather than throwing while a session is being opened. Saving the page
/// once replaces it.
/// </para>
/// </remarks>
public static class DefaultCredentials
{
    /// <summary>Marks a value protected with DPAPI. Anything else non-empty is the old format.</summary>
    internal const string ProtectedPrefix = "dpapi1:";

    // The key every earlier build used: RootNodeInfo's default password. Kept as a literal so
    // the old reader does not depend on that class.
    private const string LegacyKey = "mR3m";

    // Fixed and application-specific, so another program running as the same user cannot
    // unprotect the value just by passing it to CryptUnprotectData without entropy.
    private static readonly byte[] s_entropy = Encoding.UTF8.GetBytes("mRemoteUG default credentials password");

    internal enum Conversion
    {
        /// <summary>Nothing stored, or already in the new format.</summary>
        None,
        /// <summary>An old value was decrypted and stored again with DPAPI.</summary>
        Converted,
        /// <summary>An old value could not be decrypted and was removed.</summary>
        Cleared,
    }

    public static string Password
    {
        get { return Read(Settings.Default); }
        set { Write(Settings.Default, value); }
    }

    internal static string Read(Settings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string stored = settings.DefaultPassword;
        if (string.IsNullOrEmpty(stored))
        {
            return "";
        }

        try
        {
            return IsProtected(stored) ? Unprotect(stored) : DecryptLegacy(stored);
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            // Another user's or machine's DPAPI blob, or an old value written by a build using
            // a different format. There is nothing to recover; see the remarks on the class.
            return "";
        }
    }

    internal static void Write(Settings settings, string password)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (string.IsNullOrEmpty(password))
        {
            settings.DefaultPassword = "";
            return;
        }

        byte[] plain = Encoding.UTF8.GetBytes(password);
        try
        {
            byte[] blob = ProtectedData.Protect(plain, s_entropy, DataProtectionScope.CurrentUser);
            settings.DefaultPassword = ProtectedPrefix + Convert.ToBase64String(blob);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>
    /// Rewrites an old <c>"mR3m"</c> value with DPAPI, or empties it if it does not decrypt.
    /// </summary>
    /// <remarks>
    /// Works in memory only; the caller saves unless this returns <see cref="Conversion.None"/>.
    /// A value already in the new format is left alone, even one that does not unprotect.
    /// </remarks>
    internal static Conversion ConvertLegacy(Settings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string stored = settings.DefaultPassword;
        if (string.IsNullOrEmpty(stored) || IsProtected(stored))
        {
            return Conversion.None;
        }

        string password;
        try
        {
            password = DecryptLegacy(stored);
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            settings.DefaultPassword = "";
            return Conversion.Cleared;
        }

        Write(settings, password);
        return Conversion.Converted;
    }

    // What a wrong key, another user's DPAPI blob or text that is not a stored value throws.
    // Anything else is a defect and is left to propagate.
    private static bool IsUnreadable(Exception ex)
    {
        return ex is EncryptionException or CryptographicException or FormatException or ArgumentException;
    }

    private static bool IsProtected(string stored)
    {
        return stored.StartsWith(ProtectedPrefix, StringComparison.Ordinal);
    }

    private static string Unprotect(string stored)
    {
        byte[] blob = Convert.FromBase64String(stored[ProtectedPrefix.Length..]);
        byte[] plain = ProtectedData.Unprotect(blob, s_entropy, DataProtectionScope.CurrentUser);
        try
        {
            return Encoding.UTF8.GetString(plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private static string DecryptLegacy(string stored)
    {
        return new AeadCryptographyProvider().Decrypt(stored, LegacyKey);
    }
}
