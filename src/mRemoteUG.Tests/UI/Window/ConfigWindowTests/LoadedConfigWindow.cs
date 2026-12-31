using mRemoteUG.UI;
using mRemoteUG.UI.Controls.FilteredPropertyGrid;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Window.ConfigWindowTests;

/// <summary>
/// A Config window whose Load has run, without showing it: Load is what puts the view buttons
/// on the grid's toolbar, where a test finds them to click.
/// </summary>
internal sealed class LoadedConfigWindow : ConfigWindow
{
    public LoadedConfigWindow()
    {
        OnLoad(EventArgs.Empty);
    }

    /// <summary>The object the grid shows.</summary>
    public object? GridObject => Controls.OfType<FilteredPropertyGrid>().Single().SelectedObject;

    /// <summary>
    /// Clicks a view button with <c>PerformClick</c>, which, like a user's click, does nothing
    /// on a disabled button. A disabled one is an inconclusive test, not a failed one.
    /// </summary>
    public void ClickView(ConfigToolbarButtons button)
    {
        string name = button switch
        {
            ConfigToolbarButtons.Properties => "_btnShowProperties",
            ConfigToolbarButtons.Inheritance => "_btnShowInheritance",
            ConfigToolbarButtons.DefaultProperties => "_btnShowDefaultProperties",
            ConfigToolbarButtons.DefaultInheritance => "_btnShowDefaultInheritance",
            _ => throw new ArgumentOutOfRangeException(nameof(button))
        };
        ToolStripItem item = DpiScaling.ToolStripsOf(this)
                                       .SelectMany(strip => strip.Items.Cast<ToolStripItem>())
                                       .Single(i => i.Name == name);
        Assume.That(EnabledButtons.HasFlag(button), Is.True, $"{button} is disabled here.");
        item.PerformClick();
    }
}
