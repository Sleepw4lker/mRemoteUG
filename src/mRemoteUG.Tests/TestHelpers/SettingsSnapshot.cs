using System.ComponentModel;
using System.Configuration;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Every value of <see cref="Settings.Default"/> as it was when this was made, put back by
/// <see cref="Dispose"/>; until then, every save is cancelled, so <c>user.config</c> is never
/// written. The harness of <c>OptionsFormSaveTests</c>, for fixtures that need no count of the
/// saves.
/// </summary>
internal sealed class SettingsSnapshot : IDisposable
{
    private readonly Dictionary<string, object?> _values;

    public SettingsSnapshot()
    {
        _values = Settings.Default.Properties.Cast<SettingsProperty>()
            .ToDictionary(property => property.Name, property => (object?)Settings.Default[property.Name]);
        Settings.Default.SettingsSaving += Cancel;
    }

    public void Dispose()
    {
        Settings.Default.SettingsSaving -= Cancel;

        foreach (KeyValuePair<string, object?> setting in _values)
        {
            if (!Equals(Settings.Default[setting.Key], setting.Value))
            {
                Settings.Default[setting.Key] = setting.Value;
            }
        }
    }

    private static void Cancel(object? sender, CancelEventArgs e)
    {
        e.Cancel = true;
    }
}
