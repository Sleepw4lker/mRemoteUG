using System.Runtime.ExceptionServices;

using NUnit.Framework;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Runs a test's WinForms message loop on a thread of its own, and fails the test if the loop
/// does not finish in time.
/// </summary>
/// <remarks>
/// <see cref="Application.Run()"/> and <see cref="Application.ExitThread"/> act on the thread
/// that calls them, and running them on the shared test thread tears the loop out from under
/// every fixture that follows, hence the thread of its own.
///
/// The thread is a background thread. A foreground thread whose loop never exits fails its test
/// at the timeout but then keeps the test process alive, so the run ends only when the runner's
/// own time limit kills it, and the failure reads as a hang somewhere else.
/// </remarks>
public static class MessageLoopThread
{
    /// <summary>
    /// Runs <paramref name="loop"/> on a new background STA thread and waits for it, failing the
    /// test if it is still running after <paramref name="timeout"/>. An exception thrown on that
    /// thread is rethrown here; one that reaches its UI thread's exception handler fails the
    /// test through <see cref="FailTheTestOnAUiThreadExceptionAttribute"/>.
    /// </summary>
    public static void Run(Action loop, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(loop);

        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                // A thread of its own has no ThreadException handler, so WinForms would answer an
                // exception in the loop with its modal dialog (#423).
                UiThreadExceptions.CatchOnThisThread();
                loop();
            }
            catch (Exception ex)
            {
                // Carried over to the test thread, where NUnit can see it.
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        })
        {
            IsBackground = true,
            Name = nameof(MessageLoopThread),
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        if (!thread.Join(timeout))
        {
            Assert.Fail(
                $"The message loop thread did not finish within {timeout.TotalSeconds} s and was left "
                + "running in the background. The suspected cause is a System.Windows.Forms.Timer that "
                + "never ticks, for example while this machine's own RDP session is disconnected "
                + "(issue #230). That cause is not measured: if it happens again, note whether the "
                + "session had dropped.");
        }

        failure?.Throw();
    }
}
