using System.Runtime.InteropServices;

using mRemoteUG.App;
using mRemoteUG.Tools;
using mRemoteUG.UI.Menu;

using NUnit.Framework;

namespace mRemoteUG.Tests.Tools;

/// <summary>
/// <see cref="SystemMenu"/> holds the window's system menu as a borrowed handle: the window owns the
/// menu and destroys it itself, so nothing here may release it.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class SystemMenuTests
{
    [Test]
    public void HeldHandleIsAValidMenuAndStaysOneAfterTheOwnerIsDropped()
    {
        using var form = new Form { ShowInTaskbar = false };
        IntPtr formMenu = NativeMethods.GetSystemMenu(form.Handle, false);
        var menu = new SystemMenu(form.Handle);
        var screens = new ScreenSelectionSystemMenu(form);
        screens.BuildScreenList();
        screens = null;
        GC.Collect();
        GC.WaitForPendingFinalizers();

        Assert.Multiple(() =>
        {
            Assert.That(NativeMethods.IsMenu(menu.SystemMenuHandle), Is.True, "SystemMenu holds no valid menu.");
            Assert.That(menu.SystemMenuHandle, Is.EqualTo(formMenu));
            Assert.That(NativeMethods.IsMenu(formMenu), Is.True, "The form's system menu was destroyed.");
        });
    }

    [Test]
    public void SendToPopupIsInTheSystemMenuExactlyOnceAfterBuildResetBuild()
    {
        using var form = new Form { ShowInTaskbar = false };
        var screens = new ScreenSelectionSystemMenu(form);

        screens.BuildScreenList();
        screens.OnDisplayChanged(null, EventArgs.Empty);
        IntPtr current = NativeMethods.GetSystemMenu(form.Handle, false);

        Assert.Multiple(() =>
        {
            Assert.That(CountPopups(current, Language.strSendTo), Is.EqualTo(1),
                "The Send to popup is not in the system menu exactly once.");
            Assert.That(NativeMethods.IsMenu(current), Is.True);
        });
    }

    [Test]
    public void ResetKeepsAValidHandleToTheRestoredMenu()
    {
        using var form = new Form { ShowInTaskbar = false };
        var menu = new SystemMenu(form.Handle);

        menu.Reset();

        Assert.That(NativeMethods.IsMenu(menu.SystemMenuHandle), Is.True,
            "Reset left SystemMenu without a valid menu handle.");
    }

    [Test]
    public void SendToOffersOneEntryPerScreen()
    {
        using var form = new Form { ShowInTaskbar = false };
        var screens = new ScreenSelectionSystemMenu(form);

        screens.BuildScreenList();
        IntPtr sendTo = FindPopup(NativeMethods.GetSystemMenu(form.Handle, false), Language.strSendTo);

        Assert.Multiple(() =>
        {
            Assert.That(sendTo, Is.Not.EqualTo(IntPtr.Zero), "There is no Send to popup.");
            Assert.That(GetMenuItemCount(sendTo), Is.EqualTo(Screen.AllScreens.Length));
        });
    }

    /// <summary>
    /// Choosing an entry of Send to sends the command ID the entry was built with; that ID has to
    /// lead back to the screen the entry is named after.
    /// </summary>
    [Test]
    public void EachSendToEntryLeadsToItsScreen()
    {
        using var form = new Form { ShowInTaskbar = false };
        var screens = new ScreenSelectionSystemMenu(form);

        screens.BuildScreenList();
        IntPtr sendTo = FindPopup(NativeMethods.GetSystemMenu(form.Handle, false), Language.strSendTo);

        Assert.Multiple(() =>
        {
            for (int i = 0; i < Screen.AllScreens.Length; i++)
            {
                int id = (int)GetMenuItemID(sendTo, i);
                Assert.That(screens.GetScreenById(id)?.DeviceName, Is.EqualTo(Screen.AllScreens[i].DeviceName),
                    $"Entry {i + 1} does not lead to screen {i + 1}.");
            }

            Assert.That(screens.GetScreenById(200 + Screen.AllScreens.Length), Is.Null,
                "An ID past the last entry leads to a screen.");
        });
    }

    /// <summary>Screens are numbered from 1 in the menu, in the order Windows lists them.</summary>
    [Test]
    public void SendToNumbersTheScreensFromOne()
    {
        using var form = new Form { ShowInTaskbar = false };
        var screens = new ScreenSelectionSystemMenu(form);

        screens.BuildScreenList();
        IntPtr sendTo = FindPopup(NativeMethods.GetSystemMenu(form.Handle, false), Language.strSendTo);

        var entries = new List<string>();
        for (int i = 0; i < GetMenuItemCount(sendTo); i++)
        {
            entries.Add(MenuText(sendTo, i));
        }

        Assert.That(entries,
            Is.EqualTo(Enumerable.Range(1, Screen.AllScreens.Length).Select(n => $"{Language.strScreen} {n}")));
    }

    [Test]
    public void ASeparatorFollowsSendTo()
    {
        using var form = new Form { ShowInTaskbar = false };
        var screens = new ScreenSelectionSystemMenu(form);

        screens.BuildScreenList();
        IntPtr menu = NativeMethods.GetSystemMenu(form.Handle, false);

        Assert.Multiple(() =>
        {
            Assert.That(MenuText(menu, 0), Is.EqualTo(Language.strSendTo));
            Assert.That(GetMenuState(menu, 1, MfByPosition) & MfSeparator, Is.EqualTo(MfSeparator),
                "The entry after Send to is not a separator.");
        });
    }

    private static string MenuText(IntPtr menu, int position)
    {
        char[] buffer = new char[256];
        int length = GetMenuString(menu, position, buffer, buffer.Length, MfByPosition);
        return new string(buffer, 0, length);
    }

    private static IntPtr FindPopup(IntPtr menu, string text)
    {
        for (int i = 0; i < GetMenuItemCount(menu); i++)
        {
            IntPtr subMenu = GetSubMenu(menu, i);
            if (subMenu != IntPtr.Zero && MenuText(menu, i) == text)
            {
                return subMenu;
            }
        }

        return IntPtr.Zero;
    }

    private static int CountPopups(IntPtr menu, string text)
    {
        int count = 0;
        for (int i = 0; i < GetMenuItemCount(menu); i++)
        {
            if (GetSubMenu(menu, i) != IntPtr.Zero && MenuText(menu, i) == text)
            {
                count++;
            }
        }

        return count;
    }

    private const int MfByPosition = 0x400;

    [DllImport("user32.dll")]
    private static extern int GetMenuItemCount(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern IntPtr GetSubMenu(IntPtr hMenu, int nPos);

    [DllImport("user32.dll")]
    private static extern uint GetMenuItemID(IntPtr hMenu, int nPos);

    private const uint MfSeparator = 0x800;

    [DllImport("user32.dll")]
    private static extern uint GetMenuState(IntPtr hMenu, uint uId, uint uFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetMenuString(IntPtr hMenu, int uIDItem, char[] lpString, int nMaxCount,
        int uFlag);
}
