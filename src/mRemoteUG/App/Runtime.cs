using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using mRemoteUG.App.Info;
using mRemoteUG.Connection;
using mRemoteUG.Messages;
using mRemoteUG.Tools;
using mRemoteUG.Tree;
using mRemoteUG.UI;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.TaskDialog;
using mRemoteUG.UI.Window;

namespace mRemoteUG.App;

public static class Runtime
{
    // The one window every Session's Tab is in. Null until FrmMain builds it in its Load handler.
    public static ConnectionWindow? SessionWindow { get; set; }
    public static MessageCollector MessageCollector { get; } = new MessageCollector();
    // Only exists while the tray icon is switched on. Assigned null by both the icon
    // itself and the appearance page when it is switched off, and tested for in four places.
    public static NotificationAreaIcon? NotificationAreaIcon { get; set; }
    public static ConnectionsService ConnectionsService { get; } = new ConnectionsService();

    #region Connections Loading/Saving
    /// <summary>
    /// Asks for a connections file to open and returns its path, or null when the user cancels.
    /// Replaced by tests: the real dialog is modal.
    /// </summary>
    internal static Func<string?> ChooseConnectionsFile = () =>
    {
        using OpenFileDialog loadDialog = DialogFactory.BuildLoadConnectionsDialog();
        return loadDialog.ShowDialog() == DialogResult.OK ? loadDialog.FileName : null;
    };

    /// <summary>
    /// Tells the user that a file they chose could not be opened: the heading names the file,
    /// the explanation is the reason. Replaced by tests: the real dialog is modal and owned by
    /// the main form.
    /// </summary>
    internal static Action<string, string> ShowOpenFailed = (heading, explanation) =>
        CTaskDialog.ShowTaskDialogBox(
            FrmMain.Default,
            GeneralAppInfo.ProductName,
            heading,
            explanation,
            "",
            "",
            "",
            "",
            "",
            ETaskDialogButtons.Ok,
            ESysIcons.Error,
            ESysIcons.Error);

    /// <summary>
    /// Asks what to do about a startup connections file that does not exist, and returns the
    /// index of the button chosen: 0 creates it, 1 opens another file, 2 imports one, 3 exits.
    /// Replaced by tests: the real dialog is modal.
    /// </summary>
    internal static Func<int> AskAboutMissingStartupFile = () =>
    {
        string[] commandButtons =
        {
            Language.ConfigurationCreateNew,
            Language.ConfigurationCustomPath,
            Language.ConfigurationImportFile,
            Language.strMenuExit
        };

        CTaskDialog.ShowTaskDialogBox(
            GeneralAppInfo.ProductName,
            Language.ConnectionFileNotFound,
            "", "", "", "", "",
            string.Join(" | ", commandButtons),
            ETaskDialogButtons.None,
            ESysIcons.Question,
            ESysIcons.Question);
        return CTaskDialog.CommandButtonResult;
    };

    /// <summary>
    /// Asks what to do about a startup connections file that exists but could not be read, and
    /// returns the choice, or null when the dialog was closed without one. Given the file and the
    /// reason it could not be read. Replaced by tests: the real dialog is modal.
    /// </summary>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal static Func<string, string, UnreadableStartupFileChoice?> AskAboutUnreadableStartupFile =
        (connectionFileName, reason) =>
        {
            // In the order of UnreadableStartupFileChoice. No "create a new file": it would
            // replace a file that may be the user's only copy (#463).
            string[] commandButtons =
            {
                Language.strUnreadableStartupFileTryAgain + "\n" + Language.strUnreadableStartupFileTryAgainNote,
                Language.strUnreadableStartupFileOpenAnother + "\n" + Language.strUnreadableStartupFileOpenAnotherNote,
                Language.strUnreadableStartupFileStartWithout + "\n"
                + Language.strUnreadableStartupFileStartWithoutNote,
                Language.strMenuExit
            };

            CTaskDialog.ShowTaskDialogBox(
                FrmMain.Default,
                GeneralAppInfo.ProductName,
                Language.strUnreadableStartupFileHeading,
                string.Format(
                    CultureInfo.CurrentCulture,
                    Language.strUnreadableStartupFileText,
                    connectionFileName,
                    Environment.NewLine,
                    reason),
                "", "", "", "",
                string.Join(" | ", commandButtons),
                ETaskDialogButtons.None,
                ESysIcons.Error,
                ESysIcons.Error);
            int index = CTaskDialog.CommandButtonResult;
            return Enum.IsDefined(typeof(UnreadableStartupFileChoice), index)
                ? (UnreadableStartupFileChoice)index
                : null;
        };

