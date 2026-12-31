using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using mRemoteUG.App.Info;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.TaskDialog;

namespace mRemoteUG.Config.Connections;

/// <summary>The Options setting for a 2.9 file when it is opened (ADR-0051, "Migration").</summary>
public enum ConnectionsFileUpgradePolicy
{
    /// <summary>Ask: Upgrade now, Later, or Never for this file. The default.</summary>
    Ask,

    /// <summary>Upgrade without asking.</summary>
    Automatically,

    /// <summary>Neither ask nor upgrade.</summary>
    Never,
}

/// <summary>The user's answer to the upgrade prompt.</summary>
public enum ConnectionsFileUpgradeAnswer
{
    UpgradeNow,
    Later,
    Never,
}

/// <summary>What to do with a 2.9 file that has just been opened.</summary>
public enum ConnectionsFileUpgradeDecision
{
    /// <summary>Leave it at 2.9 without asking.</summary>
    Keep,

    /// <summary>Ask the user.</summary>
    Ask,

    /// <summary>Upgrade it without asking.</summary>
    Upgrade,
}

/// <summary>
/// The upgrade of a 2.9 connections file to 3.0 (ADR-0051, "Migration"): who decides, and the
/// copy of the 2.9 file kept before it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Precedence</b>, from the most specific rule to the least: "Never for this file" keeps the
/// file at 2.9 whatever the policy says; otherwise the policy decides. The format setting plays no
/// part here: it applies only to new files.
/// </para>
/// <para>
/// <b>The copy</b> goes into a <see cref="CopyFolderName"/> subfolder next to the file, never
/// beside it under a fixed name: the rolling backup finds its files through the user's backup name
/// format, and a format of <c>{0}.{1}.bak</c> matches <c>confCons.xml.pre-3.0.bak</c>, so the
/// pruner would delete it. <see cref="DataProviders.FileBackupLookup"/> also leaves that folder
/// out by name, for a format that names a folder of its own.
/// </para>
/// </remarks>
public static class ConnectionsFileUpgrade
{
    /// <summary>The subfolder, next to the connections file, that holds the copies made before an upgrade.</summary>
    public const string CopyFolderName = "pre-3.0";

    /// <summary>
    /// Asks whether to upgrade the 2.9 file at the path given. Replaced by tests: the real
    /// prompt is a modal task dialog.
    /// </summary>
    internal static Func<string, ConnectionsFileUpgradeAnswer> AskToUpgrade = ShowUpgradePrompt;

    /// <summary>The policy a setting names; anything else, a hand-edited value included, is Ask.</summary>
    public static ConnectionsFileUpgradePolicy ParsePolicy(string? setting)
    {
        return Enum.TryParse(setting, ignoreCase: true, out ConnectionsFileUpgradePolicy policy)
               && Enum.IsDefined(policy)
               && !int.TryParse(setting, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            ? policy
            : ConnectionsFileUpgradePolicy.Ask;
    }

    /// <summary>What to do with the 2.9 file at <paramref name="path"/>; see the precedence on the class.</summary>
    /// <param name="path">The file.</param>
    /// <param name="policy">The policy in Options.</param>
    /// <param name="neverSetting">The "Never for this file" setting.</param>
    public static ConnectionsFileUpgradeDecision Decide(
        string path,
        ConnectionsFileUpgradePolicy policy,
        string? neverSetting)
    {
        if (IsNeverUpgraded(path, neverSetting))
        {
            return ConnectionsFileUpgradeDecision.Keep;
        }

        return policy switch
        {
            ConnectionsFileUpgradePolicy.Automatically => ConnectionsFileUpgradeDecision.Upgrade,
            ConnectionsFileUpgradePolicy.Never => ConnectionsFileUpgradeDecision.Keep,
            _ => ConnectionsFileUpgradeDecision.Ask,
        };
    }

    /// <summary>
    /// Whether "Never for this file" was answered for <paramref name="path"/>, under any spelling of it.
    /// </summary>
    public static bool IsNeverUpgraded(string path, string? neverSetting)
    {
        return RememberedFiles.Contains(neverSetting, path);
    }

    /// <summary>The "Never for this file" setting with <paramref name="path"/> added, once.</summary>
    public static string RememberNever(string path, string? neverSetting)
    {
        return RememberedFiles.Add(neverSetting, path);
    }

    /// <summary>The folder the copy of <paramref name="connectionsFile"/> goes into before an upgrade.</summary>
    public static string CopyFolder(string connectionsFile)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(connectionsFile))
                           ?? throw new ArgumentException(
                               $"'{connectionsFile}' has no folder.",
                               nameof(connectionsFile));
        return Path.Combine(directory, CopyFolderName);
    }

    /// <summary>
    /// Copies the file into <see cref="CopyFolder"/> under its own name, or, when an earlier
    /// upgrade has left a copy there, under its name with the time added, so no copy is ever
    /// overwritten.
    /// </summary>
    /// <returns>The path of the copy.</returns>
    /// <exception cref="IOException">The folder or the copy could not be written; nothing is upgraded then.</exception>
    public static string CopyBeforeUpgrade(string connectionsFile)
    {
        string folder = CopyFolder(connectionsFile);
        Directory.CreateDirectory(folder);
        string fileName = Path.GetFileName(connectionsFile);
        string copy = Path.Combine(folder, fileName);
        if (File.Exists(copy))
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture);
            copy = Path.Combine(
                folder,
                $"{Path.GetFileNameWithoutExtension(fileName)}.{stamp}{Path.GetExtension(fileName)}");
        }

        File.Copy(connectionsFile, copy, overwrite: false);
        return copy;
    }

    /// <summary>
    /// Whether <paramref name="file"/> lies in the copy folder of <paramref name="connectionsFile"/>.
    /// </summary>
    internal static bool IsInCopyFolder(string file, string connectionsFile)
    {
        string folder = CopyFolder(connectionsFile) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(file).StartsWith(folder, StringComparison.OrdinalIgnoreCase);
    }

    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    private static ConnectionsFileUpgradeAnswer ShowUpgradePrompt(string path)
    {
        string[] commandButtons =
        [
            Language.strUpgradeConnectionsFileNow,
            Language.strUpgradeConnectionsFileLater,
            Language.strUpgradeConnectionsFileNever,
        ];
        CTaskDialog.ShowTaskDialogBox(
            FrmMain.Default,
            GeneralAppInfo.ProductName,
            Language.strUpgradeConnectionsFileMainInstruction,
            string.Format(CultureInfo.CurrentCulture, Language.strUpgradeConnectionsFileContent, path, CopyFolderName),
            "",
            "",
            "",
            "",
            string.Join("|", commandButtons),
            ETaskDialogButtons.None,
            ESysIcons.Question,
            ESysIcons.Information);

        // Closing the dialog without a choice is Later: nothing changes, and the next open asks again.
        return CTaskDialog.CommandButtonResult switch
        {
            0 => ConnectionsFileUpgradeAnswer.UpgradeNow,
            2 => ConnectionsFileUpgradeAnswer.Never,
            _ => ConnectionsFileUpgradeAnswer.Later,
        };
    }
}
