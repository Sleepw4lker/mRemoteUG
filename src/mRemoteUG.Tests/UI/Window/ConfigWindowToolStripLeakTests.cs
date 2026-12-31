using System.Collections;
using System.Reflection;

using mRemoteUG.UI;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Window;

/// <summary>
/// Putting the Config window's buttons back on the property grid's toolbar creates no tool strips.
/// </summary>
/// <remarks>
/// <c>ConfigWindow</c> puts its six buttons on the property grid's toolbar on Load and again on
/// every system colour change. It used to do that by creating two <see cref="ToolStrip"/>
/// controls per call, a placeholder and a source to merge from, and disposing neither. Measured
/// before the fix: five colour changes left ten more live tool strips.
/// <para>
/// Counted through <c>ToolStripManager.ToolStrips</c>, the framework's own registry of every
/// tool strip constructed and not yet disposed. It is internal; if a future WinForms moves it,
/// the lookup fails here rather than the test passing on an empty count.
/// </para>
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ConfigWindowToolStripLeakTests
{
    private static int LiveToolStrips()
    {
        PropertyInfo registry = typeof(ToolStripManager).GetProperty(
            "ToolStrips", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("ToolStripManager.ToolStrips is gone");
        var strips = (IEnumerable)registry.GetValue(null)!;
        return strips.OfType<ToolStrip>().Count(s => !s.IsDisposed);
    }

    private static void RaiseSystemColorsChanged(Control control)
    {
        MethodInfo raise = typeof(Control).GetMethod(
            "OnSystemColorsChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        raise.Invoke(control, new object[] { EventArgs.Empty });
    }

    [Test]
    public void AColourChangeLeavesNoToolStripBehind()
    {
        using var window = new ConfigWindow();
        window.Show();
        ToolStrip strip = DpiScaling.ToolStripsOf(window).First(t => t.GetType().Name == "PropertyGridToolStrip");
        string[] before = strip.Items.Cast<ToolStripItem>().Select(i => i.Name + "|" + i.Text).ToArray();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        int baseline = LiveToolStrips();

        for (int i = 0; i < 5; i++)
        {
            RaiseSystemColorsChanged(window);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.Multiple(() =>
        {
            Assert.That(baseline, Is.Positive, "the registry lookup found no tool strips at all");
            Assert.That(LiveToolStrips() - baseline, Is.Zero,
                        "five colour changes left tool strips alive");
            Assert.That(strip.Items.Cast<ToolStripItem>().Select(i => i.Name + "|" + i.Text),
                        Is.EqualTo(before),
                        "the toolbar is not what it was before the colour changes");
        });
    }
}
