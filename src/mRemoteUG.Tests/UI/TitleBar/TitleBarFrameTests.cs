using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.UI.TitleBar;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.TitleBar;

/// <summary>A window with the frame has its client area where the title bar was, and stays on the screen.</summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001", Justification = "[TearDown] disposes the window after every test.")]
public class TitleBarFrameTests
{
    private sealed class FramedForm : Form
    {
        private readonly TitleBarFrame _frame;

        public FramedForm()
        {
            _frame = new TitleBarFrame(this);
            StartPosition = FormStartPosition.Manual;
            Location = new Point(50, 50);
            Strip = new TitleBarStrip { Dock = DockStyle.Top };
            Strip.Controls.Add(new MenuStrip { Dock = DockStyle.None, Items = { "..." } });
            Controls.Add(Strip);
            _frame.Strip = Strip;
        }

        public TitleBarStrip Strip { get; }

        public List<int> Commands { get; } = [];

        protected override Size SizeFromClientSize(Size clientSize) =>
            base.SizeFromClientSize(clientSize) - new Size(0, _frame.ExtraHeight(DeviceDpi));

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_SYSCOMMAND)
            {
                Commands.Add((int)m.WParam);
                return;
            }

            if (!_frame.HandleMessage(ref m, base.WndProc))
            {
                base.WndProc(ref m);
            }
        }
    }

    private FramedForm _form = null!;

    [SetUp]
    public void SetUp()
    {
        _form = new FramedForm { Size = new Size(700, 400) };
        _form.Show();
    }

    [TearDown]
    public void TearDown() => _form.Dispose();

    private Rectangle Client => _form.RectangleToScreen(_form.ClientRectangle);

    [Test]
    public void TheClientAreaStartsAtTheTopOfTheWindow()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Client.Top, Is.EqualTo(_form.Top));
            Assert.That(Client.Left, Is.GreaterThan(_form.Left), "The resize border at the side is gone.");
            Assert.That(_form.Size, Is.EqualTo(new Size(700, 400)));
        });
    }

    [Test]
    public void MaximizedTheWindowLosesNothingAboveTheScreen()
    {
        _form.WindowState = FormWindowState.Maximized;

        Rectangle workingArea = Screen.FromControl(_form).WorkingArea;
        Assert.That(workingArea.Contains(Client), Is.True, $"client {Client}, working area {workingArea}");
        // A hidden taskbar may take a pixel or two.
        Assert.That(Client.Top - workingArea.Top, Is.InRange(0, 2));
    }

    [TestCase(FormWindowState.Maximized)]
    [TestCase(FormWindowState.Minimized)]
    public void ComingBackKeepsTheSize(FormWindowState away)
    {
        Rectangle before = _form.Bounds;
        for (int i = 0; i < 3; i++)
        {
            _form.WindowState = away;
            _form.WindowState = FormWindowState.Normal;
        }

        Assert.That(_form.Bounds, Is.EqualTo(before));
    }

    [TestCase(FormWindowState.Normal)]
    [TestCase(FormWindowState.Maximized)]
    public void AfterFullScreenTheMenuIsLeftOfTheWindowButtonsAgain(FormWindowState state)
    {
        _form.WindowState = state;
        Control menu = _form.Strip.Controls[0];
        var fullScreen = new mRemoteUG.UI.Forms.FullscreenHandler(_form) { Value = true };
        int inFullScreen = menu.Right;

        fullScreen.Value = false;

        Assert.Multiple(() =>
        {
            Assert.That(inFullScreen, Is.EqualTo(Screen.FromControl(_form).Bounds.Width));
            // Not compared with its place before: the CI session shows no windows, and a maximized
            // one comes back a little narrower there.
            Assert.That(menu.Right, Is.EqualTo(_form.Strip.ButtonBounds(TitleBarNative.HTMINBUTTON).Left));
        });
    }

    [TestCase(TitleBarNative.HTMINBUTTON, TitleBarNative.SC_MINIMIZE)]
    [TestCase(TitleBarNative.HTMAXBUTTON, TitleBarNative.SC_MAXIMIZE)]
    [TestCase(TitleBarNative.HTCLOSE, TitleBarNative.SC_CLOSE)]
    public void AWindowButtonRunsItsCommandOnceAndOnlyOnRelease(int button, int command)
    {
        SendToFrame(TitleBarNative.WM_NCLBUTTONDOWN, button);
        TestHelpers.MessagePump.UntilIdle();
        Assert.That(_form.Commands, Is.Empty, "The button ran while it was pressed.");

        SendToFrame(TitleBarNative.WM_NCLBUTTONUP, button);
        TestHelpers.MessagePump.UntilIdle();

        Assert.That(_form.Commands, Is.EqualTo(new[] { command }));
    }

    [Test]
    public void ReleasingOverAnotherButtonRunsNothing()
    {
        SendToFrame(TitleBarNative.WM_NCLBUTTONDOWN, TitleBarNative.HTMINBUTTON);
        SendToFrame(TitleBarNative.WM_NCLBUTTONUP, TitleBarNative.HTCLOSE);
        TestHelpers.MessagePump.UntilIdle();

        Assert.That(_form.Commands, Is.Empty);
    }

    [Test]
    public void TheMaximizeButtonOfAMaximizedWindowRestoresIt()
    {
        _form.WindowState = FormWindowState.Maximized;

        SendToFrame(TitleBarNative.WM_NCLBUTTONDOWN, TitleBarNative.HTMAXBUTTON);
        SendToFrame(TitleBarNative.WM_NCLBUTTONUP, TitleBarNative.HTMAXBUTTON);
        TestHelpers.MessagePump.UntilIdle();

        Assert.That(_form.Commands, Is.EqualTo(new[] { TitleBarNative.SC_RESTORE }));
    }

    private void SendToFrame(int message, int hit) => NativeMethods.SendMessage(_form.Handle, message, hit, 0);

    [Test]
    public void FullScreenCoversTheMonitorAndComesBackToTheSameSize()
    {
        Rectangle before = _form.Bounds;
        var fullScreen = new mRemoteUG.UI.Forms.FullscreenHandler(_form) { Value = true };
        Rectangle covered = Client;

        fullScreen.Value = false;

        Assert.Multiple(() =>
        {
            Assert.That(covered, Is.EqualTo(Screen.FromControl(_form).Bounds));
            Assert.That(_form.Bounds, Is.EqualTo(before));
        });
    }
}
