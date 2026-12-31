using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.App.Info;
using mRemoteUG.Connection;
using mRemoteUG.Tree;
using mRemoteUG.UI.Controls;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.TaskDialog;
using mRemoteUG.UI.Window;

namespace mRemoteUG.UI.Menu;

/// <summary>
/// The "..." button in the title bar and everything behind it: one list, as in a browser, instead of
/// the File, View, Tools and Help menus (#504).
/// </summary>
/// <remarks>
/// Only the commands on the connections file as a whole are one level down, so that the list stays
/// short enough to read at a glance.
/// </remarks>
public class AppMenu : ToolStripMenuItem
{
    private ToolStripMenuItem _mMenFileNewConnection;
    private ToolStripMenuItem _mMenFileNewFolder;
    private ToolStripMenuItem _mMenFileDuplicate;
    private ToolStripMenuItem _mMenFileRename;
    private ToolStripMenuItem _mMenFileDelete;
    private ToolStripMenuItem _mMenReconnectAll;
    private ToolStripMenuItem _mMenConnectionFile;
    private ToolStripMenuItem _mMenFileNew;
    private ToolStripMenuItem _mMenFileLoad;
    private ToolStripMenuItem _mMenFileSave;
    private ToolStripMenuItem _mMenFileSaveAs;
    private ToolStripMenuItem _mMenFileImportFromFile;
    private ToolStripMenuItem _mMenFileExport;
    private ToolStripMenuItem _mMenViewFullscreen;
    private ToolStripMenuItem _mMenToolsOptions;
    private ToolStripMenuItem _mMenToolsOpenLogFile;
    private ToolStripMenuItem _mMenInfoAbout;
    private ToolStripMenuItem _mMenFileExit;

    // All three are set by FrmMain.SetMenuDependencies in its Load handler, before the menu can be
    // opened. The designer constructs the menu, so none can be a constructor argument.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ConnectionTreeWindow TreeWindow { get; set; } = null!;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IConnectionInitiator ConnectionInitiator { get; set; } = null!;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public FullscreenHandler FullscreenHandler { get; set; } = null!;

    /// <summary>What Open Log File runs. Replaced by tests, which open no program.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal LogFileOpener LogFile { get; set; } = new LogFileOpener();

    /// <summary>
    /// Whether the connections Tab is selected. The commands for the tree are for a tree the user can
    /// see. Replaced by tests, which have no main window.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<bool> TreeIsShowing { get; set; } =
        () => Runtime.SessionWindow?.Pages.SelectedPage is TreeTabPage;

    public AppMenu()
    {
        Initialize();
        DropDownOpening += (_, _) => UpdateForSelectedNode();
        DropDownClosed += OnDropDownClosed;
    }