    /// <summary>
    /// Asks whether to save the connections, edited while running without a file, before the
    /// application exits or another file replaces them: Yes, No or Cancel. Replaced by tests: the
    /// real question is a modal message box.
    /// </summary>
    internal static Func<DialogResult> AskSaveBeforeLeavingWithoutFile = () =>
        MessageBox.Show(
            FrmMain.Default,
            Language.strSaveBeforeLeavingWithoutFile,
            Language.strSave,
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Warning);

    /// <summary>
    /// Asks for the file to save the connections as, and returns it, or null when the user
    /// cancels. Replaced by tests: the real dialog is modal.
    /// </summary>
    internal static Func<string?> ChooseSaveAsFile = () =>
    {
        using SaveFileDialog saveAsDialog = DialogFactory.ConnectionsSaveAsDialog();
        return saveAsDialog.ShowDialog(FrmMain.Default) == DialogResult.OK ? saveAsDialog.FileName : null;
    };

    /// <summary>
    /// The "save first?" question while running without a connections file (#463), asked by Exit,
    /// File &gt; Open and File &gt; New when the connections have unsaved edits, as they would ask
    /// about a loaded file. Yes is File &gt; Save As: the file chosen is written and becomes the
    /// startup file, and the unreadable startup file is refused as on every save. No drops the
    /// edits; Cancel, a cancelled Save As dialog, or a Save As that was refused or failed calls
    /// the action off.
    /// </summary>
    /// <param name="service">The service running without a file, or with one.</param>
    /// <param name="action">What is about to happen, for the log.</param>
    /// <returns>Whether the action may go ahead.</returns>
    internal static bool SaveFirstWithoutFile(ConnectionsService service, string action)
    {
        ArgumentNullException.ThrowIfNull(service);

        if (!service.HasUnsavedEditsWithoutFile)
        {
            return true;
        }

        DialogResult answer = AskSaveBeforeLeavingWithoutFile();
        MessageCollector.AddMessage(
            MessageClass.InformationMsg,
            $"Running without a connections file, {action} with unsaved edits: the user answered {answer} to "
            + "\"save first?\"");

        switch (answer)
        {
            case DialogResult.Yes:
                string? file = ChooseSaveAsFile();
                if (file == null)
                {
                    MessageCollector.AddMessage(
                        MessageClass.InformationMsg,
                        $"Save As before {action} cancelled; {action} called off");
                    return false;
                }

                // A refusal or failure has been shown by the save; the edits stay, and so does
                // the application.
                return service.SaveConnectionsAs(file) == ConnectionsSaveResult.Saved;
            case DialogResult.No:
                MessageCollector.AddMessage(
                    MessageClass.InformationMsg,
                    $"Unsaved edits dropped for {action}: running without a connections file");
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Ends the application when the user chooses Exit in that dialog. Replaced by tests: the
    /// real one closes every open form.
    /// </summary>
    internal static Action ExitApplication = Application.Exit;

    /// <summary>
    /// Loads the connections file into <see cref="ConnectionsService"/>.
    /// </summary>
    /// <param name="reason">
    /// How the load was started: at startup, or by the user picking a file in the open-file
    /// dialog. It alone decides how a failure is handled.
    /// </param>
    public static void LoadConnections(ConnectionsLoadReason reason)
    {
        LoadConnections(ConnectionsService, reason);
    }

    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal static void LoadConnections(ConnectionsService service, ConnectionsLoadReason reason)
    {
        if (reason == ConnectionsLoadReason.UserOpen)
        {
            OpenChosenConnectionsFile(service);
            return;
        }

        string connectionFileName = "";

        try
        {
            connectionFileName = ConnectionsService.GetStartupConnectionFileName();
            service.LoadConnections(false, connectionFileName);
        }
        catch (Exception ex)
        {
            if (ex is FileNotFoundException)
            {
                MessageCollector.AddExceptionMessage(
                    string.Format(
                        CultureInfo.CurrentCulture,
                        Language.strConnectionsFileCouldNotBeLoadedNew,
                        connectionFileName),
                    ex,
                    MessageClass.InformationMsg);

                bool answered = false;
                while (!answered)
                {
                    try
                    {
                        bool chosenExit = false;
                        switch (AskAboutMissingStartupFile())
                        {
                            case 0:
                                service.NewConnectionsFile(connectionFileName);
                                break;
                            case 1:
                                LoadConnections(service, ConnectionsLoadReason.UserOpen);
                                break;
                            case 2:
                                service.NewConnectionsFile(connectionFileName);
                                // NewConnectionsFile reports its own failure and returns, leaving
                                // nothing loaded. That lands in the catch below, which reports it
                                // and asks again - as the dereference did before.
                                ConnectionTreeModel model = service.ConnectionTreeModel
                                    ?? throw new InvalidOperationException(
                                        "No connections file is loaded to import into.");
                                Import.ImportFromFile(model.RootNodes[0]);
                                break;
                            case 3:
                                ExitApplication();
                                chosenExit = true;
                                break;
                        }

                        answered = DialogFactory.StartupDialogIsAnswered(
                            chosenExit,
                            service.ConnectionTreeModel != null);
                    }
                    catch (Exception exc)
                    {
                        MessageCollector.AddExceptionMessage(
                            string.Format(
                                CultureInfo.CurrentCulture,
                                Language.strConnectionsFileCouldNotBeLoadedNew,
                                connectionFileName),
                            exc,
                            MessageClass.InformationMsg);
                    }
                }
                return;
            }

            AskAboutUnreadableStartupFileUntilAnswered(service, connectionFileName, ex);
        }
    }

    /// <summary>
    /// The startup file is there but could not be read (#463): a cancelled smart card PIN or
    /// password prompt, a removed card, a damaged file. Asks what to do until a connection model
    /// is loaded or the user chooses Exit, as the missing-file dialog does. Nothing here writes
    /// the file: there is no "create a new file", and Start without connections loads an empty
    /// model that belongs to no file.
    /// </summary>
    private static void AskAboutUnreadableStartupFileUntilAnswered(
        ConnectionsService service,
        string startupFile,
        Exception failure)
    {
        string reason = ReportUnreadableStartupFile(startupFile, failure);

        bool answered = false;
        while (!answered)
        {
            UnreadableStartupFileChoice? choice = AskAboutUnreadableStartupFile(startupFile, reason);
            MessageCollector.AddMessage(
                MessageClass.InformationMsg,
                $"Unreadable startup connections file '{startupFile}': the user chose "
                + $"{choice?.ToString() ?? "nothing (the dialog was closed)"}");

            bool chosenExit = false;
            try
            {
                switch (choice)
                {
                    case UnreadableStartupFileChoice.TryAgain:
                        service.LoadConnections(false, startupFile);
                        break;
                    case UnreadableStartupFileChoice.OpenAnotherFile:
                        OpenChosenConnectionsFile(service);
                        break;
                    case UnreadableStartupFileChoice.StartWithoutConnections:
                        service.StartWithoutConnectionsFile(startupFile);
                        break;
                    case UnreadableStartupFileChoice.Exit:
                        ExitApplication();
                        chosenExit = true;
                        break;
                }
            }
            catch (Exception ex)
            {
                // Try again that failed again, mostly: Open reports its own failures and asks for
                // another file. The dialog comes back with the reason this attempt failed.
                reason = ReportUnreadableStartupFile(startupFile, ex);
            }

            answered = DialogFactory.StartupDialogIsAnswered(chosenExit, service.ConnectionTreeModel != null);
        }
    }

    /// <summary>
    /// Logs why the startup file could not be read, and returns the reason for the dialog. Logged
    /// only: the dialog that follows shows it, and a message box as well would say it twice.
    /// </summary>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    private static string ReportUnreadableStartupFile(string startupFile, Exception failure)
    {
        MessageCollector.AddExceptionMessage(
            string.Format(CultureInfo.CurrentCulture, Language.strConnectionsFileCouldNotBeLoaded, startupFile),
            failure);
        return MiscTools.GetExceptionMessageRecursive(failure);
    }

    /// <summary>
    /// File &gt; Open: asks for a file until one loads or the user cancels. A failure is shown
    /// with its reason and changes nothing: <see cref="Connection.ConnectionsService.LoadConnections"/>
    /// throws before it installs the new model, so the connections in use, the loaded mark that
    /// lets them be saved (#203) and the open sessions stay as they were - also when the file
    /// chosen is the one already open, under any spelling of its path.
    /// </summary>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    private static void OpenChosenConnectionsFile(ConnectionsService service)
    {
        while (true)
        {
            string? chosenFile = ChooseConnectionsFile();
            if (chosenFile == null)
            {
                return;
            }

            try
            {
                service.LoadConnections(false, chosenFile);
                return;
            }
            catch (Exception ex)
            {
                string heading = string.Format(
                    CultureInfo.CurrentCulture,
                    Language.strConnectionsFileCouldNotBeLoaded,
                    chosenFile);
                MessageCollector.AddExceptionMessage(heading, ex);
                ShowOpenFailed(heading, MiscTools.GetExceptionMessageRecursive(ex));
            }
        }
    }
    #endregion
}
