using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.UI.Window;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Closes the sessions a test window hosts before the window is disposed, as the application
/// does (#423).
/// </summary>
/// <remarks>
/// In the application, <c>ConnectionWindow</c>'s FormClosing closes every session before the
/// window goes, and closing takes the session off the window's <c>Resize</c>. A window disposed
/// with its session still on it can raise <c>Resize</c> after the RDP control is gone, into a
/// released COM object (#243).
/// </remarks>
internal static class ConnectionWindowSessions
{
    /// <summary>
    /// Closes every session hosted in <paramref name="window"/>'s Tabs, then runs any teardown
    /// still queued, as <c>Connection_FormClosing</c> does. Does nothing for a null window.
    /// </summary>
    public static void CloseAll(ConnectionWindow? window)
    {
        if (window == null)
        {
            return;
        }

        // A snapshot: closing a session removes its Tab.
        ConnectionTabPage[] tabs = window.Pages.Tabs.ToArray();
        foreach (ConnectionTabPage tab in tabs)
        {
            if (tab.Tag is InterfaceControl interfaceControl)
            {
                interfaceControl.Protocol.Close();
            }
        }

        ProtocolBase.DrainQueuedTeardownsNow();
    }
}
