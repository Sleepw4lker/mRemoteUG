namespace mRemoteUG.App;

/// <summary>
/// What the user chose to do about a startup connections file that exists but could not be read
/// (#463): a cancelled smart card PIN or password prompt, a removed card, a damaged file. There is
/// deliberately no "create a new file": it would replace a file that may be the user's only copy.
/// </summary>
public enum UnreadableStartupFileChoice
{
    /// <summary>Loads the same startup file again, for example after inserting the smart card.</summary>
    TryAgain,

    /// <summary>File &gt; Open: the file chosen is loaded and becomes the startup file.</summary>
    OpenAnotherFile,

    /// <summary>
    /// Runs with an empty connection model that belongs to no file. Nothing is saved until
    /// File &gt; Save As, and the startup file setting is not changed.
    /// </summary>
    StartWithoutConnections,

    /// <summary>Ends the application.</summary>
    Exit,
}