    [MemberNotNull(
        nameof(_mMenFileNewConnection), nameof(_mMenFileNewFolder), nameof(_mMenFileDuplicate),
        nameof(_mMenFileRename), nameof(_mMenFileDelete), nameof(_mMenReconnectAll),
        nameof(_mMenConnectionFile), nameof(_mMenFileNew), nameof(_mMenFileLoad), nameof(_mMenFileSave),
        nameof(_mMenFileSaveAs), nameof(_mMenFileImportFromFile), nameof(_mMenFileExport),
        nameof(_mMenViewFullscreen), nameof(_mMenToolsOptions), nameof(_mMenToolsOpenLogFile),
        nameof(_mMenInfoAbout), nameof(_mMenFileExit))]
    private void Initialize()
    {
        _mMenFileNewConnection = new ToolStripMenuItem();
        _mMenFileNewFolder = new ToolStripMenuItem();
        _mMenFileDuplicate = new ToolStripMenuItem();
        _mMenFileRename = new ToolStripMenuItem();
        _mMenFileDelete = new ToolStripMenuItem();
        _mMenReconnectAll = new ToolStripMenuItem();
        _mMenConnectionFile = new ToolStripMenuItem();
        _mMenFileNew = new ToolStripMenuItem();
        _mMenFileLoad = new ToolStripMenuItem();
        _mMenFileSave = new ToolStripMenuItem();
        _mMenFileSaveAs = new ToolStripMenuItem();
        _mMenFileImportFromFile = new ToolStripMenuItem();
        _mMenFileExport = new ToolStripMenuItem();
        _mMenViewFullscreen = new ToolStripMenuItem();
        _mMenToolsOptions = new ToolStripMenuItem();
        _mMenToolsOpenLogFile = new ToolStripMenuItem();
        _mMenInfoAbout = new ToolStripMenuItem();
        _mMenFileExit = new ToolStripMenuItem();

        DropDownItems.AddRange(new ToolStripItem[] {
            _mMenFileNewConnection,
            _mMenFileNewFolder,
            new ToolStripSeparator(),
            _mMenFileRename,
            _mMenFileDuplicate,
            _mMenFileDelete,
            new ToolStripSeparator(),
            _mMenReconnectAll,
            _mMenConnectionFile,
            new ToolStripSeparator(),
            _mMenViewFullscreen,
            new ToolStripSeparator(),
            _mMenToolsOptions,
            _mMenToolsOpenLogFile,
            _mMenInfoAbout,
            new ToolStripSeparator(),
            _mMenFileExit
        });
        Name = "mMenMain";

        _mMenFileNewConnection.Image = Resources.Connection_Add;
        _mMenFileNewConnection.Name = "mMenFileNewConnection";
        _mMenFileNewConnection.ShortcutKeys = Keys.Control | Keys.N;
        _mMenFileNewConnection.Text = Language.strNewConnection;
        _mMenFileNewConnection.Click += MMenFileNewConnection_Click;

        _mMenFileNewFolder.Image = Resources.Folder_Add;
        _mMenFileNewFolder.Name = "mMenFileNewFolder";
        _mMenFileNewFolder.ShortcutKeys = Keys.Control | Keys.Shift | Keys.N;
        _mMenFileNewFolder.Text = Language.strNewFolder;
        _mMenFileNewFolder.Click += MMenFileNewFolder_Click;

        _mMenFileDuplicate.Image = Resources.page_copy;
        _mMenFileDuplicate.Name = "mMenFileDuplicate";
        _mMenFileDuplicate.Text = Language.strDuplicate;
        _mMenFileDuplicate.Click += MMenFileDuplicate_Click;

        _mMenFileRename.Image = Resources.Rename;
        _mMenFileRename.Name = "mMenFileRename";
        _mMenFileRename.Text = Language.strRename;
        _mMenFileRename.Click += MMenFileRename_Click;

        _mMenFileDelete.Image = Resources.Delete;
        _mMenFileDelete.Name = "mMenFileDelete";
        _mMenFileDelete.Text = Language.strDelete;
        _mMenFileDelete.Click += MMenFileDelete_Click;

        _mMenReconnectAll.Image = Resources.Refresh;
        _mMenReconnectAll.Name = "mMenReconnectAll";
        _mMenReconnectAll.Text = Language.strReconnectAllConnections;
        _mMenReconnectAll.Click += MMenReconnectAll_Click;

        _mMenConnectionFile.DropDownItems.AddRange(new ToolStripItem[] {
            _mMenFileNew,
            _mMenFileLoad,
            _mMenFileSave,
            _mMenFileSaveAs,
            new ToolStripSeparator(),
            _mMenFileImportFromFile,
            _mMenFileExport
        });
        _mMenConnectionFile.Name = "mMenConnectionFile";
        _mMenConnectionFile.Text = Language.strMenuConnectionFile;

        _mMenFileNew.Image = Resources.Connections_New;
        _mMenFileNew.Name = "mMenFileNew";
        _mMenFileNew.Text = Language.strMenuNewConnectionFile;
        _mMenFileNew.Click += MMenFileNew_Click;

        _mMenFileLoad.Image = Resources.Connections_Load;
        _mMenFileLoad.Name = "mMenFileLoad";
        _mMenFileLoad.ShortcutKeys = Keys.Control | Keys.O;
        _mMenFileLoad.Text = Language.strMenuOpenConnectionFile;
        _mMenFileLoad.Click += MMenFileLoad_Click;

        _mMenFileSave.Image = Resources.Connections_Save;
        _mMenFileSave.Name = "mMenFileSave";
        _mMenFileSave.ShortcutKeys = Keys.Control | Keys.S;
        _mMenFileSave.Text = Language.strMenuSaveConnectionFile;
        _mMenFileSave.Click += MMenFileSave_Click;

        _mMenFileSaveAs.Image = Resources.Connections_SaveAs;
        _mMenFileSaveAs.Name = "mMenFileSaveAs";
        _mMenFileSaveAs.ShortcutKeys = Keys.Control | Keys.Shift | Keys.S;
        _mMenFileSaveAs.Text = Language.strMenuSaveConnectionFileAs;
        _mMenFileSaveAs.Click += MMenFileSaveAs_Click;

        _mMenFileImportFromFile.Name = "mMenFileImportFromFile";
        _mMenFileImportFromFile.Text = Language.strImportFromFileMenuItem;
        _mMenFileImportFromFile.Click += MMenFileImportFromFile_Click;

        _mMenFileExport.Name = "mMenFileExport";
        _mMenFileExport.Text = Language.strExportToFileMenuItem;
        _mMenFileExport.Click += MMenFileExport_Click;

        _mMenViewFullscreen.Image = Resources.arrow_out;
        _mMenViewFullscreen.Name = "mMenViewFullscreen";
        _mMenViewFullscreen.ShortcutKeys = Keys.F11;
        _mMenViewFullscreen.Text = Language.strMenuFullScreen;
        _mMenViewFullscreen.Checked = Settings.Default.MainFormKiosk;
        _mMenViewFullscreen.Click += MMenViewFullscreen_Click;

        _mMenToolsOptions.Image = Resources.Options;
        _mMenToolsOptions.Name = "mMenToolsOptions";
        _mMenToolsOptions.Text = Language.strMenuOptions;
        _mMenToolsOptions.Click += MMenToolsOptions_Click;

        _mMenToolsOpenLogFile.Image = Resources.Properties;
        _mMenToolsOpenLogFile.Name = "mMenToolsOpenLogFile";
        _mMenToolsOpenLogFile.Text = Language.strMenuOpenLogFile;
        _mMenToolsOpenLogFile.Click += MMenToolsOpenLogFile_Click;

        _mMenInfoAbout.Image = Resources.About;
        _mMenInfoAbout.Name = "mMenInfoAbout";
        _mMenInfoAbout.Text = Language.strMenuAbout;
        _mMenInfoAbout.Click += MMenInfoAbout_Click;

        _mMenFileExit.Image = Resources.Quit;
        _mMenFileExit.Name = "mMenFileExit";
        _mMenFileExit.ShortcutKeys = Keys.Alt | Keys.F4;
        _mMenFileExit.Text = Language.strMenuExit;
        _mMenFileExit.Click += MMenFileExit_Click;
    }

