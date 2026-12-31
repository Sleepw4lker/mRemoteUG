using System.ComponentModel;
using System.Reflection;

using mRemoteUG.App;
using mRemoteUG.Connection;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Forms;

/// <summary>
/// Every command of the main window is behind one "..." button (#503), and every shortcut still works.
/// </summary>
/// <remarks>
/// On the shared <see cref="FrmMain.Default"/>, which is never shown here. A shortcut is tried on a
/// probe item put beside the real one, because the real one would save, open a dialog or exit.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class MainMenuButtonTests
{
    private const int WM_KEYDOWN = 0x0100;

    /// <summary>Without modifiers, which are read from the real keyboard.</summary>
    private const Keys ProbeKey = Keys.F24;

    private static readonly string[] s_submenus = ["mMenConnectionFile"];

    private static FrmMain Main => FrmMain.Default;

    [Test]
    public void TheButtonIsTheOnlyItem()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Main.msMain.Items.Cast<ToolStripItem>(), Is.EqualTo(new[] { Main.mainMenu }));
            Assert.That(Main.mainMenu.AccessibilityObject.Name, Is.EqualTo(Language.strMainMenu),
                        "a screen reader would read out three dots");
        });
    }

    /// <summary>One list, as in a browser, with only one short list below it.</summary>
    [Test]
    public void TheCommandsAreInOneList()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Main.mainMenu.DropDownItems.OfType<ToolStripMenuItem>()
                            .Where(item => item.HasDropDownItems).Select(item => item.Name),
                        Is.EqualTo(s_submenus));
            Assert.That(ItemsBelow(Main.mainMenu).Select(item => item.Name), Is.Unique);
            Assert.That(ItemsBelow(Main.mainMenu).Select(item => item.Text), Has.None.Null.And.None.Empty);
        });
    }

    /// <summary>
    /// Every drop-down that holds an item with a shortcut passes a key press in the main window on
    /// to its items while the menu is closed.
    /// </summary>
    [Test]
    public void AShortcutRunsItsItemWhileTheMenuIsClosed()
    {
        ToolStripMenuItem[] withShortcut = ItemsBelow(Main.mainMenu)
            .Where(item => item.ShortcutKeys != Keys.None)
            .ToArray();
        Assume.That(withShortcut, Is.Not.Empty);

        Assert.Multiple(() =>
        {
            foreach (ToolStripMenuItem item in withShortcut)
            {
                Assert.That(ToolStripManager.IsShortcutDefined(item.ShortcutKeys), Is.True, item.Name);
                Assert.That(ClicksOfAProbeBeside(item), Is.EqualTo(1), $"a shortcut beside {item.Name}");
            }
        });
    }

    [Test]
    public void TheShortcutsAreTheOnesPeopleKnow()
    {
        var shortcuts = ItemsBelow(Main.mainMenu)
            .Where(item => item.ShortcutKeys != Keys.None)
            .ToDictionary(item => item.Name!, item => item.ShortcutKeys);

        Assert.That(shortcuts, Is.EquivalentTo(new Dictionary<string, Keys>
        {
            ["mMenFileNewConnection"] = Keys.Control | Keys.N,
            ["mMenFileNewFolder"] = Keys.Control | Keys.Shift | Keys.N,
            ["mMenFileLoad"] = Keys.Control | Keys.O,
            ["mMenFileSave"] = Keys.Control | Keys.S,
            ["mMenFileSaveAs"] = Keys.Control | Keys.Shift | Keys.S,
            ["mMenViewFullscreen"] = Keys.F11,
            ["mMenFileExit"] = Keys.Alt | Keys.F4,
        }));
    }

    /// <summary>
    /// Ctrl+Alt+C is in no menu, and still puts the keyboard into the tree; Ctrl+Alt+E went with
    /// the notifications panel (#517).
    /// </summary>
    /// <remarks>
    /// Goes through the window's own shortcut handling, where a key press in any of its controls
    /// ends up. The shared main window is never loaded, so a window with the connections Tab stands in.
    /// </remarks>
    [Test]
    public void CtrlAltCStillGoesToTheTree()
    {
        Func<ConnectionWindow?> saved = Main.ActiveConnectionWindow;
        using var window = new ConnectionWindow();
        TreeTabPage treeTab = window.Pages.AddTreeTab(new BaseWindow(), new BaseWindow());
        window.Show();
        ConnectionTabPage session = window.AddConnectionTab(new ConnectionInfo { Name = "session" })!;
        Main.ActiveConnectionWindow = () => window;
        try
        {
            bool otherKeyHandled = PressShortcut(Keys.Control | Keys.Alt | Keys.E);
            MainTabPage? afterTheOtherKey = window.Pages.SelectedPage;

            bool handled = PressShortcut(Keys.Control | Keys.Alt | Keys.C);

            Assert.Multiple(() =>
            {
                Assert.That(otherKeyHandled, Is.False, "Ctrl+Alt+E still does something.");
                Assert.That(afterTheOtherKey, Is.SameAs(session));
                Assert.That(handled, Is.True, "Ctrl+Alt+C is passed on.");
                Assert.That(window.Pages.SelectedPage, Is.SameAs(treeTab));
            });
        }
        finally
        {
            Main.ActiveConnectionWindow = saved;
        }
    }

    [Test]
    public void OpenLogFileOpensTheCurrentLogFile()
    {
        LogFileOpener saved = Main.mainMenu.LogFile;
        var opened = new List<string>();
        Main.mainMenu.LogFile = new LogFileOpener { StartFile = opened.Add, ShowMessage = opened.Add };
        try
        {
            Logger.Instance.Log.Info("Something, so that there is a log file.", DateTime.Now);
            Main.mainMenu.DropDownItems["mMenToolsOpenLogFile"]!.PerformClick();

            Assert.That(opened, Is.EqualTo(new[] { Logger.Instance.LogPath }));
        }
        finally
        {
            Main.mainMenu.LogFile = saved;
        }
    }

    /// <summary>Alt and F10 go to the main menu strip and its first item that can be selected.</summary>
    [Test]
    public void TheMenuKeyReachesTheButton()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Main.MainMenuStrip, Is.SameAs(Main.msMain));
            Assert.That(Main.msMain.GetNextItem(null, ArrowDirection.Right), Is.SameAs(Main.mainMenu));
        });
    }

    /// <summary>Alt+F, or Alt and then F, opens the menu with its first command selected.</summary>
    /// <remarks>
    /// Goes through the window's own mnemonic handling with the button selected, which is where a
    /// press of Alt leaves it. Alt held down is read from the real keyboard, so that is not tried.
    /// </remarks>
    [Test]
    public void TheLetterFOpensTheMenu()
    {
        int opened = 0;
        CancelEventHandler note = (_, _) => opened++;

        // The main window sets the tree when it loads, and shows it, which it does not do here.
        ConnectionTreeWindow savedTreeWindow = Main.mainMenu.TreeWindow;
        Func<bool> savedTreeIsShowing = Main.mainMenu.TreeIsShowing;
        using var treeWindow = new ConnectionTreeWindow();
        Main.mainMenu.TreeWindow = treeWindow;
        Main.mainMenu.TreeIsShowing = () => true;
        Main.mainMenu.DropDown.Opening += note;
        try
        {
            Assert.That(PressLetter('f'), Is.False, "The letter opened the menu although no menu key came before it.");
            Main.mainMenu.Select();
            Assume.That(Main.mainMenu.Selected, Is.True);
            Assert.That(PressLetter('q'), Is.False);
            Assert.That(opened, Is.Zero);

            Assert.That(PressLetter('f'), Is.True);

            Assert.That(opened, Is.EqualTo(1));
            Assert.That(Main.mainMenu.DropDownItems.Cast<ToolStripItem>().Single(item => item.Selected).Name,
                        Is.EqualTo("mMenFileNewConnection"));
        }
        finally
        {
            Main.mainMenu.DropDown.Opening -= note;
            Main.mainMenu.HideDropDown();
            // Takes the selection off the button, which the next test starts without.
            Main.mainMenu.Enabled = false;
            Main.mainMenu.Enabled = true;
            Main.mainMenu.TreeWindow = savedTreeWindow;
            Main.mainMenu.TreeIsShowing = savedTreeIsShowing;
        }
    }

    private static bool PressShortcut(Keys keys) =>
        (bool)typeof(FrmMain).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(Main, [Message.Create(Main.Handle, WM_KEYDOWN, (nint)(keys & Keys.KeyCode), 0), keys])!;

    private static bool PressLetter(char letter) =>
        (bool)typeof(FrmMain).GetMethod("ProcessMnemonic", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(Main, [letter])!;

    private static int ClicksOfAProbeBeside(ToolStripMenuItem item)
    {
        int clicks = 0;
        using var probe = new ToolStripMenuItem("probe") { ShortcutKeys = ProbeKey };
        probe.Click += (_, _) => clicks++;
        ToolStrip owner = item.Owner ?? throw new AssertionException($"{item.Name} is on no menu.");
        owner.Items.Add(probe);
        try
        {
            var message = Message.Create(Main.msMain.Handle, WM_KEYDOWN, (nint)ProbeKey, 0);
            Main.PreProcessMessage(ref message);
        }
        finally
        {
            owner.Items.Remove(probe);
        }

        return clicks;
    }

    private static IEnumerable<ToolStripMenuItem> ItemsBelow(ToolStripDropDownItem owner) =>
        owner.DropDownItems.OfType<ToolStripMenuItem>().SelectMany(item => ItemsBelow(item).Prepend(item));
}
