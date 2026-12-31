using mRemoteUG.Tests.TestHelpers;

using NUnit.Framework;
using NUnit.Framework.Interfaces;

[assembly: FailTheTestOnAUiThreadException]

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Fails any test during which an exception reached a UI thread's exception handler, and keeps
/// WinForms from showing its own modal dialog for it (#423).
/// </summary>
/// <remarks>
/// An exception thrown from a window procedure - a <c>BeginInvoke</c> callback, a <c>Resize</c>
/// handler - goes to <see cref="Application.ThreadException"/>. With no handler on the thread,
/// WinForms shows its exception dialog on an interactive desktop, and the test host waits until
/// someone dismisses it.
/// <para>
/// The handler is put on the test's own thread before every test, because that is the only
/// scope WinForms offers here. Measured on .NET 10 (WinForms 10.0.16): the handler is kept per
/// thread, in a single slot, so a second <c>+=</c> replaces the first and removing the second
/// empties it; and <see cref="Application.SetUnhandledExceptionMode(UnhandledExceptionMode)"/>, even
/// without <c>threadScope</c>, sets only the calling thread's mode, so setting it once in
/// <see cref="TestAssemblySetup"/> would not reach the threads STA fixtures run on. It also
/// throws once the thread has created any control. <see cref="UnhandledExceptionMode.ThrowException"/>
/// is not used even where it could be set: it bypasses the handler, and an exception thrown in a
/// callback Windows makes from the kernel (a <c>Resize</c> raised by <c>SetWindowPos</c>) then
/// ends the test process instead of failing the test.
/// </para>
/// <para>
/// The handler is put back after the test as well, and left in place, so the fixture's
/// <c>OneTimeTearDown</c>, which often disposes windows, also runs with one. A fixture that
/// installs a handler of its own replaces this one until the next test.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class FailTheTestOnAUiThreadExceptionAttribute : Attribute, ITestAction
{
    public ActionTargets Targets => ActionTargets.Test;

    public void BeforeTest(ITest test) => UiThreadExceptions.CatchOnThisThread();

    public void AfterTest(ITest test)
    {
        UiThreadExceptions.CatchOnThisThread();

        string? report = UiThreadExceptions.TakeReport();
        if (report != null)
        {
            Assert.Fail($"{test.FullName}: an exception reached the UI thread's exception handler, "
                        + "where WinForms would have shown its own modal dialog.\n" + report);
        }
    }
}
