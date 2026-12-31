using mRemoteUG.UI.Window;

namespace mRemoteUG.Config.Settings;

/// <summary>Carries the splitter of the connections Tab to and from the user settings.</summary>
/// <remarks>
/// Kept apart from <see cref="SettingsLoader"/>, which runs before the Tab exists.
/// </remarks>
public static class ConnectionsTabSettings
{
    /// <summary>Records the position. Leaves <c>Settings.Default.Save()</c> to the caller.</summary>
    public static void Save(TreeTabPage tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        // 0 means there is no room to measure in, so what is stored stands.
        if (tab.TreeSharePermille is > 0 and int share)
        {
            mRemoteUG.Settings.Default.ConnectionsTabTreeSharePermille = share;
        }
    }

    /// <summary>
    /// Puts the splitter back where it was, or at its default when nothing usable is stored and when
    /// <c>--resetpanels</c> asks for it.
    /// </summary>
    public static void Restore(TreeTabPage tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        int share = mRemoteUG.Settings.Default.ConnectionsTabTreeSharePermille;
        tab.TreeSharePermille = share is <= 0 or >= 1000 || mRemoteUG.Settings.Default.ResetPanels
            ? TreeTabPage.DefaultTreeSharePermille
            : share;
    }
}
