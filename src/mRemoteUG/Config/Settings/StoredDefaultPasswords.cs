namespace mRemoteUG.Config.Settings;

/// <summary>
/// Removes the passwords that earlier versions saved as defaults for new connections.
/// </summary>
/// <remarks>
/// <c>ConDefaultPassword</c> and <c>ConDefaultRDGatewayPassword</c> held them in user.config as
/// plain text (#316). Nothing reads them any more; the settings are kept only so this can
/// overwrite a stored value. Removing them would not: LocalFileSettingsProvider leaves an element
/// it no longer knows in the file, so the password would stay on disk.
/// </remarks>
internal static class StoredDefaultPasswords
{
    /// <summary>
    /// Empties both settings in memory. The caller saves when this returns <see langword="true"/>.
    /// </summary>
    /// <returns>Whether either setting held a value.</returns>
    internal static bool Clear(mRemoteUG.Settings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        bool held = !string.IsNullOrEmpty(settings.ConDefaultPassword)
                    || !string.IsNullOrEmpty(settings.ConDefaultRDGatewayPassword);
        if (!held)
        {
            return false;
        }

        settings.ConDefaultPassword = string.Empty;
        settings.ConDefaultRDGatewayPassword = string.Empty;
        return true;
    }
}
