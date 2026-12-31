using NUnit.Framework;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// An exception thrown on purpose in a UI thread's callback is caught for the test, not shown in
/// WinForms' modal dialog (#423).
/// </summary>
/// <remarks>
/// Each test takes what it threw, so that it passes. Left there, it would fail the test through
/// <see cref="FailTheTestOnAUiThreadExceptionAttribute"/>, which is the point of the mechanism.
/// STA, as the fixtures that host windows are, so the handler is shown to reach their threads.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class FailTheTestOnAUiThreadExceptionTests
{
    private const string Thrown = "thrown on purpose (#423)";

    [Test]
    public void AnExceptionInABeginInvokeCallbackIsCaught()
    {
        using var control = new Control();
        control.CreateControl();

        control.BeginInvoke(() => throw new InvalidOperationException(Thrown));
        MessagePump.UntilIdle();

        Assert.That(UiThreadExceptions.Take().Select(e => e.Message), Is.EqualTo(new[] { Thrown }));
    }

    /// <summary>
    /// The <c>Resize</c> comes from <c>SetWindowPos</c>, a callback Windows makes from the kernel.
    /// </summary>
    /// <remarks>
    /// Measured: with <see cref="UnhandledExceptionMode.ThrowException"/> instead of a handler, this
    /// exception ended the process rather than failing the test.
    /// </remarks>
    [Test]
    public void AnExceptionInAResizeHandlerIsCaught()
    {
        using Form form = OffScreenForm();
        form.Show();
        form.Resize += (_, _) => throw new InvalidOperationException(Thrown);

        form.Size = new Size(form.Width + 50, form.Height + 50);

        Assert.That(UiThreadExceptions.Take().Select(e => e.Message), Is.EqualTo(new[] { Thrown }));
    }

    /// <summary>
    /// A handler something else put on the thread is replaced, and gets nothing.
    /// </summary>
    [Test]
    public void AHandlerAlreadyOnTheThreadIsReplaced()
    {
        var other = new List<Exception>();
        Application.ThreadException += (_, e) => other.Add(e.Exception);
        using var control = new Control();
        control.CreateControl();

        UiThreadExceptions.CatchOnThisThread();
        control.BeginInvoke(() => throw new InvalidOperationException(Thrown));
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(UiThreadExceptions.Take().Select(e => e.Message), Is.EqualTo(new[] { Thrown }));
            Assert.That(other, Is.Empty);
        });
    }

    /// <summary>
    /// A message loop on a thread of its own is covered too.
    /// </summary>
    [Test]
    public void AnExceptionOnAMessageLoopThreadIsCaught()
    {
        MessageLoopThread.Run(() =>
        {
            using var control = new Control();
            control.CreateControl();
            control.BeginInvoke(() => throw new InvalidOperationException(Thrown));
            control.BeginInvoke(Application.ExitThread);
            Application.Run();
        }, TimeSpan.FromSeconds(10));

        Assert.That(UiThreadExceptions.Take().Select(e => e.Message), Is.EqualTo(new[] { Thrown }));
    }

    private static Form OffScreenForm() => new()
    {
        ShowInTaskbar = false,
        StartPosition = FormStartPosition.Manual,
        Location = new Point(-32000, -32000),
        Size = new Size(300, 200),
    };
}
