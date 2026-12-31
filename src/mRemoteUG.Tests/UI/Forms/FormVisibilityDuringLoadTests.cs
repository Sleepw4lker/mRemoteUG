using mRemoteUG.App;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Forms;

/// <summary>
/// The WinForms behaviour the main window's startup relies on to appear once, at its final
/// size, with nothing hiding it (#280).
/// </summary>
/// <remarks>
/// <c>FrmMain</c> used to be <c>Opacity = 0</c> during Load. That made it a layered window, and
/// once the window was maximized during Load it was shown at its restored size with the old,
/// Windows 7 Basic style frame Windows draws for layered windows. Now no hiding is needed:
/// <c>SettingsLoader.ApplyWindowState</c> runs as the last step of Load. These tests pin the three
/// facts that make that correct. If a future .NET changes any of them, the half-built window
/// comes back.
/// <para>
/// They need a session that can show windows. On the CI runner a form stays invisible even after
/// <see cref="Control.Show"/>, so there they skip rather than pass or fail for the wrong reason.
/// </para>
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class FormVisibilityDuringLoadTests
{
    [Test]
    public void AFormInNormalStateIsNotOnScreenDuringLoad()
    {
        bool? visibleDuringLoad = null;
        using Form form = OffScreenForm();
        form.Load += (_, _) => visibleDuringLoad = NativeMethods.IsWindowVisible(form.Handle);

        ShowOrSkip(form);

        Assert.That(visibleDuringLoad, Is.False,
            "A Normal form was already on screen during Load, so anything Load builds is seen being built.");
    }

    [Test]
    public void AssigningWindowStateDuringLoadShowsTheWindowAtOnce()
    {
        bool? visibleAfterAssignment = null;
        using Form form = OffScreenForm();
        form.Load += (_, _) =>
        {
            // Normal is the state it is already in, and it still shows the window.
            form.WindowState = FormWindowState.Normal;
            visibleAfterAssignment = NativeMethods.IsWindowVisible(form.Handle);
        };

        ShowOrSkip(form);

        Assert.That(visibleAfterAssignment, Is.True,
            "WindowState no longer shows the window during Load. Then ApplyWindowState need not be last, "
                + "and the comments that say it must be are wrong.");
    }

    [Test]
    public void AFormMaximizedBeforeItsHandleExistsIsOnScreenWhenLoadStarts()
    {
        bool? visibleWhenLoadStarts = null;
        using Form form = OffScreenForm();
        form.WindowState = FormWindowState.Maximized;
        form.Load += (_, _) => visibleWhenLoadStarts = NativeMethods.IsWindowVisible(form.Handle);

        ShowOrSkip(form);

        Assert.That(visibleWhenLoadStarts, Is.True,
            "A form maximized before its handle exists is now hidden during Load. Then the state could be "
                + "set before the window is created, which is simpler than ApplyWindowState.");
    }

    /// <summary>
    /// Shows the form, and skips the test if the session cannot show windows at all: what was
    /// recorded during Load means nothing when the window is not visible even after it.
    /// </summary>
    private static void ShowOrSkip(Form form)
    {
        form.Show();
        Assume.That(NativeMethods.IsWindowVisible(form.Handle), Is.True,
            "This session does not show windows, so nothing about visibility can be measured here.");
    }

    private static Form OffScreenForm()
    {
        return new Form
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            Size = new Size(300, 200),
            ShowInTaskbar = false
        };
    }
}
