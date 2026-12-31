using System.Runtime.InteropServices;

using mRemoteUG.App;

using Message = System.Windows.Forms.Message;

namespace mRemoteUG.UI.TitleBar;

/// <summary>
/// Gives a form the area of its title bar, keeping its normal window style (ADR-0063).
/// </summary>
/// <remarks>
/// The style stays, so Windows still resizes, snaps, animates and shadows the window. Only the top
/// of the non-client area is taken away; the left, right and bottom resize borders are Windows'
/// own. The strip then says which part of itself is caption and which is a window button.
/// <para>
/// Has to exist before the form's window does: <c>WM_NCCALCSIZE</c> comes with its creation.
/// </para>
/// </remarks>
internal sealed class TitleBarFrame
{
    internal delegate void MessageHandler(ref Message m);

    /// <summary>What an auto-hide taskbar needs left free to notice the mouse. Not scaled with the DPI.</summary>
    private const int AutoHideTaskbarGap = 2;

    private readonly Form _form;

    internal TitleBarFrame(Form form)
    {
        _form = form;
        // The strip leaves out the window buttons in full screen. From there back to maximized the
        // window need not change its width, so nothing else would lay the strip out again.
        form.StyleChanged += (_, _) => Strip?.RefreshMetrics();
    }

    internal TitleBarStrip? Strip { get; set; }

    /// <summary>False in full screen, where the window has no frame to change.</summary>
    private bool HasFrame => _form.FormBorderStyle != FormBorderStyle.None;

    /// <summary>
    /// What to take off the window height WinForms computes from a client height: it adds a
    /// caption this window does not have.
    /// </summary>
    internal int ExtraHeight(int dpi) =>
        HasFrame ? TitleBarNative.CaptionHeight(dpi) + TitleBarNative.FrameHeight(dpi) : 0;

    /// <returns>True when the message is answered and must go no further.</returns>
    internal bool HandleMessage(ref Message m, MessageHandler baseWndProc)
    {
        switch (m.Msg)
        {
            case TitleBarNative.WM_NCCALCSIZE when HasFrame:
                CalculateClientArea(ref m, baseWndProc);
                return true;

            case TitleBarNative.WM_NCHITTEST:
                baseWndProc(ref m);
                if (m.Result == TitleBarNative.HTCLIENT && Strip != null)
                {
                    m.Result = Strip.HitTest(TitleBarNative.PointFrom(m.LParam));
                }

                return true;

            case TitleBarNative.WM_NCMOUSEMOVE:
                TitleBarNative.TrackNonClientLeave(m.HWnd);
                Strip?.SetHotButton((int)m.WParam);
                return false;

            case TitleBarNative.WM_NCMOUSELEAVE:
                Strip?.LeaveButtons();
                return false;

            // DefWindowProc answers a press on a button by tracking it itself, and draws the
            // buttons of the classic theme while it does. So the presses never reach it.
            case TitleBarNative.WM_NCLBUTTONDOWN or TitleBarNative.WM_NCLBUTTONDBLCLK
                when TitleBarStrip.IsWindowButton((int)m.WParam):
                Strip?.PressButton((int)m.WParam);
                m.Result = IntPtr.Zero;
                return true;

            case TitleBarNative.WM_NCLBUTTONUP when TitleBarStrip.IsWindowButton((int)m.WParam):
                if (Strip?.ReleaseButton((int)m.WParam) == true)
                {
                    RunButton((int)m.WParam);
                }

                m.Result = IntPtr.Zero;
                return true;

            // Measured: DefWindowProc opens no system menu for this window on a right-click, though
            // it does for Alt+Space. The press is kept from it as well, as it waits there for the
            // release.
            case TitleBarNative.WM_NCRBUTTONDOWN when m.WParam == TitleBarNative.HTCAPTION:
                m.Result = IntPtr.Zero;
                return true;

            case TitleBarNative.WM_NCRBUTTONUP when m.WParam == TitleBarNative.HTCAPTION:
                int command = TitleBarNative.ChooseFromSystemMenu(
                    m.HWnd, TitleBarNative.PointFrom(m.LParam), NativeMethods.IsZoomed(m.HWnd));
                if (command != 0)
                {
                    NativeMethods.PostMessage(m.HWnd, NativeMethods.WM_SYSCOMMAND, command, IntPtr.Zero);
                }

                m.Result = IntPtr.Zero;
                return true;

            default:
                return false;
        }
    }

    /// <summary>Does what a window button does, through the same command as Windows' own.</summary>
    internal void RunButton(int button)
    {
        int command = button switch
        {
            TitleBarNative.HTMINBUTTON => TitleBarNative.SC_MINIMIZE,
            TitleBarNative.HTMAXBUTTON => _form.WindowState == FormWindowState.Maximized
                ? TitleBarNative.SC_RESTORE
                : TitleBarNative.SC_MAXIMIZE,
            _ => TitleBarNative.SC_CLOSE
        };
        // A minimized window hears no more of the mouse, and would come back with the button lit.
        Strip?.SetHotButton(TitleBarNative.HTNOWHERE);
        NativeMethods.PostMessage(_form.Handle, NativeMethods.WM_SYSCOMMAND, command, IntPtr.Zero);
    }

    /// <remarks>
    /// Windows takes caption and borders off the proposed rectangle; the top is then put back.
    /// A maximised window is larger than the monitor by its resize border on every side, so
    /// there the border has to stay off, or the strip would start above the screen.
    /// The rectangle is the first thing at lParam whether wParam is TRUE or FALSE.
    /// </remarks>
    private static void CalculateClientArea(ref Message m, MessageHandler baseWndProc)
    {
        int top = Marshal.PtrToStructure<NativeMethods.RECT>(m.LParam).top;
        baseWndProc(ref m);

        NativeMethods.RECT client = Marshal.PtrToStructure<NativeMethods.RECT>(m.LParam);
        client.top = top;
        if (NativeMethods.IsZoomed(m.HWnd))
        {
            client.top += TitleBarNative.FrameHeight((int)NativeMethods.GetDpiForWindow(m.HWnd));
            LeaveRoomForAutoHideTaskbar(ref client, m.HWnd);
        }

        Marshal.StructureToPtr(client, m.LParam, false);
    }

    /// <remarks>
    /// Windows does this for a window with its own title bar. One that covers the whole monitor is
    /// taken for a full screen window, and the hidden taskbar no longer comes up at its edge.
    /// </remarks>
    private static void LeaveRoomForAutoHideTaskbar(ref NativeMethods.RECT client, IntPtr hwnd)
    {
        switch (TitleBarNative.AutoHideTaskbarEdge(Screen.FromHandle(hwnd).Bounds))
        {
            case AnchorStyles.Left:
                client.left += AutoHideTaskbarGap;
                break;
            case AnchorStyles.Top:
                client.top += AutoHideTaskbarGap;
                break;
            case AnchorStyles.Right:
                client.right -= AutoHideTaskbarGap;
                break;
            case AnchorStyles.Bottom:
                client.bottom -= AutoHideTaskbarGap;
                break;
        }
    }
}
