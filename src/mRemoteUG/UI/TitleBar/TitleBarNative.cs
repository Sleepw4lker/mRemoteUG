using System.Runtime.InteropServices;

using mRemoteUG.App;

namespace mRemoteUG.UI.TitleBar;

/// <summary>The window messages, hit-test codes and calls that only the title bar uses.</summary>
internal static class TitleBarNative
{
    internal const int WM_NCCALCSIZE = 0x0083;
    internal const int WM_NCHITTEST = 0x0084;
    internal const int WM_NCMOUSEMOVE = 0x00A0;
    internal const int WM_NCLBUTTONDOWN = 0x00A1;
    internal const int WM_NCLBUTTONUP = 0x00A2;
    internal const int WM_NCLBUTTONDBLCLK = 0x00A3;
    internal const int WM_NCRBUTTONDOWN = 0x00A4;
    internal const int WM_NCRBUTTONUP = 0x00A5;
    internal const int WM_NCMOUSELEAVE = 0x02A2;

    internal const int HTTRANSPARENT = -1;
    internal const int HTNOWHERE = 0;
    internal const int HTCLIENT = 1;
    internal const int HTCAPTION = 2;
    internal const int HTMINBUTTON = 8;
    internal const int HTMAXBUTTON = 9;
    internal const int HTTOP = 12;
    internal const int HTTOPLEFT = 13;
    internal const int HTTOPRIGHT = 14;
    internal const int HTCLOSE = 20;

    private const int SC_SIZE = 0xF000;
    private const int SC_MOVE = 0xF010;
    internal const int SC_MINIMIZE = 0xF020;
    internal const int SC_MAXIMIZE = 0xF030;
    internal const int SC_CLOSE = 0xF060;
    internal const int SC_RESTORE = 0xF120;

    private const int SM_CYCAPTION = 4;
    private const int SM_CYSIZEFRAME = 33;
    private const int SM_CXPADDEDBORDER = 92;
    private const uint TME_LEAVE = 0x02;
    private const uint TME_NONCLIENT = 0x10;
    private const uint MF_GRAYED = 0x01;
    private const uint TPM_RETURNCMD = 0x0100;
    private const uint ABM_GETSTATE = 0x04;
    private const uint ABM_GETAUTOHIDEBAREX = 0x0B;
    private const int ABS_AUTOHIDE = 0x01;

    /// <summary>The height of the resize border above the caption.</summary>
    internal static int FrameHeight(int dpi) =>
        GetSystemMetricsForDpi(SM_CYSIZEFRAME, (uint)dpi) + GetSystemMetricsForDpi(SM_CXPADDEDBORDER, (uint)dpi);

    internal static int CaptionHeight(int dpi) => GetSystemMetricsForDpi(SM_CYCAPTION, (uint)dpi);

    /// <summary>Asks for WM_NCMOUSELEAVE, which Windows does not send unasked.</summary>
    internal static void TrackNonClientLeave(IntPtr hwnd)
    {
        var track = new TRACKMOUSEEVENT
        {
            Size = (uint)Marshal.SizeOf<TRACKMOUSEEVENT>(),
            Flags = TME_LEAVE | TME_NONCLIENT,
            Window = hwnd
        };
        TrackMouseEvent(ref track);
    }

    /// <summary>The edge of a monitor on which a taskbar hides itself, or null.</summary>
    internal static AnchorStyles? AutoHideTaskbarEdge(Rectangle monitor)
    {
        APPBARDATA data = NewAppBarData();
        if ((SHAppBarMessage(ABM_GETSTATE, ref data).ToInt64() & ABS_AUTOHIDE) == 0)
        {
            return null;
        }

        // In the order of ABE_LEFT, ABE_TOP, ABE_RIGHT and ABE_BOTTOM.
        AnchorStyles[] edges = [AnchorStyles.Left, AnchorStyles.Top, AnchorStyles.Right, AnchorStyles.Bottom];
        for (uint edge = 0; edge < edges.Length; edge++)
        {
            data = NewAppBarData();
            data.Edge = edge;
            data.Bounds = new NativeMethods.RECT
            {
                left = monitor.Left,
                top = monitor.Top,
                right = monitor.Right,
                bottom = monitor.Bottom
            };
            if (SHAppBarMessage(ABM_GETAUTOHIDEBAREX, ref data) != IntPtr.Zero)
            {
                return edges[edge];
            }
        }

        return null;
    }

    /// <summary>Shows the window's system menu, and returns the chosen command, or 0.</summary>
    /// <remarks>
    /// The items for the window's state are set here: Windows does that only when it opens the menu.
    /// </remarks>
    internal static int ChooseFromSystemMenu(IntPtr hwnd, Point location, bool maximized)
    {
        IntPtr menu = GetSystemMenu(hwnd, false);
        Enable(SC_RESTORE, maximized);
        Enable(SC_MOVE, !maximized);
        Enable(SC_SIZE, !maximized);
        Enable(SC_MAXIMIZE, !maximized);
        return TrackPopupMenuEx(menu, TPM_RETURNCMD, location.X, location.Y, hwnd, IntPtr.Zero);

        void Enable(int command, bool enabled) =>
            _ = EnableMenuItem(menu, (uint)command, enabled ? 0 : MF_GRAYED);
    }

    /// <summary>A point packed into an lParam. Signed: monitors left of the primary are negative.</summary>
    internal static Point PointFrom(IntPtr lParam)
    {
        long value = lParam.ToInt64();
        return new Point(unchecked((short)value), unchecked((short)(value >> 16)));
    }

    private static APPBARDATA NewAppBarData() => new() { Size = (uint)Marshal.SizeOf<APPBARDATA>() };

    [StructLayout(LayoutKind.Sequential)]
    private struct TRACKMOUSEEVENT
    {
        public uint Size;
        public uint Flags;
        public IntPtr Window;
        public uint HoverTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public uint Size;
        public IntPtr Window;
        public uint CallbackMessage;
        public uint Edge;
        public NativeMethods.RECT Bounds;
        public IntPtr Parameter;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT lpEventTrack);

    [DllImport("user32.dll")]
    private static extern IntPtr GetSystemMenu(IntPtr hWnd, [MarshalAs(UnmanagedType.Bool)] bool bRevert);

    [DllImport("user32.dll")]
    private static extern int EnableMenuItem(IntPtr hMenu, uint uIDEnableItem, uint uEnable);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(IntPtr hMenu, uint uFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);

    [DllImport("shell32.dll")]
    private static extern IntPtr SHAppBarMessage(uint message, ref APPBARDATA data);
}
