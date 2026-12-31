using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

#pragma warning disable 169

namespace mRemoteUG.App;

[SuppressMessage("Naming", "CA1707", Justification = "Names mirror the Win32 API.")]
[SuppressMessage("Style", "IDE1006", Justification = "Names mirror the Win32 API.")]
public static class NativeMethods
{
    #region Functions
    /// <summary>
    /// Writes a minidump of a process. On failure the last error is an HRESULT.
    /// </summary>
    [DllImport("dbghelp.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool MiniDumpWriteDump(
        SafeHandle hProcess,
        uint processId,
        SafeHandle hFile,
        MiniDumpType dumpType,
        IntPtr exceptionParam,
        IntPtr userStreamParam,
        IntPtr callbackParam);

    /// <summary>MINIDUMP_TYPE, the values used here. Without any, a dump holds the stacks and modules.</summary>
    [Flags]
    internal enum MiniDumpType : uint
    {
        Normal = 0x0,
        WithHandleData = 0x4,
        WithUnloadedModules = 0x20,
        WithThreadInfo = 0x1000
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern bool AppendMenu(IntPtr hMenu, int uFlags, IntPtr uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern IntPtr FindWindowEx(
        IntPtr parentHandle,
        IntPtr childAfter,
        string? lclassName,
        string? windowTitle);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern IntPtr GetForegroundWindow();

    /// <summary>The window station this process is attached to.</summary>
    /// <remarks>
    /// An interactive logon gets <c>WinSta0</c>. A Windows service gets a station of its own,
    /// named after its account - <c>Service-0x0-3e7197609</c> for LocalSystem. That name is how the
    /// self-test tells the two apart, because what Windows will grant a process differs
    /// between them and DPI awareness is one of the things that differs.
    /// </remarks>
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr GetProcessWindowStation();

    /// <summary>UOI_NAME, for <see cref="GetUserObjectInformation"/>.</summary>
    internal const int UoiName = 2;

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "GetUserObjectInformationW")]
    internal static extern bool GetUserObjectInformation(IntPtr handle, int index,
                                                        char[]? info, int length,
                                                        out int lengthNeeded);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern IntPtr GetSystemMenu(IntPtr hWnd, bool bRevert);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsMenu(IntPtr hMenu);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern bool InsertMenu(
        IntPtr hMenu,
        int uPosition,
        int uFlags,
        IntPtr uIDNewItem,
        string? lpNewItem);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern int IsIconic(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern bool MoveWindow(IntPtr hWnd, int x, int y, int cx, int cy, bool repaint);

    /// <summary>
    /// Reads a window's actual on-screen bounds in physical pixels. Called from a
    /// per-monitor-DPI-aware thread, this is ground truth - unlike <c>GetWindowRect</c> called
    /// by an unaware or system-aware thread, it is not DPI-virtualized. Used to tell whether
    /// <see cref="MoveWindow"/> actually produced the size that was asked for.
    /// </summary>
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern bool PostMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wparam, IntPtr lparam);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, char[] lParam);

