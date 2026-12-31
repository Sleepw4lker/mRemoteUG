namespace mRemoteUG.App;

/// <summary>
/// How a load of the connections file was started. A failed load is handled by this, never by
/// comparing the file name with the startup file: after any load the open file is the startup
/// file, so the name cannot tell a File &gt; Open apart from startup.
/// </summary>
public enum ConnectionsLoadReason
{
    /// <summary>
    /// The application is starting and loads the startup file. Nothing usable is loaded yet, so
    /// a failure that is not a missing file ends the application.
    /// </summary>
    Startup,

    /// <summary>
    /// The user picks a file in the open-file dialog. A failure says why, keeps whatever is
    /// loaded now and asks again; it never ends the application.
    /// </summary>
    UserOpen,
}
