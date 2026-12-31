using System.Diagnostics;

namespace mRemoteUG.Tools;

public class PuttyTypeDetector
{
    public static PuttyType GetPuttyType(string? filename)
    {
        return GetPuttyType(filename, FileVersionInfo.GetVersionInfo);
    }

    /// <param name="filename">The executable; a file that is not there is <see cref="PuttyType.Unknown"/>.</param>
    /// <param name="readVersionInfo">
    /// Reads the version resource, once: <see cref="FileVersionInfo.GetVersionInfo"/>, except in
    /// the tests that count the reads.
    /// </param>
    internal static PuttyType GetPuttyType(string? filename, Func<string, FileVersionInfo> readVersionInfo)
    {
        FileVersionInfo? info = ReadVersionInfo(filename, readVersionInfo);
        return info == null ? PuttyType.Unknown : TypeOf(info);
    }

    /// <summary>
    /// The version resource of <paramref name="filename"/>, or null when there is no such file.
    /// </summary>
    /// <remarks>
    /// One read per question asked: each type check used to read the resource again, six reads
    /// for stock PuTTY, and the version one more (#386).
    /// </remarks>
    internal static FileVersionInfo? ReadVersionInfo(string? filename, Func<string, FileVersionInfo> readVersionInfo)
    {
        ArgumentNullException.ThrowIfNull(readVersionInfo);
        return string.IsNullOrEmpty(filename) || !File.Exists(filename) ? null : readVersionInfo(filename);
    }

    // A version string the executable does not carry reads as "does not say so". PuTTYNG is
    // checked first and plain PuTTY last: every one of these builds has "PuTTY" in its
    // InternalName.
    internal static PuttyType TypeOf(FileVersionInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (info.InternalName?.Contains("PuTTYNG") == true)
        {
            return PuttyType.PuttyNg;
        }

        if (info.InternalName?.Contains("PuTTY") != true)
        {
            return PuttyType.Unknown;
        }

        if (info.Comments?.Contains("KiTTY") == true)
        {
            return PuttyType.Kitty;
        }

        return info.ProductVersion?.Contains("Xming") == true ? PuttyType.Xming : PuttyType.Putty;
    }

    /// <summary>
    /// The numeric file version PuTTY's resources carry (0.85 for PuTTY 0.85), or null when the
    /// file is not there or carries none.
    /// </summary>
    /// <remarks>
    /// The numeric fields, not the version strings: stock PuTTY 0.85 says "Release 0.85 (with
    /// embedded help)" in FileVersion, and the numbers 0, 85, 0, 0. A development snapshot may
    /// carry no release number at all, which reads as unknown rather than as new.
    /// </remarks>
    public static Version? GetPuttyVersion(string? filename)
    {
        FileVersionInfo? info = ReadVersionInfo(filename, FileVersionInfo.GetVersionInfo);
        return info == null ? null : VersionOf(info);
    }

    /// <inheritdoc cref="GetPuttyVersion(string?)"/>
    internal static Version? VersionOf(FileVersionInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var version = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
        return version == new Version(0, 0, 0, 0) ? null : version;
    }

    public enum PuttyType
    {
        Unknown = 0,
        Putty,
        PuttyNg,
        Kitty,
        Xming
    }
}
