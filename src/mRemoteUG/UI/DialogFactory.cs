using mRemoteUG.App.Info;

namespace mRemoteUG.UI;

public class DialogFactory
{
    public static OpenFileDialog BuildLoadConnectionsDialog()
    {
        return new OpenFileDialog
        {
            Title = "",
            CheckFileExists = true,
            InitialDirectory = ConnectionsFileInfo.DefaultConnectionsPath,
            Filter = Language.strFiltermRemoteXML + @"|*.xml|" + Language.strFilterAll + @"|*.*"
        };
    }

    /// <summary>
    /// Whether a dialog that asks what to do about an unusable startup connection file - a
    /// missing one, or one that could not be read - may close. It may only once a connection
    /// model is loaded, or the user chose Exit: a cancelled open dialog, or a failed create or
    /// load, must ask again, because after startup the application never runs without a
    /// connection model (the main menu's import and export commands rely on it). "Start without
    /// connections" (#463) meets this with an empty model that belongs to no file.
    /// </summary>
    internal static bool StartupDialogIsAnswered(bool chosenExit, bool modelLoaded)
    {
        return chosenExit || modelLoaded;
    }

    /// <summary>
    /// Creates a new dialog that allows the user to select an mRemoteUG
    /// connections file path. Don't forget to dispose the dialog when you
    /// are done!
    /// </summary>
    public static SaveFileDialog ConnectionsSaveAsDialog()
    {
        return new SaveFileDialog
        {
            CheckPathExists = true,
            InitialDirectory = ConnectionsFileInfo.DefaultConnectionsPath,
            FileName = ConnectionsFileInfo.DefaultConnectionsFile,
            OverwritePrompt = true,
            Filter = Language.strFiltermRemoteXML + @"|*.xml|" + Language.strFilterAll + @"|*.*"
        };
    }
}
