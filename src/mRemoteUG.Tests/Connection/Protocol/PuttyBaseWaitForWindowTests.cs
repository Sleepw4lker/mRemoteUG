using mRemoteUG.Connection.Protocol;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// How long starting PuTTY may block, and that the error says how long it did (#386).
/// </summary>
/// <remarks>
/// A connect waits up to the PuTTY wait time for PuTTY to reach its message loop, and then up to
/// the wait time again for its window, so it can block for twice the setting. The error used to
/// name the setting alone. No PuTTY runs here: the two waits are stand-ins.
/// </remarks>
[TestFixture]
public class PuttyBaseWaitForWindowTests
{
    private static readonly TimeSpan s_maxWait = TimeSpan.FromMilliseconds(300);

    [Test]
    public void WhenBothWaitsRunOutItHasWaitedForBoth()
    {
        int idleTimeout = 0;

        IntPtr handle = PuttyBase.WaitForWindow(
            timeout =>
            {
                idleTimeout = timeout;
                Thread.Sleep(timeout);
                return false;
            },
            () => IntPtr.Zero, s_maxWait, out TimeSpan waited);

        Assert.Multiple(() =>
        {
            Assert.That(handle, Is.EqualTo(IntPtr.Zero));
            Assert.That(idleTimeout, Is.EqualTo((int)s_maxWait.TotalMilliseconds));
            Assert.That(waited, Is.GreaterThanOrEqualTo(2 * s_maxWait - TimeSpan.FromMilliseconds(20)));
        });
    }

    [Test]
    public void AWindowThatIsThereAtOnceEndsTheWait()
    {
        IntPtr handle = PuttyBase.WaitForWindow(_ => true, () => 42, s_maxWait, out TimeSpan waited);

        Assert.Multiple(() =>
        {
            Assert.That(handle, Is.EqualTo((IntPtr)42));
            Assert.That(waited, Is.LessThan(s_maxWait));
        });
    }

    [Test]
    public void TheErrorReportsTheRealWaitAndHowItIsMadeUp()
    {
        string message = PuttyBase.NoWindowMessage(TimeSpan.FromSeconds(4.02), TimeSpan.FromSeconds(2));

        Assert.Multiple(() =>
        {
            Assert.That(message, Does.Contain("within 4.0s"));
            Assert.That(message, Does.Contain("up to 2s for PuTTY to start"));
            Assert.That(message, Does.Contain("up to 2s more for its window"));
            Assert.That(message, Does.Contain("Options > Advanced > PuTTY wait time"));
        });
    }
}
