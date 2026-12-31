using mRemoteUG.App;

using NUnit.Framework;

namespace mRemoteUG.Tests.App;

/// <summary>
/// The single-instance lock is released when the main form has really closed, and only then.
/// </summary>
/// <remarks>
/// Each test takes a lock under a name of its own, so the tests neither collide with each other
/// nor with a running copy of the application. Whether the lock is still held is read the way a
/// second start reads it: by trying to take it.
/// <para>
/// The form is never shown. <c>Close()</c> on a form with a handle sends <c>WM_CLOSE</c>, which
/// raises <c>FormClosing</c> and <c>FormClosed</c> whether the window is visible or not; that
/// keeps these tests independent of whether the runner's session displays windows.
/// </para>
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class SingleInstanceLockTests
{
    [Test]
    public void ASecondAcquireFailsWhileTheLockIsHeld()
    {
        string name = UniqueName();
        using var instanceLock = SingleInstanceLock.TryAcquire(name);

        Assert.That(instanceLock, Is.Not.Null, "A fresh name should always be free.");
        Assert.That(IsHeld(name), Is.True);
    }

    [Test]
    public void AnExitThatIsCancelledKeepsTheLock()
    {
        string name = UniqueName();
        using var instanceLock = SingleInstanceLock.TryAcquire(name);
        using Form mainForm = MainFormHeldBy(instanceLock);
        mainForm.FormClosing += (_, e) => e.Cancel = true;

        Shutdown.Quit(mainForm);

        Assert.That(mainForm.IsDisposed, Is.False, "The close was meant to be cancelled.");
        Assert.That(IsHeld(name), Is.True,
            "Answering No to the exit confirmation released the lock, so a second instance could start.");
    }

    [Test]
    public void AnExitThatGoesThroughReleasesTheLock()
    {
        string name = UniqueName();
        using var instanceLock = SingleInstanceLock.TryAcquire(name);
        using Form mainForm = MainFormHeldBy(instanceLock);

        Shutdown.Quit(mainForm);

        Assert.That(IsHeld(name), Is.False);
    }

    [Test]
    public void AClosedMainFormReleasesTheLockWithoutGoingThroughQuit()
    {
        string name = UniqueName();
        using var instanceLock = SingleInstanceLock.TryAcquire(name);
        using Form mainForm = MainFormHeldBy(instanceLock);

        // The title bar's X and Application.Exit close the form directly.
        mainForm.Close();

        Assert.That(IsHeld(name), Is.False);
    }

    [Test]
    public void ReleasingTwiceIsHarmless()
    {
        string name = UniqueName();
        using var instanceLock = SingleInstanceLock.TryAcquire(name);
        using Form mainForm = MainFormHeldBy(instanceLock);

        Shutdown.Quit(mainForm);

        Assert.That(() => instanceLock!.Release(), Throws.Nothing);
        Assert.That(IsHeld(name), Is.False);
    }

    private static string UniqueName()
    {
        return "mRemoteUG_Test_SingleInstanceMutex_" + Guid.NewGuid().ToString("N");
    }

    private static Form MainFormHeldBy(SingleInstanceLock? instanceLock)
    {
        Assert.That(instanceLock, Is.Not.Null, "A fresh name should always be free.");

        var mainForm = new Form { ShowInTaskbar = false };
        _ = mainForm.Handle;
        instanceLock!.ReleaseWhenClosed(mainForm);
        return mainForm;
    }

    private static bool IsHeld(string name)
    {
        using var second = SingleInstanceLock.TryAcquire(name);
        return second == null;
    }
}
