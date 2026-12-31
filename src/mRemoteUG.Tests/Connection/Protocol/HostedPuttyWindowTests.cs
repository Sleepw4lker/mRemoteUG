using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.Connection.Protocol;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// <see cref="HostedPuttyWindow.Adopt"/> leaves a stock PuTTY window chromeless, maximised,
/// inside its panel, and still top-level (#445).
/// </summary>
/// <remarks>
/// Top-level is the point of the last one: 890b245 made the window WS_CHILD, and PuTTY never got
/// another keystroke (see <see cref="HostedPuttyWindow.Adopt"/>). Before this, only
/// <c>--selftest</c> with a real PuTTY checked any of it.
/// <para>
/// No PuTTY runs here. An in-process top-level window with PuTTY's chrome stands in for it, and
/// the panel's form is never shown, so nothing is activated. What a stand-in cannot do is put its
/// caption back on SIZE_RESTORED as PuTTY does, so the retry at the end of <c>Adopt</c> is not
/// reached; that stays with <c>--selftest</c>.
/// </para>
/// </remarks>
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _host after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class HostedPuttyWindowTests
{
    /// <summary>WS_OVERLAPPEDWINDOW: caption, system menu, thick frame, minimise and maximise boxes.</summary>
    private const int WS_OVERLAPPEDWINDOW = 0x00CF0000;

    private Form _host = null!;
    private Panel _panel = null!;
    private NativeWindow _standInPutty = null!;

    [SetUp]
    public void Setup()
    {
        _host = new Form
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ClientSize = new Size(640, 480),
            ShowInTaskbar = false,
        };
        _panel = new Panel { Dock = DockStyle.Fill };
        _host.Controls.Add(_panel);
        _ = _panel.Handle;

        _standInPutty = new NativeWindow();
        _standInPutty.CreateHandle(new CreateParams
        {
            Style = WS_OVERLAPPEDWINDOW,
            ExStyle = NativeMethods.WS_EX_CLIENTEDGE | NativeMethods.WS_EX_WINDOWEDGE,
            Width = 300,
            Height = 200,
        });
        Assert.That(HostedPuttyWindow.Describe(_standInPutty.Handle).HasCaption, Is.True,
                    "The stand-in has no caption to begin with, so nothing below means anything.");
    }

    [TearDown]
    public void TearDown()
    {
        _standInPutty?.DestroyHandle();
        _host?.Dispose();
    }

    [Test]
    public void AnAdoptedWindowIsChromelessMaximisedInsideThePanelAndStillTopLevel()
    {
        HostedPuttyWindow.Adopt(_standInPutty.Handle, _panel.Handle);

        HostedWindowState state = HostedPuttyWindow.Describe(_standInPutty.Handle);
        long style = NativeMethods.GetWindowLongPtr(_standInPutty.Handle, NativeMethods.GWL_STYLE).ToInt64();
        long exStyle = NativeMethods.GetWindowLongPtr(_standInPutty.Handle, NativeMethods.GWL_EXSTYLE).ToInt64();
        Assert.Multiple(() =>
        {
            Assert.That(state.Parent, Is.EqualTo(_panel.Handle), "The window was not moved into the panel.");
            Assert.That(state.IsZoomed, Is.True, "The window was not maximised, so PuTTY puts its caption back.");
            Assert.That(state.IsChild, Is.False, "The window was made WS_CHILD, and can never take the keyboard.");
            Assert.That(state.HasCaption, Is.False, "The caption was left on.");
            Assert.That(style & NativeMethods.WS_BORDER, Is.Zero, "The border was left on.");
            Assert.That(style & NativeMethods.WS_THICKFRAME, Is.Zero, "The sizing frame was left on.");
            Assert.That(exStyle & NativeMethods.WS_EX_CLIENTEDGE, Is.Zero, "The sunken edge was left on.");
            Assert.That(exStyle & NativeMethods.WS_EX_WINDOWEDGE, Is.Zero, "The raised edge was left on.");
        });
    }

    [Test]
    public void NoWindowIsRefused()
    {
        Assert.That(() => HostedPuttyWindow.Adopt(IntPtr.Zero, _panel.Handle),
                    Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("hwnd"));
    }

    [Test]
    public void NoPanelIsRefusedAndTheWindowIsLeftAlone()
    {
        Assert.That(() => HostedPuttyWindow.Adopt(_standInPutty.Handle, IntPtr.Zero),
                    Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("parent"));
        Assert.That(HostedPuttyWindow.Describe(_standInPutty.Handle).HasCaption, Is.True,
                    "The window was stripped before the missing panel was noticed.");
    }

    /// <summary>
    /// A panel that has gone by the time PuTTY's window arrives: SetParent fails, and Adopt says
    /// so rather than leaving PuTTY on the desktop while the Tab stays empty.
    /// </summary>
    [Test]
    public void APanelThatNoLongerExistsIsReportedRatherThanIgnored()
    {
        IntPtr gone = _panel.Handle;
        _panel.Dispose();

        Assert.That(() => HostedPuttyWindow.Adopt(_standInPutty.Handle, gone),
                    Throws.InvalidOperationException.With.Message.Contains("SetParent did not take"));
    }

    /// <summary>
    /// WS_CAPTION is two bits, WS_BORDER | WS_DLGFRAME. A window with only a border has no title
    /// bar, and must not be reported as having one.
    /// </summary>
    [Test]
    public void OnlyBothCaptionBitsTogetherAreACaption()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new HostedWindowState(NativeMethods.WS_BORDER, IntPtr.Zero, false).HasCaption, Is.False);
            Assert.That(new HostedWindowState(NativeMethods.WS_CAPTION, IntPtr.Zero, false).HasCaption, Is.True);
        });
    }
}
