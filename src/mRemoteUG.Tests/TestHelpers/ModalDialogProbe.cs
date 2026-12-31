using System.Runtime.InteropServices;

using mRemoteUG.App;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Finds out whether an action opens a modal dialog, and cancels the dialog at once.
/// </summary>
/// <remarks>
/// A button whose click opens a dialog cannot simply be clicked in a test: the dialog would wait
/// for an answer. Here a timer, which the dialog's own message loop serves, closes it.
/// <para>
/// WinForms refuses a modal dialog in a session without a desktop, as a CI service has, with an
/// <see cref="InvalidOperationException"/>. There the refusal is what shows that the action asked
/// for a dialog, so such a test runs on the CI runner too. It cannot tell there which dialog.
/// </para>
/// </remarks>
internal static class ModalDialogProbe
{
    private const int WM_CLOSE = 0x0010;
    private const string MessageBoxClass = "#32770";

    private delegate bool EnumThreadWindowsProc(IntPtr window, IntPtr parameter);

    /// <summary>Whether this session can show a modal dialog, and so name the one that opened.</summary>
    public static bool DialogsCanOpen => SystemInformation.UserInteractive;

    /// <summary>
    /// Runs <paramref name="action"/> and cancels every dialog it opens.
    /// </summary>
    /// <returns>
    /// The titles of the dialogs, in order. Without a desktop: one empty title if
    /// <paramref name="action"/> was refused a dialog.
    /// </returns>
    public static IReadOnlyList<string> TitlesOpenedBy(Action action)
    {
        var titles = new List<string>();
        var closed = new HashSet<IntPtr>();
        using var timer = new System.Windows.Forms.Timer { Interval = 20 };
        timer.Tick += (_, _) =>
        {
            IntPtr dialog = OpenDialog();
            if (dialog != IntPtr.Zero && closed.Add(dialog))
            {
                titles.Add(TitleOf(dialog));
                NativeMethods.PostMessage(dialog, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }
        };
        timer.Start();
        try
        {
            action();
        }
        catch (InvalidOperationException) when (!DialogsCanOpen)
        {
            titles.Add("");
        }

        return titles;
    }

    /// <summary>The modal form or message box open on this thread, or zero.</summary>
    private static IntPtr OpenDialog()
    {
        Form? form = Application.OpenForms.Cast<Form>().LastOrDefault(open => open.Modal);
        if (form != null)
        {
            return form.Handle;
        }

        IntPtr found = IntPtr.Zero;
        EnumThreadWindows(
            NativeMethods.GetCurrentThreadId(),
            (window, _) =>
            {
                char[] name = new char[64];
                int length = GetClassName(window, name, name.Length);
                if (new string(name, 0, length) == MessageBoxClass && NativeMethods.IsWindowVisible(window))
                {
                    found = window;
                }

                return found == IntPtr.Zero;
            },
            IntPtr.Zero);
        return found;
    }

    private static string TitleOf(IntPtr window)
    {
        char[] title = new char[256];
        int length = GetWindowText(window, title, title.Length);
        return new string(title, 0, length);
    }

    [DllImport("user32.dll")]
    private static extern bool EnumThreadWindows(uint threadId, EnumThreadWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, [Out] char[] name, int capacity);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, [Out] char[] text, int capacity);
}