    /// <summary>
    /// Enables and names the commands for the node selected in the connection tree. On a Session's Tab
    /// that node is out of sight, and none of them is offered.
    /// </summary>
    internal void UpdateForSelectedNode()
    {
        bool treeIsShowing = TreeIsShowing();
        TreeNodeType? selectedNodeType =
            treeIsShowing ? TreeWindow.SelectedConnection?.GetTreeNodeType() : null;
        // ReSharper disable once SwitchStatementMissingSomeCases
        switch (selectedNodeType)
        {
            case TreeNodeType.Root:
                _mMenFileNewConnection.Enabled = true;
                _mMenFileNewFolder.Enabled = true;
                _mMenFileDelete.Enabled = false;
                _mMenFileRename.Enabled = true;
                _mMenFileDuplicate.Enabled = false;
                _mMenReconnectAll.Enabled = true;
                _mMenFileDelete.Text = Language.strMenuDelete;
                _mMenFileRename.Text = Language.strMenuRenameFolder;
                _mMenFileDuplicate.Text = Language.strMenuDuplicate;
                _mMenReconnectAll.Text = Language.strMenuReconnectAll;
                break;
            case TreeNodeType.Container:
                _mMenFileNewConnection.Enabled = true;
                _mMenFileNewFolder.Enabled = true;
                _mMenFileDelete.Enabled = true;
                _mMenFileRename.Enabled = true;
                _mMenFileDuplicate.Enabled = true;
                _mMenReconnectAll.Enabled = true;
                _mMenFileDelete.Text = Language.strMenuDeleteFolder;
                _mMenFileRename.Text = Language.strMenuRenameFolder;
                _mMenFileDuplicate.Text = Language.strMenuDuplicateFolder;
                _mMenReconnectAll.Text = Language.strMenuReconnectAll;
                break;
            case TreeNodeType.Connection:
                _mMenFileNewConnection.Enabled = true;
                _mMenFileNewFolder.Enabled = true;
                _mMenFileDelete.Enabled = true;
                _mMenFileRename.Enabled = true;
                _mMenFileDuplicate.Enabled = true;
                _mMenReconnectAll.Enabled = true;
                _mMenFileDelete.Text = Language.strMenuDeleteConnection;
                _mMenFileRename.Text = Language.strMenuRenameConnection;
                _mMenFileDuplicate.Text = Language.strMenuDuplicateConnection;
                _mMenReconnectAll.Text = Language.strMenuReconnectAll;
                break;
            case TreeNodeType.PuttyRoot:
            case TreeNodeType.PuttySession:
                _mMenFileNewConnection.Enabled = false;
                _mMenFileNewFolder.Enabled = false;
                _mMenFileDelete.Enabled = false;
                _mMenFileRename.Enabled = false;
                _mMenFileDuplicate.Enabled = false;
                _mMenReconnectAll.Enabled = true;
                _mMenFileDelete.Text = Language.strMenuDelete;
                _mMenFileRename.Text = Language.strMenuRename;
                _mMenFileDuplicate.Text = Language.strMenuDuplicate;
                _mMenReconnectAll.Text = Language.strMenuReconnectAll;
                break;
            default:
                _mMenFileNewConnection.Enabled = treeIsShowing;
                _mMenFileNewFolder.Enabled = treeIsShowing;
                _mMenFileDelete.Enabled = false;
                _mMenFileRename.Enabled = false;
                _mMenFileDuplicate.Enabled = false;
                _mMenReconnectAll.Enabled = true;
                _mMenFileDelete.Text = Language.strMenuDelete;
                _mMenFileRename.Text = Language.strMenuRename;
                _mMenFileDuplicate.Text = Language.strMenuDuplicate;
                _mMenReconnectAll.Text = Language.strMenuReconnectAll;
                break;
        }
    }

