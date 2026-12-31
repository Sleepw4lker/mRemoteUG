using System.Globalization;
using System.Text.RegularExpressions;

namespace mRemoteUG.Config.Serializers.Xml;

/// <summary>A connections file's format version, the root's ConfVersion, which is X.Y (ADR-0051).</summary>
/// <remarks>
/// Parsed strictly. It used to go through <c>Convert.ToDouble</c>, so "3.0.0" threw a
/// FormatException with no dialog and "2.10" read as 2.1. Anything that is not X.Y is not a
/// version this build knows, and the deserializer refuses it with the version dialog. A comma
/// stands for the point, as before: a file written where it is the decimal separator says "2,9".
/// </remarks>
internal readonly partial record struct ConfVersion(int Major, int Minor) : IComparable<ConfVersion>
{
    public static bool TryParse(string text, out ConfVersion version)
    {
        Match match = XDotY().Match(text);
        if (!match.Success)
        {
            version = default;
            return false;
        }

        version = new ConfVersion(
            int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
        return true;
    }

    /// <summary>A version this build writes, which is X.Y by construction.</summary>
    public static ConfVersion Parse(string text)
    {
        return TryParse(text, out ConfVersion version)
            ? version
            : throw new FormatException($"'{text}' is not a ConfVersion of the form X.Y.");
    }

    public int CompareTo(ConfVersion other)
    {
        return Major != other.Major ? Major.CompareTo(other.Major) : Minor.CompareTo(other.Minor);
    }

    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}");
    }

    /// <summary>One to four ASCII digits, a point or a comma, one ASCII digit, and nothing else.</summary>
    [GeneratedRegex(@"\A([0-9]{1,4})[.,]([0-9])\z", RegexOptions.CultureInvariant)]
    private static partial Regex XDotY();
}
