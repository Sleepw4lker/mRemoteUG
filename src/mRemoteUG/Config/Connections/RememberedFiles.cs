namespace mRemoteUG.Config.Connections;

/// <summary>
/// A list of files kept in one user setting: full paths, compared without case, so that any
/// spelling of a path finds its file.
/// </summary>
internal static class RememberedFiles
{
    /// <summary>Separates the paths; no Windows path contains it.</summary>
    private const char Separator = '|';

    /// <summary>Whether <paramref name="setting"/> names the file at <paramref name="path"/>.</summary>
    public static bool Contains(string? setting, string path)
    {
        return Paths(setting).Contains(Path.GetFullPath(path), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// <paramref name="setting"/> with <paramref name="path"/> added, once. Of more than
    /// <paramref name="most"/> files the ones added first are dropped.
    /// </summary>
    public static string Add(string? setting, string path, int most = int.MaxValue)
    {
        string[] paths = Paths(setting);
        return Contains(setting, path)
            ? string.Join(Separator, paths)
            : string.Join(Separator, paths.Append(Path.GetFullPath(path)).TakeLast(most));
    }

    /// <summary><paramref name="setting"/> without the file at <paramref name="path"/>.</summary>
    public static string Remove(string? setting, string path)
    {
        string fullPath = Path.GetFullPath(path);
        return string.Join(
            Separator,
            Paths(setting).Where(file => !string.Equals(file, fullPath, StringComparison.OrdinalIgnoreCase)));
    }

    private static string[] Paths(string? setting)
    {
        return (setting ?? "").Split(
            Separator,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