    /// <remarks>
    /// The rules are only worked out as the menu opens. While it is closed the items stay enabled, so
    /// that a shortcut is not refused for a node that was selected before; the command itself checks.
    /// </remarks>
    private void OnDropDownClosed(object? sender, EventArgs eventArgs)
    {
        _mMenFileNewConnection.Enabled = true;
        _mMenFileNewFolder.Enabled = true;
        _mMenFileDelete.Enabled = true;
        _mMenFileRename.Enabled = true;
        _mMenFileDuplicate.Enabled = true;
        _mMenReconnectAll.Enabled = true;
    }

    private void MMenFileNewConnection_Click(object? sender, EventArgs e) =>
        OnTheTree(tree => tree.AddConnection());

    private void MMenFileNewFolder_Click(object? sender, EventArgs e) =>
        OnTheTree(tree => tree.AddFolder());

    /// <summary>
    /// Runs a command that changes the tree, if the tree is showing. A shortcut gets here on a
    /// Session's Tab as well.
    /// </summary>
    private void OnTheTree(Action<ConnectionTree> command)
    {
        if (TreeIsShowing())
        {
            command(TreeWindow.ConnectionTree);
        }
    }

    private void MMenFileNew_Click(object? sender, EventArgs e)
    {
        // Running without a connections file, unsaved edits are asked about first (#463).
        if (!Runtime.SaveFirstWithoutFile(Runtime.ConnectionsService, "New Connection File"))
        {
            return;
        }

        using (SaveFileDialog saveFileDialog = DialogFactory.ConnectionsSaveAsDialog())
        {
            if (saveFileDialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            Runtime.ConnectionsService.NewConnectionsFile(saveFileDialog.FileName);
        }
    }

    private void MMenFileLoad_Click(object? sender, EventArgs e)
    {
        if (Runtime.ConnectionsService.IsConnectionsFileLoaded)
        {
            DialogResult msgBoxResult = MessageBox.Show(
                Language.strSaveConnectionsFileBeforeOpeningAnother,
                Language.strSave,
                MessageBoxButtons.YesNoCancel);
            if (!SaveFirstAllowsTheOpen(msgBoxResult, Runtime.ConnectionsService))
            {
                return;
            }
        }
        else if (!Runtime.SaveFirstWithoutFile(Runtime.ConnectionsService, "Open Connection File"))
        {
            // Running without a connections file, with unsaved edits (#463): Yes is Save As.
            return;
        }

        Runtime.LoadConnections(ConnectionsLoadReason.UserOpen);
    }

    /// <summary>
    /// Acts on the answer to "save the current connections file before loading another?", and
    /// says whether the open may go ahead.
    /// </summary>
    /// <param name="answer">Yes saves first, No opens without saving, Cancel does not open.</param>
    /// <param name="connectionsService">The service that saves the current file.</param>
    internal static bool SaveFirstAllowsTheOpen(DialogResult answer, ConnectionsService connectionsService)
    {
        ArgumentNullException.ThrowIfNull(connectionsService);

        switch (answer)
        {
            case DialogResult.Yes:
                // A save that failed has said so; opening another file now would replace the
                // edits it could not write, so the current file stays open.
                return connectionsService.SaveConnections(byHand: true) != ConnectionsSaveResult.Failed;
            case DialogResult.Cancel:
                return false;
            default:
                return true;
        }
    }

    private void MMenFileSave_Click(object? sender, EventArgs e)
    {
        Runtime.ConnectionsService.SaveConnectionsAsync(byHand: true);
    }

    private void MMenFileSaveAs_Click(object? sender, EventArgs e)
    {
        using (SaveFileDialog saveFileDialog = DialogFactory.ConnectionsSaveAsDialog())
        {
            if (saveFileDialog.ShowDialog(FrmMain.Default) != DialogResult.OK)
            {
                return;
            }

            // A failure has been reported by the save; the startup file stays as it was.
            Runtime.ConnectionsService.SaveConnectionsAs(saveFileDialog.FileName);
        }
    }

    private void MMenFileDelete_Click(object? sender, EventArgs e) =>
        OnTheTree(tree => tree.DeleteSelectedNode());

    private void MMenFileRename_Click(object? sender, EventArgs e) =>
        OnTheTree(tree => tree.RenameSelectedNode());

    private void MMenFileDuplicate_Click(object? sender, EventArgs e) =>
        OnTheTree(tree => tree.DuplicateSelectedNode());

    private void MMenReconnectAll_Click(object? sender, EventArgs e)
    {
        if (Runtime.SessionWindow == null)
        {
            return;
        }

        ReconnectAll.Run(
            Runtime.SessionWindow.Pages.Tabs
                .Select(tab => tab.Tag)
                .OfType<InterfaceControl>(),
            session =>
            {
                session.Protocol.Close();
                ConnectionInitiator.OpenConnection(session.Info, ConnectionInfo.Force.DoNotJump);
            });
    }

    private void MMenFileImportFromFile_Click(object? sender, EventArgs e)
    {
        Import.ImportFromFile(Import.DestinationFor(TreeWindow.SelectedConnection, LoadedConnectionTreeModel()));
    }

    private void MMenFileExport_Click(object? sender, EventArgs e)
    {
        Export.ExportToFile(AppWindows.TreeForm.SelectedConnection, Runtime.ConnectionsService.ConnectionTreeModel);
    }

    // Null only before the first connection file has loaded. The import threw a
    // NullReferenceException then; this throws the same way, with a message that says why.
    private static ConnectionTreeModel LoadedConnectionTreeModel() =>
        Runtime.ConnectionsService.ConnectionTreeModel
        ?? throw new InvalidOperationException("No connection file is loaded.");

    private void MMenFileExit_Click(object? sender, EventArgs e)
    {
        Shutdown.Quit();
    }

    private void MMenViewFullscreen_Click(object? sender, EventArgs e)
    {
        FullscreenHandler.Value = !FullscreenHandler.Value;
        _mMenViewFullscreen.Checked = FullscreenHandler.Value;
    }

    private void MMenToolsOptions_Click(object? sender, EventArgs e)
    {
        try
        {
            using (var optionsForm = new OptionsForm())
            {
                optionsForm.ShowDialog(FrmMain.Default);
            }
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("Showing the options dialog failed.", ex);
        }
    }

    private void MMenToolsOpenLogFile_Click(object? sender, EventArgs e)
    {
        LogFile.Open();
    }

    /// <summary>
    /// Shows what this is, which version it is, and whose work it is built on.
    /// </summary>
    /// <remarks>
    /// This used to be a window of its own - a black logo banner, four labels and two
    /// scrolling document viewers reading CREDITS.TXT and CHANGELOG.TXT, laid out by hand in
    /// a 1117x705 design. Both files are still installed beside the executable for anyone who
    /// wants them; what the dialog itself needs to say is a few lines and an expander, and
    /// the task dialog Windows provides says them without a layout to maintain.
    /// <para>
    /// The text is <see cref="AboutText"/> rather than literals here, so it can be asserted
    /// without showing a modal dialog.
    /// </para>
    /// </remarks>
    private void MMenInfoAbout_Click(object? sender, EventArgs e)
    {
        CTaskDialog.MessageBox(
            FrmMain.Default,
            Language.strAbout,
            GeneralAppInfo.ProductName,
            AboutText.Content,
            AboutText.Credits,
            Language.strLabelReleasedUnderGPL,
            "",
            ETaskDialogButtons.Ok,
            ESysIcons.Information,
            ESysIcons.Information);
    }
}
