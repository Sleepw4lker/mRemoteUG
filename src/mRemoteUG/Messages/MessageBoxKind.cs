namespace mRemoteUG.Messages;

/// <summary>Whether, and as what, a message is shown in a message box (ADR-0065).</summary>
public enum MessageBoxKind
{
    /// <summary>No box: the message is in the log and nowhere else.</summary>
    None = 0,

    /// <summary>The failure of something the user just did: opening a Connection, saving by hand.</summary>
    UserAction = 1,

    /// <summary>A problem nobody asked for just now: a failed autosave, connections skipped while loading.</summary>
    Background = 2,
}
