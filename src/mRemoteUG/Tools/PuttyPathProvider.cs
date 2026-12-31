using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace mRemoteUG.Tools;

/// <summary>
/// Resolves the PuTTY executable used by <see cref="Connection.Protocol.PuttyBase"/>.
/// mRemoteUG no longer bundles PuTTYNG.exe, so PuTTY is supplied by the user: either
/// configured explicitly under Options > Advanced, or discovered next to
/// mRemoteUG.exe / on PATH so a drop-in install still works.
/// </summary>
public static class PuttyPathProvider
{
    private static readonly string[] s_probeNames = { "PuTTYNG.exe", "putty.exe" };

    /// <summary>The result of the last <see cref="Discover"/>, or null when not yet asked.</summary>
    /// <remarks>
    /// Discovery probes File.Exists for two executable names beside mRemoteUG.exe and in
    /// every PATH entry - on a thirty-entry PATH, sixty filesystem calls. It had no cache,
    /// and ResolvedPath is read on the startup path, whenever a PuTTY session is opened,
    /// and by IsUsable and GetUnusableReason from the options page.
    /// <para>
    /// Neither PATH nor an installed PuTTY changes under a running process in any way
    /// worth re-probing for, but installing PuTTY and then setting the path in Options is
    /// a real sequence - so that page calls <see cref="InvalidateDiscoveryCache"/>.
    /// </para>
    /// </remarks>
    private static string? s_discovered;

    /// <summary>Forget the discovered path, so the next read probes the disk again.</summary>
    public static void InvalidateDiscoveryCache() => s_discovered = null;

    /// <summary>The path configured by the user, trimmed; empty when unset.</summary>
    public static string ConfiguredPath => (Settings.Default.CustomPuttyPath ?? string.Empty).Trim();

    /// <summary>
    /// The executable to launch: the configured path if there is one, otherwise the
    /// first PuTTY found beside mRemoteUG.exe or on PATH. Empty when nothing is found.
    /// </summary>
    public static string ResolvedPath
    {
        get
        {
            string configured = ConfiguredPath;
            return configured.Length > 0 ? configured : Discover();
        }
    }

    public static bool IsUsable => SafeFileExists(ResolvedPath);

    /// <summary>
    /// A message explaining why PuTTY cannot be launched, or null when it can.
    /// </summary>
    public static string? GetUnusableReason()
    {
        return Check(FileVersionInfo.GetVersionInfo).UnusableReason;
    }

    /// <summary>
    /// The executable a connect would start, the build it is, and why it cannot be used, or a
    /// null reason when it can.
    /// </summary>
    /// <param name="readVersionInfo">
    /// Reads the executable's version resource: <see cref="FileVersionInfo.GetVersionInfo"/>,
    /// except in the tests that count the reads.
    /// </param>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal static PuttyCheck Check(Func<string, FileVersionInfo> readVersionInfo)
    {
        string path = ConfiguredPath;
        if (path.Length > 0)
        {
            if (!SafeFileExists(path))
            {
                return new PuttyCheck(path, PuttyTypeDetector.PuttyType.Unknown,
                    string.Format(CultureInfo.CurrentCulture, Language.strPuttyPathNotFound, path));
            }
        }
        else
        {
            path = Discover();
            if (path.Length == 0)
            {
                return new PuttyCheck(path, PuttyTypeDetector.PuttyType.Unknown, Language.strPuttyPathNotConfigured);
            }
        }

        // One read for the shim test, the build and its version (#386). Null only when the file
        // went between the existence check and here, which reads as an unrecognised build.
        FileVersionInfo? info = PuttyTypeDetector.ReadVersionInfo(path, readVersionInfo);
        if (info != null && IsLauncherShim(info))
        {
            return new PuttyCheck(path, PuttyTypeDetector.TypeOf(info),
                string.Format(CultureInfo.CurrentCulture, Language.strPuttyPathIsLauncherShim, path));
        }

        PuttyTypeDetector.PuttyType type =
            info == null ? PuttyTypeDetector.PuttyType.Unknown : PuttyTypeDetector.TypeOf(info);
        Version? version = info == null ? null : PuttyTypeDetector.VersionOf(info);
        return new PuttyCheck(path, type, GetUnsupportedBuildReason(path, type, version));
    }

    /// <summary>What <see cref="Check"/> found: the path, its build, and the refusal, if any.</summary>
    internal sealed record PuttyCheck(string Path, PuttyTypeDetector.PuttyType Type, string? UnusableReason);

    /// <summary>The first stock PuTTY that reads <c>-pwfile</c>.</summary>
    internal static Version MinimumPuttyVersion { get; } = new Version(0, 77);

    /// <summary>The first PuTTYNG tag whose source carries <c>-pwfile</c>.</summary>
    internal static Version MinimumPuttyNgVersion { get; } = new Version(0, 78);

