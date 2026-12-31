using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

using mRemoteUG.UI;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI;

/// <summary>
/// Which thread work handed to the UI thread runs on, and when: through the Tab's own control
/// while it has a handle, through the main form once it has not, and inline only when nothing is
/// left to marshal through.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes the controls after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ControlUiThreadInvokerTests
{
    private Control _primary = null!;
    private Form _fallback = null!;
    private int _uiThreadId;

    [SetUp]
    public void SetUp()
    {
        _primary = new Control();
        _primary.CreateControl();
        _fallback = new Form();
        _ = _fallback.Handle;
        _uiThreadId = Environment.CurrentManagedThreadId;
    }

    [TearDown]
    public void TearDown()
    {
        _primary.Dispose();
        _fallback.Dispose();
    }

    [Test]
    public void APostRunsWhenTheUiThreadPumpsNotBefore()
    {
        var invoker = new ControlUiThreadInvoker(_primary);
        bool ran = false;

        invoker.Post(() => ran = true);
        bool ranBeforePumping = ran;
        Application.DoEvents();

        Assert.Multiple(() =>
        {
            Assert.That(ranBeforePumping, Is.False, "the post ran inline");
            Assert.That(ran, Is.True, "the post never ran");
        });
    }

    [Test]
    public void ASendFromAWorkerRunsOnTheUiThread()
    {
        var invoker = new ControlUiThreadInvoker(_primary);
        int ranOn = 0;

        var worker = Task.Run(() => invoker.Send(() => ranOn = Environment.CurrentManagedThreadId));
        PumpUntil(() => worker.IsCompleted);

        Assert.Multiple(() =>
        {
            Assert.That(worker.IsCompleted, Is.True, "the send never returned");
            Assert.That(ranOn, Is.EqualTo(_uiThreadId));
        });
    }

    /// <summary>
    /// Sent from the UI thread, the work runs at once: marshalling it would wait for this very
    /// thread to pump.
    /// </summary>
    [Test]
    public void ASendFromTheUiThreadRunsBeforeItReturns()
    {
        var invoker = new ControlUiThreadInvoker(_primary);
        bool ran = false;

        invoker.Send(() => ran = true);

        Assert.That(ran, Is.True);
    }

    /// <summary>
    /// Closing a Tab destroys its control's handle. Work posted after that goes through the main
    /// form: still deferred to the UI thread, and still run on it when posted from a worker.
    /// </summary>
    [Test]
    public void OnceThePrimaryIsGoneWorkGoesThroughTheFallback()
    {
        _primary.Dispose();
        var invoker = new ControlUiThreadInvoker(_primary, () => _fallback);
        bool ran = false;
        int ranOn = 0;

        invoker.Post(() => ran = true);
        bool ranBeforePumping = ran;
        var worker = Task.Run(() => invoker.Post(() => ranOn = Environment.CurrentManagedThreadId));
        worker.Wait(TimeSpan.FromSeconds(5));
        PumpUntil(() => ran && ranOn != 0);

        Assert.Multiple(() =>
        {
            Assert.That(ranBeforePumping, Is.False, "the post ran inline instead of through the fallback");
            Assert.That(ran, Is.True, "the post never ran");
            Assert.That(ranOn, Is.EqualTo(_uiThreadId), "the worker's post did not run on the UI thread");
        });
    }

    [Test]
    public void ASendFromAWorkerGoesThroughTheFallbackOnceThePrimaryIsGone()
    {
        _primary.Dispose();
        var invoker = new ControlUiThreadInvoker(_primary, () => _fallback);
        int ranOn = 0;

        var worker = Task.Run(() => invoker.Send(() => ranOn = Environment.CurrentManagedThreadId));
        PumpUntil(() => worker.IsCompleted);

        Assert.That(ranOn, Is.EqualTo(_uiThreadId));
    }

    /// <summary>
    /// With neither control usable there is nothing to marshal through, and the work runs inline
    /// rather than being dropped.
    /// </summary>
    [Test]
    public void WithNothingToMarshalThroughThePostRunsInline()
    {
        _primary.Dispose();
        _fallback.Dispose();
        var withDeadFallback = new ControlUiThreadInvoker(_primary, () => _fallback);
        var withoutFallback = new ControlUiThreadInvoker(_primary, () => null);
        bool ranWithDeadFallback = false;
        bool ranWithoutFallback = false;

        withDeadFallback.Post(() => ranWithDeadFallback = true);
        withoutFallback.Post(() => ranWithoutFallback = true);

        Assert.Multiple(() =>
        {
            Assert.That(ranWithDeadFallback, Is.True);
            Assert.That(ranWithoutFallback, Is.True);
        });
    }

    [Test]
    public void WithNothingToMarshalThroughASendFromAWorkerRunsOnTheWorker()
    {
        _primary.Dispose();
        var invoker = new ControlUiThreadInvoker(_primary);
        int ranOn = 0;
        int workerId = 0;

        var worker = Task.Run(() =>
        {
            workerId = Environment.CurrentManagedThreadId;
            invoker.Send(() => ranOn = Environment.CurrentManagedThreadId);
        });

        Assert.Multiple(() =>
        {
            Assert.That(worker.Wait(TimeSpan.FromSeconds(5)), Is.True, "the send waited for a pump");
            Assert.That(ranOn, Is.EqualTo(workerId));
        });
    }

    private static void PumpUntil(Func<bool> done)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!done() && stopwatch.Elapsed < TimeSpan.FromSeconds(5))
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }
    }
}
