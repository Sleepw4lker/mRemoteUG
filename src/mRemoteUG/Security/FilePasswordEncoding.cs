using System.Text;

namespace mRemoteUG.Security;

/// <summary>How a 3.0 file password becomes the bytes its key is derived from (ADR-0051).</summary>
/// <remarks>
/// NFKC first, as SP 800-63B asks, so a password typed with a ligature or a combining accent
/// opens the file it set. Then UTF-8 with an encoder that throws rather than substituting: the
/// default encoder turns a lone surrogate into U+FFFD, and two different passwords would derive
/// the same key. The 2.9 path keeps its low-byte encoding (<see cref="KeyDerivation.Pkcs5S2KeyGenerator"/>).
/// </remarks>
public static class FilePasswordEncoding
{
    private static readonly UTF8Encoding s_strictUtf8 = new(false, true);

    /// <exception cref="ArgumentException">The password is not well-formed UTF-16.</exception>
    public static byte[] Encode(string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        // Normalize throws ArgumentException on a lone surrogate; GetBytes would throw
        // EncoderFallbackException, which is an ArgumentException as well.
        return s_strictUtf8.GetBytes(password.Normalize(NormalizationForm.FormKC));
    }
}
