using System.Diagnostics;
using System.Runtime.InteropServices;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Runs the calling thread's message queue until it is idle, so that what the code under test
/// posted has happened before the test looks.
/// </summary>
/// <remarks>
/// The fixtures used to pump with <c>40 x { DoEvents; Sleep(5) }</c>. At the default timer
/// resolution each <c>Sleep(5)</c> waits a full 15.6 ms tick, so one pump cost about 625 ms
/// whatever there was to do, and the RDP tests, which pump twice, spent 97 % of their time
/// there (issue #224). Nothing those tests wait for is time-based: it is a posted message
/// (<c>BeginInvoke</c>) or one the window manager generates (layout, paint). So the pump runs
/// until the queue has been empty for <see cref="QuietRoundsRequired"/> rounds in a row instead.
/// Quiet rounds yield the time slice without sleeping, so a message another thread is about to
/// post (a COM control's own worker) can still arrive.
/// <para>
/// No <see cref="Application.Idle"/> turn comes of it: <see cref="Application.DoEvents"/> does
/// not raise that event, and neither did the old pump. A test that needs an idle turn takes one
/// by hand, as <c>DeferredControlDisposal.RunOneIdleTurnForTests</c> does.
/// </para>
/// <para>
/// A queue that never goes quiet (a timer due on every round, a handler that reposts itself)
/// ends at <see cref="MaxRounds"/> or <see cref="Timeout"/>, whichever comes first, rather than
/// hanging the test. Neither is a failure: the test's own assertion says whether enough ran.
/// </para>
/// </remarks>
public static class MessagePump
{
    /// <summary>Consecutive rounds that found nothing queued before the pump stops.</summary>
    public const int QuietRoundsRequired = 3;

    /// <summary>The most rounds one call runs, quiet or not.</summary>
    public const int MaxRounds = 500;

    /// <summary>The longest one call runs, quiet or not.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    private const uint PM_NOREMOVE = 0x0000;

    /// <summary>
    /// Pumps the calling thread's messages until the queue has been empty for
    /// <see cref="QuietRoundsRequired"/> rounds in a row, bounded by <see cref="MaxRounds"/> and
    /// <see cref="Timeout"/>.
    /// </summary>
    /// <returns>The number of rounds run, for the helper's own tests.</returns>
    public static int UntilIdle()
    {
        var stopwatch = Stopwatch.StartNew();
        int quietRounds = 0;
        int rounds = 0;

        while (quietRounds < QuietRoundsRequired && rounds < MaxRounds && stopwatch.Elapsed < Timeout)
        {
            bool queued = HasQueuedMessage();
            Application.DoEvents();
            rounds++;

            if (queued)
            {
                quietRounds = 0;
            }
            else
            {
                quietRounds++;
                Thread.Yield();
            }
        }

        return rounds;
    }

    /// <summary>
    /// Whether a message is waiting, including the ones Windows synthesizes on demand (a due
    /// <c>WM_TIMER</c>, a pending <c>WM_PAINT</c>). Sent messages are dispatched by the peek.
    /// </summary>
    private static bool HasQueuedMessage() => PeekMessage(out _, IntPtr.Zero, 0, 0, PM_NOREMOVE);

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public Point Pt;
        public uint Private;
    }

    [DllImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessage(out Msg msg, IntPtr hwnd, uint filterMin, uint filterMax, uint remove);
}
