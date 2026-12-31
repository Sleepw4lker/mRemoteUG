using System.Diagnostics.CodeAnalysis;

using mRemoteUG.UI.Layout;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Layout;

[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001", Justification = "[TearDown] disposes the window after every test.")]
public class SessionPagesTests
{
    private Form _form = null!;
    private SessionPages _pages = null!;

    [SetUp]
    public void SetUp()
    {
        _pages = new SessionPages { Dock = DockStyle.Fill };
        _form = new Form { ClientSize = new Size(600, 400) };
        _form.Controls.Add(_pages);
        _form.Show();
    }

    [TearDown]
    public void TearDown() => _form.Dispose();

    [Test]
    public void OnlyTheSelectedPageShowsAndItFillsTheArea()
    {
        ConnectionTabPage[] tabs = AddTabs(3);
        _pages.SelectedTab = tabs[1];
        _form.ClientSize = new Size(700, 500);
        _pages.SelectedTab = tabs[2];

        Assert.Multiple(() =>
        {
            Assert.That(tabs.Where(tab => tab.Visible), Is.EqualTo(new[] { tabs[2] }));
            Assert.That(tabs[2].Bounds, Is.EqualTo(_pages.ClientRectangle));
        });
    }

    [Test]
    public void TheFirstTabIsSelectedByItselfAndALaterOneIsNot()
    {
        ConnectionTabPage[] tabs = AddTabs(2);

        Assert.That(_pages.SelectedTab, Is.SameAs(tabs[0]));
    }

    [TestCase(0, 1, TestName = "Closing the selected first Tab selects the one to its right")]
    [TestCase(1, 2, TestName = "Closing a selected middle Tab selects the one to its right")]
    [TestCase(2, 1, TestName = "Closing the selected last Tab selects the one to its left")]
    public void WhichTabIsSelectedNext(int closed, int next)
    {
        ConnectionTabPage[] tabs = AddTabs(3);
        _pages.SelectedTab = tabs[closed];

        _pages.Remove(tabs[closed]);

        Assert.Multiple(() =>
        {
            Assert.That(_pages.SelectedTab, Is.SameAs(tabs[next]));
            Assert.That(tabs[next].Visible, Is.True);
            Assert.That(tabs[closed].IsDisposed, Is.False, "Remove leaves disposing to its caller.");
        });
    }

    [Test]
    public void ClosingAnotherTabLeavesTheSelectionAloneAndSaysNothingAboutIt()
    {
        ConnectionTabPage[] tabs = AddTabs(3);
        int selections = 0;
        _pages.SelectedTabChanged += (_, _) => selections++;

        _pages.Remove(tabs[2]);

        Assert.That(_pages.SelectedTab, Is.SameAs(tabs[0]));
        Assert.That(selections, Is.Zero);
    }

    /// <summary>Without the event the main window would go on showing the closed connection.</summary>
    [Test]
    public void ClosingTheLastTabIsReportedAsASelectionOfNone()
    {
        ConnectionTabPage only = AddTabs(1)[0];
        ConnectionTabPage? reported = only;
        _pages.SelectedTabChanged += (_, _) => reported = _pages.SelectedTab;

        _pages.Remove(only);

        Assert.That(reported, Is.Null);
    }

    [Test]
    public void APageThatIsDisposedIsNoLongerATab()
    {
        ConnectionTabPage[] tabs = AddTabs(2);

        tabs[0].Dispose();

        Assert.That(_pages.Tabs, Is.EqualTo(new[] { tabs[1] }));
        Assert.That(_pages.SelectedTab, Is.SameAs(tabs[1]));
    }

    /// <summary>The control of a live Session sits in the page, so its window must stay (ADR-0005).</summary>
    [Test]
    public void MovingAndSelectingKeepEveryWindow()
    {
        ConnectionTabPage[] tabs = AddTabs(3);
        nint[] before = [.. tabs.Select(tab => tab.Handle)];

        _pages.MoveTab(tabs[0], 2);
        _pages.SelectedTab = tabs[1];
        _pages.MoveTab(tabs[1], 1);

        Assert.Multiple(() =>
        {
            Assert.That(_pages.Tabs, Is.EqualTo(new[] { tabs[2], tabs[1], tabs[0] }));
            Assert.That(_pages.SelectedTab, Is.SameAs(tabs[1]), "Moving a Tab changed the selection.");
            Assert.That(tabs.Select(tab => tab.Handle), Is.EqualTo(before));
        });
    }

    [TestCase(Keys.Control | Keys.Tab, 0, 1)]
    [TestCase(Keys.Control | Keys.Tab, 2, 0)]
    [TestCase(Keys.Control | Keys.Shift | Keys.Tab, 0, 2)]
    [TestCase(Keys.Control | Keys.PageDown, 1, 2)]
    [TestCase(Keys.Control | Keys.PageUp, 1, 0)]
    [TestCase(Keys.Tab, 1, 1)]
    [TestCase(Keys.PageDown, 1, 1)]
    public void TheKeysThatSwitchTabs(Keys keys, int from, int to)
    {
        ConnectionTabPage[] tabs = AddTabs(3);
        _pages.SelectedTab = tabs[from];

        bool taken = _pages.SelectByKey(keys);

        Assert.That((Array.IndexOf(tabs, _pages.SelectedTab), taken), Is.EqualTo((to, from != to)));
    }

    /// <summary>A handler may show a dialog, so it must not find the change half done.</summary>
    [Test]
    public void EveryEventFindsAVisibleSelectedPageAmongTheTabs()
    {
        var faults = new List<string>();
        void Check(object? sender, EventArgs e)
        {
            if (_pages.Tabs.Count > 0
                && (_pages.SelectedTab is not { Visible: true } selected || _pages.IndexOf(selected) < 0))
            {
                faults.Add($"{_pages.Tabs.Count} Tabs, selected {_pages.SelectedTab?.Title}");
            }
        }

        _pages.TabsChanged += Check;
        _pages.SelectedTabChanged += Check;

        ConnectionTabPage[] tabs = AddTabs(3);
        _pages.SelectedTab = tabs[2];
        _pages.MoveTab(tabs[2], 0);
        _pages.Remove(tabs[2]);

        Assert.That(faults, Is.Empty);
    }

    private ConnectionTabPage[] AddTabs(int count)
    {
        ConnectionTabPage[] tabs =
            [.. Enumerable.Range(0, count).Select(i => new ConnectionTabPage { Title = $"{i}" })];
        foreach (ConnectionTabPage tab in tabs)
        {
            _pages.Add(tab);
        }

        return tabs;
    }
}
