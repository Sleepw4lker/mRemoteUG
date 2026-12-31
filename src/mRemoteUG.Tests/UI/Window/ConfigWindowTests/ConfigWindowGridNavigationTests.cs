using System.ComponentModel;

using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Window.ConfigWindowTests;

/// <summary>
/// Tab and Shift+Tab in the Config window's grid move to the next or previous property, wrapping
/// round at either end and skipping the category rows.
/// </summary>
/// <remarks>
/// The search is hand-written index arithmetic with two loops each way, the second one for the
/// wrap. The items here are stand-ins, laid out as the grid lists them: a category, then its
/// properties.
/// </remarks>
[TestFixture]
public class ConfigWindowGridNavigationTests
{
    private sealed class Item(string label, GridItemType type) : GridItem
    {
        public override GridItemCollection GridItems => GridItemCollection.Empty;

        public override GridItemType GridItemType { get; } = type;

        public override string? Label { get; } = label;

        public override GridItem? Parent => null;

        public override PropertyDescriptor? PropertyDescriptor => null;

        public override object? Value => null;

        public override bool Select() => false;

        public override string ToString() => Label ?? "";
    }

    private static readonly Item s_display = new("Display", GridItemType.Category);
    private static readonly Item s_name = new("Name", GridItemType.Property);
    private static readonly Item s_hostname = new("Hostname", GridItemType.Property);
    private static readonly Item s_protocol = new("Protocol", GridItemType.Category);
    private static readonly Item s_port = new("Port", GridItemType.Property);

    /// <summary>Display: Name, Hostname. Protocol: Port.</summary>
    private static List<GridItem> Grid() => [s_display, s_name, s_hostname, s_protocol, s_port];

    private static IEnumerable<TestCaseData> NextCases()
    {
        yield return new TestCaseData(s_name, s_hostname).SetName("Tab moves to the next property");
        yield return new TestCaseData(s_hostname, s_port).SetName("Tab skips the category in between");
        yield return new TestCaseData(s_port, s_name).SetName("Tab on the last property wraps round to the first");
        yield return new TestCaseData(s_display, s_name).SetName("Tab on a category moves to the property below it");
        yield return new TestCaseData(s_protocol, s_port).SetName("Tab on the last category moves to its property");
    }

    [TestCaseSource(nameof(NextCases))]
    public void TabMovesToTheNextProperty(GridItem from, GridItem expected)
    {
        Assert.That(ConfigWindow.FindNextGridItemProperty(Grid(), from), Is.SameAs(expected));
    }

    private static IEnumerable<TestCaseData> PreviousCases()
    {
        yield return new TestCaseData(s_hostname, s_name).SetName("Shift+Tab moves to the previous property");
        yield return new TestCaseData(s_port, s_hostname).SetName("Shift+Tab skips the category in between");
        yield return new TestCaseData(s_name, s_port)
            .SetName("Shift+Tab on the first property wraps round to the last");
        yield return new TestCaseData(s_protocol, s_hostname)
            .SetName("Shift+Tab on a category moves to the property above it");
        yield return new TestCaseData(s_display, s_port)
            .SetName("Shift+Tab on the first category wraps round to the last property");
    }

    [TestCaseSource(nameof(PreviousCases))]
    public void ShiftTabMovesToThePreviousProperty(GridItem from, GridItem expected)
    {
        Assert.That(ConfigWindow.FindPreviousGridItemProperty(Grid(), from), Is.SameAs(expected));
    }

    /// <summary>
    /// A category whose properties are all below it: Tab from the end has to come round past
    /// the category to reach the first property.
    /// </summary>
    [Test]
    public void TabWrapsPastALeadingCategory()
    {
        List<GridItem> grid = [s_display, s_name, s_protocol];

        Assert.Multiple(() =>
        {
            Assert.That(ConfigWindow.FindNextGridItemProperty(grid, s_protocol), Is.SameAs(s_name));
            Assert.That(ConfigWindow.FindPreviousGridItemProperty(grid, s_display), Is.SameAs(s_name));
        });
    }

    /// <summary>
    /// Sorted alphabetically, the grid has no category rows, so the first row is a property.
    /// </summary>
    [Test]
    public void WithoutCategoriesTheFirstRowIsReachedAndWrappedFrom()
    {
        List<GridItem> grid = [s_hostname, s_name, s_port];

        Assert.Multiple(() =>
        {
            Assert.That(ConfigWindow.FindPreviousGridItemProperty(grid, s_name), Is.SameAs(s_hostname));
            Assert.That(ConfigWindow.FindPreviousGridItemProperty(grid, s_hostname), Is.SameAs(s_port));
            Assert.That(ConfigWindow.FindNextGridItemProperty(grid, s_port), Is.SameAs(s_hostname));
            Assert.That(ConfigWindow.FindNextGridItemProperty(grid, s_hostname), Is.SameAs(s_name));
        });
    }

    /// <summary>
    /// With a single property, both keys stay on it rather than finding nothing.
    /// </summary>
    [Test]
    public void ASinglePropertyIsItsOwnNeighbour()
    {
        List<GridItem> grid = [s_display, s_name];

        Assert.Multiple(() =>
        {
            Assert.That(ConfigWindow.FindNextGridItemProperty(grid, s_name), Is.SameAs(s_name));
            Assert.That(ConfigWindow.FindPreviousGridItemProperty(grid, s_name), Is.SameAs(s_name));
        });
    }

    [Test]
    public void WithoutAPropertyThereIsNowhereToMove()
    {
        List<GridItem> categories = [s_display, s_protocol];

        Assert.Multiple(() =>
        {
            Assert.That(ConfigWindow.FindNextGridItemProperty(categories, s_display), Is.Null);
            Assert.That(ConfigWindow.FindPreviousGridItemProperty(categories, s_protocol), Is.Null);
            Assert.That(ConfigWindow.FindNextGridItemProperty([], s_name), Is.Null);
            Assert.That(ConfigWindow.FindPreviousGridItemProperty([], s_name), Is.Null);
        });
    }
}
