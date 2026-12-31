using System.Diagnostics;

using NUnit.Framework;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Pins that a message loop which never exits fails its test instead of hanging the test run.
/// </summary>
[TestFixture]
[NonParallelizable]
public class MessageLoopThreadTests
{
    private static readonly TimeSpan s_stuckTimeout = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan s_cleanupTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How much earlier than <see cref="s_stuckTimeout"/>, by the <see cref="Stopwatch"/>, the
    /// helper's <c>Thread.Join</c> may return: one tick of the default timer resolution, by which
    /// a Windows wait is timed. Measured once under VSTest, after the run moved onto one STA thread
    /// (#436): 498.5 ms for the 500 ms timeout. A helper that really gave up early would be short
    /// by far more.
    /// </summary>
    private static readonly TimeSpan s_joinClockSlack = TimeSpan.FromMilliseconds(16);

    [Test]
    public void RunsTheLoopOnABackgroundStaThread()
    {
        bool isBackground = false;
        ApartmentState apartment = ApartmentState.Unknown;

        MessageLoopThread.Run(() =>
        {
            isBackground = Thread.CurrentThread.IsBackground;
            apartment = Thread.CurrentThread.GetApartmentState();
        }, s_cleanupTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(isBackground, Is.True,
                        "A foreground thread whose loop never exits keeps the test process alive "
                        + "after its test has failed, so the run hangs until the runner kills it.");
            Assert.That(apartment, Is.EqualTo(ApartmentState.STA), "WinForms needs an STA thread.");
        });
    }

    [Test]
    public void AnExceptionOnTheLoopThreadReachesTheTest()
    {
        InvalidOperationException? thrown = Assert.Throws<InvalidOperationException>(
            () => MessageLoopThread.Run(() => throw new InvalidOperationException("boom"), s_cleanupTimeout));

        Assert.That(thrown?.Message, Is.EqualTo("boom"));
    }

    [Test]
    public void AStuckLoopFailsAtItsTimeoutInsteadOfHangingTheRun()
    {
        Control? marshal = null;
        using var looping = new ManualResetEventSlim(false);
        using var exited = new ManualResetEventSlim(false);
        var stopwatch = Stopwatch.StartNew();

        // Nothing ever ends this loop, the way a loop whose exit timer never ticks is stuck.
        AssertionException? failed = Assert.Throws<AssertionException>(() => MessageLoopThread.Run(() =>
        {
            try
            {
                using var handle = new Control();
                _ = handle.Handle;
                marshal = handle;
                looping.Set();
                Application.Run();
            }
            finally
            {
                exited.Set();
            }
        }, s_stuckTimeout));
        stopwatch.Stop();

        // End the stuck loop, so it does not idle on in the background for the rest of the run.
        if (looping.Wait(s_cleanupTimeout) && marshal is { } control)
        {
            control.BeginInvoke(new MethodInvoker(Application.ExitThread));
        }

        Assert.Multiple(() =>
        {
            Assert.That(stopwatch.Elapsed, Is.GreaterThanOrEqualTo(s_stuckTimeout - s_joinClockSlack),
                        "The helper gave up before its timeout.");
            Assert.That(stopwatch.Elapsed, Is.LessThan(s_stuckTimeout + TimeSpan.FromSeconds(5)),
                        "The helper did not fail at its timeout.");
            Assert.That(failed?.Message, Does.Contain("System.Windows.Forms.Timer"),
                        "The failure must name the suspected cause, a timer that never ticks.");
            Assert.That(exited.Wait(s_cleanupTimeout), Is.True, "The stuck loop could not be ended afterwards.");
        });
    }
}
