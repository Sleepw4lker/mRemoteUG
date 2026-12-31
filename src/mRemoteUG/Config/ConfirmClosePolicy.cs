namespace mRemoteUG.Config;

/// <summary>
/// The "confirm closing connections" setting, decided in one place for exiting the application
/// and closing a single tab.
/// </summary>
internal static class ConfirmClosePolicy
{
    /// <summary>
    /// Whether closing <paramref name="openTabs"/> tabs asks first. Exiting the application also
    /// asks in <see cref="ConfirmCloseMode.Exit"/> mode; closing a tab does not. Closing a
    /// single tab passes 1, so it asks in <see cref="ConfirmCloseMode.All"/> mode only.
    /// </summary>
    internal static bool ShouldConfirmClose(ConfirmCloseMode mode, int openTabs, CloseScope scope)
    {
        return mode switch
        {
            ConfirmCloseMode.All => openTabs > 0,
            ConfirmCloseMode.Multiple => openTabs > 1,
            ConfirmCloseMode.Exit => scope == CloseScope.Application && openTabs > 0,
            _ => false,
        };
    }

    /// <summary>
    /// The mode after "don't ask again": exactly one step down, so answering it while closing a
    /// tab in <see cref="ConfirmCloseMode.All"/> mode still asks before exiting with several open.
    /// </summary>
    internal static ConfirmCloseMode Relaxed(ConfirmCloseMode mode)
    {
        return mode switch
        {
            ConfirmCloseMode.All => ConfirmCloseMode.Multiple,
            ConfirmCloseMode.Multiple => ConfirmCloseMode.Exit,
            ConfirmCloseMode.Exit => ConfirmCloseMode.Never,
            _ => mode,
        };
    }
}
