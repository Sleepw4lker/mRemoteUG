using mRemoteUG.App;
using mRemoteUG.UI.Forms;

using NUnit.Framework;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Checks that <see cref="FrmMain.Default"/>'s window is alive and belongs to the calling thread,
/// for a fixture that sends it messages or waits for what it posts.
/// </summary>
/// <remarks>
/// Windows destroys a window when the thread that created it ends, and WinForms does not notice:
/// <c>Handle</c> keeps returning the dead handle, messages sent to it are lost, and what
/// <c>BeginInvoke</c> posts never runs. Under VSTest, before the assembly ran on one STA thread,
/// that is how 9 activation tests failed in Stryker's initial run while passing under
/// <c>dotnet test</c>, looking like a defect in the code they test (#436).
/// </remarks>
internal static class MainWindowThread
{
    public static void RequireTheCallingThread()
    {
        IntPtr handle = FrmMain.Default.Handle;
        uint owner = NativeMethods.GetWindowThreadProcessId(handle, out _);
        uint current = NativeMethods.GetCurrentThreadId();
        Assert.That(owner, Is.EqualTo(current),
                    $"The main window 0x{handle.ToInt64():X} belongs to thread {owner} (0: it was destroyed "
                    + $"with the thread that created it), not to this test's thread {current}, so the test "
                    + "would not reach it. Every fixture that uses FrmMain.Default must run on one STA thread.");
    }
}
