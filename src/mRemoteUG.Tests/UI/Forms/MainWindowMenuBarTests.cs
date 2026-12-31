using System.Configuration;

using mRemoteUG.UI.Forms;
using mRemoteUG.UI.Menu;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Forms;

/// <summary>
/// The main window without the Quick Connect toolbar (#502, ADR-0062): the menu bar is fixed at
/// the top, and everything else is below it.
/// </summary>
/// <remarks>
/// On the shared <see cref="FrmMain.Default"/>, which is never shown here.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class MainWindowMenuBarTests
{
    private static readonly string[] s_removedSettings =
    [
        "QuickyTBVisible", "QuickyTBLocation", "QuickyTBParentDock", "QuickConnectProtocol",
        "IdentifyQuickConnectTabs", "LockToolbars", "ResetToolbars",
    ];

    [Test]
    public void TheMenuBarSitsInTheTitleBarAtTheTopOfTheWindow()
    {
        FrmMain main = FrmMain.Default;

        Assert.Multiple(() =>
        {
            Assert.That(main.titleBar.Parent, Is.SameAs(main));
            Assert.That(main.titleBar.Dock, Is.EqualTo(DockStyle.Top));
            Assert.That(main.msMain.Parent, Is.SameAs(main.titleBar));
            Assert.That(main.msMain.GripStyle, Is.EqualTo(ToolStripGripStyle.Hidden),
                        "the menu bar cannot be moved, so it must not show a grip");
            Assert.That(main.MainMenuStrip, Is.SameAs(main.msMain));
        });
    }

    /// <summary>The window with the pages of the Tabs goes into this panel.</summary>
    [Test]
    public void ThePagesHaveAllTheRoomBelowTheTitleBar()
    {
        FrmMain main = FrmMain.Default;
        main.PerformLayout();
        Control host = main.pnlContent;

        Assert.Multiple(() =>
        {
            Assert.That(host.Parent, Is.SameAs(main));
            Assert.That(host.Top, Is.EqualTo(main.titleBar.Bottom));
            Assert.That(host.Bottom, Is.EqualTo(main.ClientSize.Height));
            Assert.That(host.Width, Is.EqualTo(main.ClientSize.Width));
        });
    }

    [Test]
    public void TheMenuOffersNoToolbarEntries()
    {
        AppMenu menu = FrmMain.Default.mainMenu;
        string?[] names = menu.DropDownItems.Cast<ToolStripItem>().Select(item => item.Name).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(names, Has.None.EqualTo("mMenViewQuickConnectToolbar"));
            Assert.That(names, Has.None.EqualTo("mMenViewLockToolbars"));
            Assert.That(names, Has.None.EqualTo("mMenViewConnections"));
            Assert.That(names, Has.None.EqualTo("mMenViewConfig"));
            Assert.That(names, Has.None.EqualTo("mMenViewResetLayout"));
            Assert.That(names, Has.Some.EqualTo("mMenViewFullscreen"));
        });
    }

    [Test]
    public void TheToolbarSettingsAreGone()
    {
        string[] settings = Settings.Default.Properties.Cast<SettingsProperty>().Select(p => p.Name).ToArray();

        Assert.That(settings.Intersect(s_removedSettings), Is.Empty);
    }
}
