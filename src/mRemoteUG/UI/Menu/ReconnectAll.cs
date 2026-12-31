using mRemoteUG.App;

namespace mRemoteUG.UI.Menu;

/// <summary>
/// File &gt; Reconnect All: closes and reopens every open session.
/// </summary>
internal static class ReconnectAll
{
    /// <summary>Reconnects each of <paramref name="sessions"/>.</summary>
    internal static void Run<TSession>(IEnumerable<TSession> sessions, Action<TSession> reconnect)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(reconnect);

        // One box for every session that does not come back
        using IDisposable oneBox = Runtime.MessageCollector.HoldMessageBoxes();

        // Snapshot every session before closing any: a close removes its Tab and a reopen adds
        // one, and a live enumeration of the Tabs would then skip sessions without an error.
        foreach (TSession session in sessions.ToList())
        {
            reconnect(session);
        }
    }
}