    /// <summary>
    /// Sends a message whose lParam points at a RECT, and gives up on a window whose thread is hung.
    /// </summary>
    /// <remarks>
    /// The RECT is passed by reference, so the pointer is to this process's memory. For
    /// WM_DPICHANGED user32 copies it into the receiving process (see HostedPuttyWindow.TellDpi);
    /// do not use this for a message it does not marshal.
    /// </remarks>
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, int msg, IntPtr wParam, ref RECT lParam, uint flags, uint timeoutMs, out IntPtr result);

    /// <summary>SendMessageTimeout: return at once if the receiving thread is hung.</summary>
    internal const uint SMTO_ABORTIFHUNG = 0x0002;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, string lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr SendMessage(
        [In] IntPtr hWnd,
        [In] uint msg,
        [Out] char[] wParam,
        [In] IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    /// <summary>The window with the keyboard focus in the calling thread's input queue.</summary>
    [DllImport("user32.dll")]
    internal static extern IntPtr GetFocus();

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern int ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool IsZoomed(IntPtr hWnd);

    /// <summary>
    /// Whether the window itself has WS_VISIBLE. <see cref="Control.Visible"/> is no substitute:
    /// a form reads Visible = true throughout its Load handler, on screen or not.
    /// </summary>
    [DllImport("user32.dll")]
    internal static extern bool IsWindowVisible(IntPtr hWnd);

    /// <summary>GetParent answers only for WS_CHILD windows; GA_PARENT gives the real parent of any window.</summary>
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

    internal const uint GA_PARENT = 1;

    /// <summary>The top-level window a child belongs to, following parents only, not owners.</summary>
    internal const uint GA_ROOT = 2;

    [DllImport("kernel32.dll")]
    internal static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO info);

    /// <summary>Per-thread input state; hwndFocus is where that thread's keystrokes go.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct GUITHREADINFO
    {
        public int cbSize;
        public uint flags;
        public IntPtr hwndActive;
        public IntPtr hwndFocus;
        public IntPtr hwndCapture;
        public IntPtr hwndMenuOwner;
        public IntPtr hwndMoveSize;
        public IntPtr hwndCaret;
        public int rcCaretLeft, rcCaretTop, rcCaretRight, rcCaretBottom;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern IntPtr WindowFromPoint(Point point);

    [DllImport("user32", ExactSpelling = true, CharSet = CharSet.Ansi, SetLastError = true)]
    internal static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

    [DllImport("user32", ExactSpelling = true, CharSet = CharSet.Ansi, SetLastError = true)]
    internal static extern bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

    #region High DPI
    // Every import in this region is older than the Windows 11 baseline - the newest of
    // them needs 1803 - so none needs a version guard, a probe, or a note saying so.
    /// <summary>
    /// Lets this thread host child windows whose DPI awareness differs from this process's.
    /// </summary>
    /// <remarks>
    /// Needed because PuTTY is a separate process with its own manifest. Under
    /// <see cref="DpiHostingBehavior.Default"/> a window "cannot create or re-parent child
    /// windows with a different DPI_AWARENESS_CONTEXT" - which is exactly what
    /// <see cref="SetParent"/> does in PuttyBase once this process is per-monitor aware.
    /// <para>
    /// The behaviour is fixed when a window is created, not when it is reparented, so this
    /// has to be called before any HWND exists - see ProgramRoot.Main. Calling it just before
    /// SetParent does nothing at all.
    /// </para>
    /// </remarks>
    [DllImport("user32.dll")]
    internal static extern DpiHostingBehavior SetThreadDpiHostingBehavior(DpiHostingBehavior value);

    /// <summary>The DPI a window is being scaled for.</summary>
    [DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(IntPtr hWnd);

    /// <summary>The DPI awareness context a window was created with.</summary>
    [DllImport("user32.dll")]
    internal static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hWnd);

    /// <summary>Reduces a DPI awareness context to the awareness level it stands for.</summary>
    [DllImport("user32.dll")]
    internal static extern DpiAwareness GetAwarenessFromDpiAwarenessContext(IntPtr value);

    /// <summary>The DPI of one monitor, for the requested DPI type.</summary>
    [DllImport("shcore.dll")]
    internal static extern int GetDpiForMonitor(IntPtr hmonitor, MonitorDpiType dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    internal static extern IntPtr MonitorFromPoint(Point pt, uint dwFlags);

    /// <summary>
    /// Reads back a window attribute the desktop window manager owns, so that
    /// <c>--selftest</c> can tell whether a title bar was actually drawn dark.
    /// </summary>
    /// <remarks>
    /// WinForms sets DWMWA_USE_IMMERSIVE_DARK_MODE itself, from Control.SetVisibleCore,
    /// and only as a window becomes visible. Reading it back is the only way to confirm
    /// that from a machine where nobody can look at the window.
    /// </remarks>
    [DllImport("dwmapi.dll")]
    internal static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    /// <summary>DWMWA_USE_IMMERSIVE_DARK_MODE.</summary>
    internal const int DwmwaUseImmersiveDarkMode = 20;

    internal enum MonitorDpiType
    {
        Effective = 0,
        Angular = 1,
        Raw = 2
    }

    public const uint MONITOR_DEFAULTTONEAREST = 2;

    internal enum DpiHostingBehavior
    {
        Invalid = -1,
        Default = 0,
        Mixed = 1
    }

    internal enum DpiAwareness
    {
        Invalid = -1,
        Unaware = 0,
        SystemAware = 1,
        PerMonitorAware = 2
    }
    #endregion

    #region Window styles
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    internal static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    internal static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int X,
        int Y,
        int cx,
        int cy,
        uint uFlags);
    #endregion
    #endregion

    #region Structures
    [StructLayout(LayoutKind.Sequential)]
    internal struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public int flags;
    }

    internal struct WINDOWPLACEMENT
    {
        public uint length;
        public uint flags;
        public uint showCmd;
        public POINT ptMinPosition;
        public POINT ptMaxPosition;
        public RECT rcNormalPosition;
    }

    internal struct POINT
    {
        public int x;
        public int y;
    }

    internal struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;
    }
    #endregion

    #region Helpers
    public static int MAKELONG(int wLow, int wHigh)
    {
        return wLow | wHigh << 16;
    }

    public static int MAKELPARAM(ref int wLow, ref int wHigh)
    {
        return MAKELONG(wLow, wHigh);
    }

    public static int LOWORD(int value)
    {
        return value & 0xFFFF;
    }

    public static int LOWORD(IntPtr value)
    {
        return LOWORD(value.ToInt32());
    }

    public static int HIWORD(int value)
    {
        return value >> 16;
    }

    public static int HIWORD(IntPtr value)
    {
        return HIWORD(value.ToInt32());
    }
    #endregion

    #region Constants
    #region GetWindowLong
    public const int GWL_STYLE = (-16);
    public const int GWL_EXSTYLE = (-20);
    #endregion

    #region AppendMenu / ModifyMenu / DeleteMenu / RemoveMenu
    public const int MF_BYCOMMAND = 0x0;
    public const int MF_BYPOSITION = 0x400;
    public const int MF_STRING = 0x0;
    public const int MF_POPUP = 0x10;
    public const int MF_SEPARATOR = 0x800;
    #endregion

    #region WM_LBUTTONDOWN / WM_LBUTTONUP
    public const int MK_LBUTTON = 0x1;
    #endregion

    #region ShowWindow
    public const uint SW_MAXIMIZE = 3;
    public const uint SW_RESTORE = 9;
    #endregion

    #region SetWindowPos / WM_WINDOWPOSCHANGING / WM_WINDOWPOSCHANGED
    /// <summary>
    /// Retains the current size (ignores the cx and cy parameters).
    /// </summary>
    public const int SWP_NOSIZE = 0x1;

    /// <summary>
    /// Retains the current position (ignores the x and y parameters).
    /// </summary>
    public const int SWP_NOMOVE = 0x2;

    /// <summary>
    /// Does not activate the window. If this flag is not set, the window is activated and moved to the top of either
    /// the topmost or non-topmost group (depending on the setting of the hWndInsertAfter parameter).
    /// </summary>
    public const int SWP_NOACTIVATE = 0x10;
    #endregion

    #region Window Placement Flags (WPF)
    public const uint WPF_RESTORETOMAXIMIZED = 0x2;
    #endregion

    #region WM_ACTIVATE
    /// <summary>
    /// 
    /// </summary>
    public const int WA_INACTIVE = 0x0;

    /// <summary>
    /// 
    /// </summary>
    public const int WA_ACTIVE = 0x1;

    /// <summary>
    /// Sent to both the window being activated and the window being deactivated.
    /// If the windows use the same input queue, the message is sent synchronously, first to the window procedure of the
    /// top-level window being deactivated, then to the window procedure of the top-level window being activated. If the
    /// windows use different input queues, the message is sent asynchronously, so the window is activated immediately.
    /// </summary>
    public const int WA_CLICKACTIVE = 0x2;
    #endregion

    #region Window Messages
    /// <summary>
    /// Sent to both the window being activated and the window being deactivated. If the windows use the same input
    /// queue, the message is sent synchronously, first to the window procedure of the top-level window being
    /// deactivated, then to the window procedure of the top-level window being activated. If the windows use different
    /// input queues, the message is sent asynchronously, so the window is activated immediately.
    /// </summary>
    public const int WM_ACTIVATE = 0x6;

    /// <summary>
    /// Sent when a window belonging to a different application than the active window is about to be activated. The
    /// message is sent to the application whose window is being activated and to the application whose window is being
    /// deactivated.
    /// </summary>
    public const int WM_ACTIVATEAPP = 0x1C;

    /// <summary>
    /// Sent when the cursor is in an inactive window and the user presses a mouse button. The parent window receives
    /// this message only if the child window passes it to the DefWindowProc function.
    /// </summary>
    public const int WM_MOUSEACTIVATE = 0x21;

    /// <summary>
    /// Sent to a window whose size, position, or place in the Z order is about to change as a result of a call to the
    /// SetWindowPos function or another window-management function.
    /// </summary>
    public const int WM_WINDOWPOSCHANGING = 0x46;

    /// <summary>
    /// Sent to a window whose size, position, or place in the Z order has changed as a result of a call to the
    /// SetWindowPos function or another window-management function.
    /// </summary>
    public const int WM_WINDOWPOSCHANGED = 0x47;

    /// <summary>
    /// Posted to the window with the keyboard focus when a nonsystem key is pressed. A nonsystem key is a key that is
    /// pressed when the ALT key is not pressed.
    /// </summary>
    public const int WM_KEYDOWN = 0x100;

    /// <summary>
    /// A window receives this message when the user chooses a command from the Window menu (formerly known as the
    /// system or control menu) or when the user chooses the maximize button, minimize button, restore button, or close
    /// button.
    /// </summary>
    public const int WM_SYSCOMMAND = 0x112;

    /// <summary>
    /// Sent to a top-level window when its DPI changes. LOWORD and HIWORD of wParam are the new X and Y DPI;
    /// lParam points at a RECT, the suggested new window bounds.
    /// </summary>
    public const int WM_DPICHANGED = 0x02E0;

    /// <summary>
    /// Posted to a window when the cursor moves. If the mouse is not captured, the message is posted to the window that
    /// contains the cursor. Otherwise, the message is posted to the window that has captured the mouse.
    /// </summary>
    public const int WM_MOUSEMOVE = 0x200;

    /// <summary>
    /// Posted when the user presses the left mouse button while the cursor is in the client area of a window. If the
    /// mouse is not captured, the message is posted to the window beneath the cursor. Otherwise, the message is posted
    /// to the window that has captured the mouse.
    /// </summary>
    public const int WM_LBUTTONDOWN = 0x201;

    /// <summary>
    /// Posted when the user releases the left mouse button while the cursor is in the client area of a window. If the
    /// mouse is not captured, the message is posted to the window beneath the cursor. Otherwise, the message is posted
    /// to the window that has captured the mouse.
    /// </summary>
    public const int WM_LBUTTONUP = 0x202;

    /// <summary>
    /// Posted when the user presses the right mouse button while the cursor is in the client area of a window. If the
    /// mouse is not captured, the message is posted to the window beneath the cursor. Otherwise, the message is posted
    /// to the window that has captured the mouse.
    /// </summary>
    public const int WM_RBUTTONDOWN = 0x204;

    /// <summary>
    /// Posted when the user releases the right mouse button while the cursor is in the client area of a window. If the
    /// mouse is not captured, the message is posted to the window beneath the cursor. Otherwise, the message is posted
    /// to the window that has captured the mouse.
    /// </summary>
    public const int WM_RBUTTONUP = 0x205;

    /// <summary>
    /// Posted when the user presses the middle mouse button while the cursor is in the client area of a window. If the
    /// mouse is not captured, the message is posted to the window beneath the cursor. Otherwise, the message is posted
    /// to the window that has captured the mouse.
    /// </summary>
    public const int WM_MBUTTONDOWN = 0x207;

    /// <summary>
    /// Posted when the user releases the middle mouse button while the cursor is in the client area of a window. If the
    /// mouse is not captured, the message is posted to the window beneath the cursor. Otherwise, the message is posted
    /// to the window that has captured the mouse.
    /// </summary>
    public const int WM_MBUTTONUP = 0x208;

    /// <summary>
    /// Posted when the user presses the first or second X button while the cursor is in the client area of a window. If
    /// the mouse is not captured, the message is posted to the window beneath the cursor. Otherwise, the message is
    /// posted to the window that has captured the mouse.
    /// </summary>
    public const int WM_XBUTTONDOWN = 0x20B;
    #endregion

    #region Window Styles
    public const int WS_VISIBLE = 0x10000000;
    public const int WS_CHILD = 0x40000000;
    public const int WS_BORDER = 0x800000;
    public const int WS_DLGFRAME = 0x400000;
    public const int WS_CAPTION = WS_BORDER | WS_DLGFRAME;
    public const int WS_THICKFRAME = 0x40000;
    public const int WS_EX_WINDOWEDGE = 0x100;
    public const int WS_EX_CLIENTEDGE = 0x200;
    #endregion

    #endregion
}
