namespace mRemoteUG.Config;

/// <summary>
/// What a close covers, for <see cref="ConfirmClosePolicy.ShouldConfirmClose"/>.
/// </summary>
public enum CloseScope
{
    /// <summary>Exiting the application, closing every tab.</summary>
    Application,

    /// <summary>Closing a single tab.</summary>
    Tab,
}