    /// <summary>
    /// A message refusing a build that cannot take the SSH password from a file, or null for one
    /// that can.
    /// </summary>
    /// <remarks>
    /// The password reaches PuTTY only through <c>-pwfile</c> (#291): a command line can be read
    /// by every other process of the same user, by administrators and by security tooling.
    /// <c>-pwfile</c> arrived in PuTTY 0.77. PuTTYNG has it from its v0.78 tag on: that tag's
    /// cmdline.c carries upstream's <c>-pwfile</c> block, and later tags build upstream PuTTY with
    /// patches that leave the password options alone. KiTTY, Xming's PuTTY and anything not
    /// recognised number their versions their own way, and whether they read <c>-pwfile</c> is
    /// not known, so they are refused like a build too old or one whose version cannot be read.
    /// Refused for every connection, with or without a password, before anything is started,
    /// the way the launcher shim is.
    /// </remarks>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal static string? GetUnsupportedBuildReason(string path, PuttyTypeDetector.PuttyType type, Version? version)
    {
        (string name, Version minimum)? supported = type switch
        {
            PuttyTypeDetector.PuttyType.Putty => ("PuTTY", MinimumPuttyVersion),
            PuttyTypeDetector.PuttyType.PuttyNg => ("PuTTYNG", MinimumPuttyNgVersion),
            _ => null
        };

        if (supported is not { } build)
        {
            return string.Format(CultureInfo.CurrentCulture, Language.strPuttyBuildNotSupported, path,
                type switch
                {
                    PuttyTypeDetector.PuttyType.Kitty => "KiTTY",
                    PuttyTypeDetector.PuttyType.Xming => "Xming's PuTTY",
                    _ => "not recognised as PuTTY"
                },
                MinimumPuttyVersion.ToString(2), MinimumPuttyNgVersion.ToString(2));
        }

        if (version is not null && version >= build.minimum)
        {
            return null;
        }

        string found = version is null ? $"{build.name} with no readable version" : $"{build.name} {version}";
        return string.Format(CultureInfo.CurrentCulture, Language.strPuttyVersionTooOld, path, found,
            $"{build.name} {build.minimum.ToString(2)}");
    }

    /// <summary>
    /// True when <paramref name="path"/> is a Chocolatey ShimGen launcher rather than PuTTY: a
    /// small executable that starts the real binary in another process and exits.
    /// </summary>
    /// <remarks>
    /// Such a shim can never be hosted - the process this application starts exits at once and
    /// owns no window - and the PuTTY it started is out of reach once the connect has failed, so
    /// it stays open, logged in with the connection's credentials (#250). Refusing the shim before
    /// anything is started was chosen over killing the process tree afterwards: the shim's child
    /// outlives its parent, and Windows keeps no link to it that could be followed reliably.
    /// The shim is told apart by its version resource; reading the target path out of it would
    /// mean parsing a proprietary format, so the message says how to find the real binary
    /// instead (ADR-0023 leaves resolving the shim to a separate change).
    /// </remarks>
    public static bool IsLauncherShim(string path)
    {
        try
        {
            return IsLauncherShim(FileVersionInfo.GetVersionInfo(path));
        }
        catch (Exception)
        {
            // A path that cannot be read is reported by the existence check, not here.
            return false;
        }
    }

    private static bool IsLauncherShim(FileVersionInfo info)
    {
        return (info.FileDescription ?? string.Empty).Contains("Chocolatey Shim", StringComparison.Ordinal);
    }

    /// <summary>
    /// Directory holding the PuTTY executable, or null. Used to locate a portable
    /// PuTTY's putty.conf.
    /// </summary>
    /// <remarks>
    /// The path is checked for invalid characters explicitly rather than relying on
    /// Path.GetDirectoryName to reject it. On .NET Framework that method threw
    /// ArgumentException for a malformed path; modern .NET dropped character validation from
    /// the path APIs, so "C:\|not|a|path" now yields "C:\" rather than throwing. Without this
    /// check a malformed setting would silently resolve to a real directory.
    /// </remarks>
    public static string? ResolvedDirectory
    {
        get
        {
            string path = ResolvedPath;
            if (path.Length == 0)
            {
                return null;
            }

            if (IsMalformed(path))
            {
                return null;
            }

            try
            {
                string? directory = Path.GetDirectoryName(path);
                return string.IsNullOrEmpty(directory) ? null : directory;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }

    private static bool IsMalformed(string path)
    {
        return path.IndexOfAny(Path.GetInvalidPathChars()) >= 0
               || Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0;
    }

    private static string Discover()
    {
        return s_discovered ?? (s_discovered = Probe());
    }

    private static string Probe()
    {
        IEnumerable<string> searchRoots = new[] { App.Info.GeneralAppInfo.HomePath }
            .Concat(SplitPath())
            .Where(root => !string.IsNullOrEmpty(root));

        foreach (string root in searchRoots)
        {
            foreach (string name in s_probeNames)
            {
                string? candidate = CombineOrNull(root, name);
                if (candidate is null)
                {
                    continue;
                }

                if (SafeFileExists(candidate))
                {
                    return candidate;
                }
            }
        }

        return string.Empty;

        // A value, not an assignment inside the try: mutation testing removes statements, and a
        // removed assignment would leave the local unassigned and the method unmeasured (#390).
        static string? CombineOrNull(string root, string name)
        {
            try
            {
                return Path.Combine(root, name);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }

    private static IEnumerable<string> SplitPath()
    {
        string? path = Environment.GetEnvironmentVariable("PATH");
        return string.IsNullOrEmpty(path)
            ? Enumerable.Empty<string>()
            : path.Split(Path.PathSeparator);
    }

    private static bool SafeFileExists(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        try
        {
            return File.Exists(path);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
