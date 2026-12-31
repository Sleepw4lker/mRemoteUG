using System.Globalization;

namespace mRemoteUG.Security;

/// <summary>
/// The PBKDF2-HMAC-SHA512 iteration counts of a 3.0 password slot (ADR-0051). The 2.9 counts,
/// which are PBKDF2-HMAC-SHA1, are <see cref="KeyDerivation.KeyDerivationIterationLimits"/>.
/// </summary>
public static class ConfVersion30Iterations
{
    /// <summary>The count a new password slot gets by default.</summary>
    public const int Default = 210_000;

    /// <summary>
    /// The lowest count the setting allows, and the lowest a file is read with. ADR-0051 gives
    /// the setting's floor and the read ceiling but no read floor; the read floor is the setting's
    /// floor, so every count this build can write is read, and nothing weaker.
    /// </summary>
    public const int Minimum = 100_000;

    /// <summary>The highest count the setting allows.</summary>
    public const int OptionsMaximum = 2_000_000;

    /// <summary>
    /// The highest count a file is read with. A bound exists so that a hostile or damaged slot
    /// cannot stall the load in PBKDF2; at the measured 135 ms for 210,000, ten million is about
    /// six seconds.
    /// </summary>
    public const int ReadMaximum = 10_000_000;

    /// <summary>The count a password slot declares.</summary>
    /// <exception cref="InvalidDataException">
    /// Absent, not a whole number, or outside <see cref="Minimum"/> to <see cref="ReadMaximum"/>.
    /// </exception>
    internal static int ParseFromSlot(string? value)
    {
        if (value == null)
        {
            throw new InvalidDataException("The connections file has a password key slot without Iterations.");
        }

        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int iterations)
            || iterations < Minimum
            || iterations > ReadMaximum)
        {
            throw new InvalidDataException(
                $"The connections file has a password key slot with Iterations=\"{value}\", which is not a " +
                $"whole number from {Minimum.ToString(CultureInfo.InvariantCulture)} to " +
                $"{ReadMaximum.ToString(CultureInfo.InvariantCulture)}.");
        }

        return iterations;
    }

    /// <summary>
    /// The count a new slot is written with: the setting, kept inside the range the Options page
    /// will offer, because the setting is a plain user.config value that nothing else validates.
    /// </summary>
    internal static int ForWriting(int configured)
    {
        return Math.Clamp(configured, Minimum, OptionsMaximum);
    }
}
