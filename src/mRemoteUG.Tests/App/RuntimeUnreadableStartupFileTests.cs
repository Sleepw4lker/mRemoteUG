using System.Collections.Specialized;
using System.Diagnostics;

using mRemoteUG.App;
using mRemoteUG.Config.Connections;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol.SSH;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.App;

/// <summary>
/// #463: a startup connections file that exists but cannot be read - a cancelled smart card PIN
/// or password prompt, a removed card, a damaged file - used to end the application. The user is
/// now asked: Try again, Open another file, Start without connections, or Exit. Whatever the
/// answer, the unreadable file is never written to.
/// </summary>
/// <remarks>
/// The unreadable file here is a damaged one, or a password file whose prompt is cancelled. Both
/// reach the dialog as a load that throws, as a cancelled PIN does (ADR-0056).
/// </remarks>
[NonParallelizable]
public class RuntimeUnreadableStartupFileTests
{
    private const string NotXml = "this is not XML";

    // Snapshots taken by Setup and put back by Teardown: a load writes the first two, the
    // autosave test turns the third on, and the seams are process-wide.
    private bool _loadFromCustomLocation;
    private string _customPath = null!;
    private bool _saveAfterEveryEdit;
    private Func<string?> _chooseConnectionsFile = null!;
    private Action<string, string> _showOpenFailed = null!;
    private Func<string, string, UnreadableStartupFileChoice?> _askAboutUnreadableStartupFile = null!;
    private Func<int> _askAboutMissingStartupFile = null!;
    private Action _exitApplication = null!;
    private Func<DialogResult> _askSaveBeforeLeavingWithoutFile = null!;
    private Func<string?> _chooseSaveAsFile = null!;

    private string _directory = null!;
    private string _unreadableFile = null!;
    private byte[] _unreadableBytes = null!;
    private DateTime _unreadableWritten;

    private readonly Queue<string?> _chosenFiles = new Queue<string?>();
    private readonly Queue<Func<UnreadableStartupFileChoice?>> _answers =
        new Queue<Func<UnreadableStartupFileChoice?>>();
    private readonly List<(string File, string Reason)> _asked = new List<(string File, string Reason)>();
    private int _openDialogsShown;
    private int _missingFileAsked;
    private int _exits;
    private readonly Queue<DialogResult> _saveFirstAnswers = new Queue<DialogResult>();
    private readonly Queue<string?> _saveAsFiles = new Queue<string?>();
    private int _saveFirstAsked;
    private int _saveAsDialogsShown;

    [SetUp]
    public void Setup()
    {
        _loadFromCustomLocation = Settings.Default.LoadConsFromCustomLocation;
        _customPath = Settings.Default.CustomConsPath;
        _saveAfterEveryEdit = Settings.Default.SaveConnectionsAfterEveryEdit;
        _chooseConnectionsFile = Runtime.ChooseConnectionsFile;
        _showOpenFailed = Runtime.ShowOpenFailed;
        _askAboutUnreadableStartupFile = Runtime.AskAboutUnreadableStartupFile;
        _askAboutMissingStartupFile = Runtime.AskAboutMissingStartupFile;
        _exitApplication = Runtime.ExitApplication;
        _askSaveBeforeLeavingWithoutFile = Runtime.AskSaveBeforeLeavingWithoutFile;
        _chooseSaveAsFile = Runtime.ChooseSaveAsFile;
        _saveFirstAnswers.Clear();
        _saveAsFiles.Clear();
        _saveFirstAsked = 0;
        _saveAsDialogsShown = 0;

        string anyFile = FileTestHelpers.NewTempFilePath(".xml");
        // NewTempFilePath returns a file inside a directory it has just created.
        _directory = Path.GetDirectoryName(anyFile)!;
        _unreadableFile = Path.Combine(_directory, "unreadable.xml");

        _chosenFiles.Clear();
        _answers.Clear();
        _asked.Clear();
        _openDialogsShown = 0;
        _missingFileAsked = 0;
        _exits = 0;

        // An empty queue answers Cancel, so a test that asks too often ends rather than hangs.
        Runtime.ChooseConnectionsFile = () =>
        {
            _openDialogsShown++;
            return _chosenFiles.Count > 0 ? _chosenFiles.Dequeue() : null;
        };
        Runtime.ShowOpenFailed = (_, _) => { };
        // An empty queue answers Exit, for the same reason.
        Runtime.AskAboutUnreadableStartupFile = (file, reason) =>
        {
            _asked.Add((file, reason));
            return _answers.Count > 0 ? _answers.Dequeue()() : UnreadableStartupFileChoice.Exit;
        };
        Runtime.AskAboutMissingStartupFile = () =>
        {
            _missingFileAsked++;
            return 3;
        };
        Runtime.ExitApplication = () => _exits++;
        // An empty queue answers No, and a Save As dialog with nothing queued is cancelled.
        Runtime.AskSaveBeforeLeavingWithoutFile = () =>
        {
            _saveFirstAsked++;
            return _saveFirstAnswers.Count > 0 ? _saveFirstAnswers.Dequeue() : DialogResult.No;
        };
        Runtime.ChooseSaveAsFile = () =>
        {
            _saveAsDialogsShown++;
            return _saveAsFiles.Count > 0 ? _saveAsFiles.Dequeue() : null;
        };
    }

    [TearDown]
    public void Teardown()
    {
        // An autosave still writing would hold the directory open.
        lock (ConnectionsService.SaveLockForTests)
        {
        }

        Runtime.ChooseConnectionsFile = _chooseConnectionsFile;
        Runtime.ShowOpenFailed = _showOpenFailed;
        Runtime.AskAboutUnreadableStartupFile = _askAboutUnreadableStartupFile;
        Runtime.AskAboutMissingStartupFile = _askAboutMissingStartupFile;
        Runtime.ExitApplication = _exitApplication;
        Runtime.AskSaveBeforeLeavingWithoutFile = _askSaveBeforeLeavingWithoutFile;
        Runtime.ChooseSaveAsFile = _chooseSaveAsFile;
        Settings.Default.LoadConsFromCustomLocation = _loadFromCustomLocation;
        Settings.Default.CustomConsPath = _customPath;
        Settings.Default.SaveConnectionsAfterEveryEdit = _saveAfterEveryEdit;
        FileTestHelpers.DeleteDirectory(_directory);
    }

    /// <summary>
    /// The dialog names the file and says why it could not be read, in the words of the load
    /// failure (#463, constraint 6), and only Exit ends the application.
    /// </summary>
    [Test]
    public void AnUnreadableStartupFileAsksWhatToDoAndSaysWhy()
    {
        UnreadableStartupFile();
        string reason = ReasonItFailsToLoad(_unreadableFile);
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        _answers.Enqueue(() => UnreadableStartupFileChoice.Exit);

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Has.Count.EqualTo(1));
            Assert.That(_asked[0].File, Is.EqualTo(_unreadableFile));
            Assert.That(_asked[0].Reason, Does.Contain(reason));
            Assert.That(_exits, Is.EqualTo(1));
            Assert.That(_missingFileAsked, Is.Zero, "The file is there: no offer to create it.");
            Assert.That(service.ConnectionTreeModel, Is.Null);
            AssertUnreadableFileUntouched();
        });
    }

    [Test]
    public void TryAgainThatSucceedsLoadsTheStartupFile()
    {
        string valid = ValidFile("valid.xml");
        UnreadableStartupFile();
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        // The card is inserted, so to speak, while the dialog is up.
        _answers.Enqueue(() =>
        {
            File.Copy(valid, _unreadableFile, overwrite: true);
            return UnreadableStartupFileChoice.TryAgain;
        });

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Has.Count.EqualTo(1), "Not asked again once the file loads.");
            Assert.That(service.ConnectionTreeModel, Is.Not.Null);
            Assert.That(service.IsConnectionsFileLoaded, Is.True);
            Assert.That(service.ConnectionFileName, Is.EqualTo(_unreadableFile));
            Assert.That(_exits, Is.Zero);
            Assert.That(_openDialogsShown, Is.Zero);
        });
    }

    [Test]
    public void TryAgainThatFailsAgainAsksAgainWithTheNewReason()
    {
        UnreadableStartupFile();
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        const string stillDamaged = "<still not a connections file";
        _answers.Enqueue(() =>
        {
            File.WriteAllText(_unreadableFile, stillDamaged);
            _unreadableBytes = File.ReadAllBytes(_unreadableFile);
            _unreadableWritten = File.GetLastWriteTimeUtc(_unreadableFile);
            return UnreadableStartupFileChoice.TryAgain;
        });
        _answers.Enqueue(() => UnreadableStartupFileChoice.Exit);

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        string secondReason = ReasonItFailsToLoad(_unreadableFile);
        Assert.Multiple(() =>
        {
            Assert.That(_asked, Has.Count.EqualTo(2), "Asked again after the failed retry.");
            Assert.That(_asked[1].Reason, Does.Contain(secondReason));
            Assert.That(_asked[1].Reason, Is.Not.EqualTo(_asked[0].Reason));
            Assert.That(_exits, Is.EqualTo(1));
            Assert.That(service.ConnectionTreeModel, Is.Null);
            AssertUnreadableFileUntouched();
        });
    }

    /// <summary>Open, as File &gt; Open always does, makes the file opened the startup file (#443).</summary>
    [Test]
    public void OpenAnotherFileLoadsItAndMakesItTheStartupFile()
    {
        string other = ValidFile("other.xml");
        UnreadableStartupFile();
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        _chosenFiles.Enqueue(other);
        _answers.Enqueue(() => UnreadableStartupFileChoice.OpenAnotherFile);

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Has.Count.EqualTo(1));
            Assert.That(_openDialogsShown, Is.EqualTo(1));
            Assert.That(service.ConnectionFileName, Is.EqualTo(other));
            Assert.That(service.IsConnectionsFileLoaded, Is.True);
            Assert.That(ConnectionsService.GetStartupConnectionFileName(), Is.EqualTo(other));
            Assert.That(_exits, Is.Zero);
            AssertUnreadableFileUntouched();
        });
    }

    [Test]
    public void OpenAnotherFileThatIsCancelledAsksAgain()
    {
        UnreadableStartupFile();
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        _answers.Enqueue(() => UnreadableStartupFileChoice.OpenAnotherFile);
        _answers.Enqueue(() => UnreadableStartupFileChoice.Exit);

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Has.Count.EqualTo(2), "Nothing loaded, so asked again.");
            Assert.That(_openDialogsShown, Is.EqualTo(1));
            Assert.That(_exits, Is.EqualTo(1));
            Assert.That(ConnectionsService.GetStartupConnectionFileName(), Is.EqualTo(_unreadableFile));
        });
    }

    /// <summary>
    /// A closed dialog is not an answer: nothing is loaded, so it is asked again, as the
    /// missing-file dialog does (the application never runs without a connection model).
    /// </summary>
    [Test]
    public void ADialogClosedWithoutAnAnswerAsksAgain()
    {
        UnreadableStartupFile();
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        _answers.Enqueue(() => null);
        _answers.Enqueue(() => UnreadableStartupFileChoice.Exit);

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Has.Count.EqualTo(2));
            Assert.That(_exits, Is.EqualTo(1));
        });
    }

    /// <summary>
    /// Start without connections: a model is there for the main menu, it belongs to no file, and
    /// the startup file setting is as it was, so the next start tries the same file again.
    /// </summary>
    [Test]
    public void StartWithoutConnectionsLoadsAnEmptyModelThatBelongsToNoFile()
    {
        UnreadableStartupFile();
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        _answers.Enqueue(() => UnreadableStartupFileChoice.StartWithoutConnections);
        ConnectionTreeModelLoaded? loaded = null;
        service.ConnectionsLoaded += (_, args) => loaded = new ConnectionTreeModelLoaded(args.NewSourcePath);

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Has.Count.EqualTo(1));
            Assert.That(service.ConnectionTreeModel, Is.Not.Null, "The main menu relies on a model.");
            Assert.That(service.ConnectionTreeModel?.RootNodes.OfType<RootNodeInfo>()
                               .Single(root => root.Type == RootNodeType.Connection).Children,
                        Is.Empty, "No connections.");
            Assert.That(service.IsConnectionsFileLoaded, Is.False);
            Assert.That(service.IsRunningWithoutFile, Is.True);
            Assert.That(service.ConnectionFileName, Is.Null);
            Assert.That(loaded, Is.Not.Null, "The tree and the title are told about the model.");
            Assert.That(loaded?.SourcePath, Is.Empty);
            Assert.That(Settings.Default.LoadConsFromCustomLocation, Is.True);
            Assert.That(Settings.Default.CustomConsPath, Is.EqualTo(_unreadableFile));
            Assert.That(ConnectionsService.GetStartupConnectionFileName(), Is.EqualTo(_unreadableFile));
            Assert.That(_exits, Is.Zero);
            Assert.That(_openDialogsShown, Is.Zero);
            AssertUnreadableFileUntouched();
        });
    }

    /// <summary>
    /// The hard rule of #463: after Start without connections, nothing writes the unreadable
    /// file - not the autosave after an edit, not File &gt; Save (both its forms), not the save
    /// on exit, not Save As or New aimed at it. Checked byte for byte, by its timestamp, and by
    /// the backups a write would have taken.
    /// </summary>
    [Test]
    public void StartWithoutConnectionsNeverWritesTheUnreadableFile()
    {
        Settings.Default.SaveConnectionsAfterEveryEdit = true;
        UnreadableStartupFile();
        string[] filesBefore = Directory.GetFiles(_directory);
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        _ = new SaveConnectionsOnEdit(service, () => false);
        _answers.Enqueue(() => UnreadableStartupFileChoice.StartWithoutConnections);
        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);
        Assume.That(service.ConnectionTreeModel, Is.Not.Null);
        // Not null: assumed above.
        RootNodeInfo root = service.ConnectionTreeModel!.RootNodes.OfType<RootNodeInfo>().First();
        using var skips = new SkippedSaveCounter();

        // An edit, which the autosave answers on a thread of its own.
        root.AddChild(new ConnectionInfo { Name = "edited while running without a file" });
        bool autosaveSkipped = skips.WaitFor(1);
        ConnectionsSaveResult save = service.SaveConnections();
        service.SaveConnectionsAsync("File > Save");
        bool asyncSaveSkipped = skips.WaitFor(3);
        bool exitGoesAhead = Shutdown.SaveConnectionsBeforeExit(
            service, saveOnExit: true, CloseReason.UserClosing, exitAnyway: () => false);
        ConnectionsSaveResult saveAs = service.SaveConnectionsAs(_unreadableFile);
        ConnectionsSaveResult saveAsOtherSpelling =
            service.SaveConnectionsAs(Path.Combine(_directory, ".", "UNREADABLE.xml"));
        service.NewConnectionsFile(_unreadableFile);

        Assert.Multiple(() =>
        {
            Assert.That(autosaveSkipped, Is.True, "The autosave after the edit never reported.");
            Assert.That(asyncSaveSkipped, Is.True, "File > Save never reported.");
            Assert.That(save, Is.EqualTo(ConnectionsSaveResult.Skipped));
            Assert.That(exitGoesAhead, Is.True, "No to \"save first?\" lets the exit go ahead.");
            Assert.That(_saveFirstAsked, Is.EqualTo(1), "The edit is asked about at exit.");
            Assert.That(saveAs, Is.EqualTo(ConnectionsSaveResult.Failed));
            Assert.That(saveAsOtherSpelling, Is.EqualTo(ConnectionsSaveResult.Failed));
            Assert.That(Directory.GetFiles(_directory), Is.EquivalentTo(filesBefore), "No backup was taken.");
            Assert.That(Settings.Default.CustomConsPath, Is.EqualTo(_unreadableFile));
            Assert.That(service.IsConnectionsFileLoaded, Is.False);
            AssertUnreadableFileUntouched();
        });
    }

    /// <summary>
    /// Export writes a file of the user's choosing, after its own overwrite confirmation. Aimed at
    /// the unreadable file, under any spelling and in every format, it is refused as Save As is:
    /// nothing written, shown as a refusal rather than as a failed export. Elsewhere it writes.
    /// </summary>
    [TestCase(SaveFormat.mRXML)]
    [TestCase(SaveFormat.mRXML29)]
    [TestCase(SaveFormat.mRCSV)]
    public void StartWithoutConnectionsNeverExportsOverTheUnreadableFile(SaveFormat format)
    {
        UnreadableStartupFile();
        string[] filesBefore = Directory.GetFiles(_directory);
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        _answers.Enqueue(() => UnreadableStartupFileChoice.StartWithoutConnections);
        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);
        Assume.That(service.ConnectionTreeModel, Is.Not.Null);
        // Not null: assumed above.
        RootNodeInfo root = service.ConnectionTreeModel!.RootNodes.OfType<RootNodeInfo>().First();
        root.AddChild(new ConnectionInfo { Name = "exported" });
        Action<string, string> showExportFailed = Export.ShowExportFailed;
        Func<string, ExportWeakness, bool> confirmWeakerExport = Export.ConfirmWeakerExport;
        int exportFailuresShown = 0;
        Export.ShowExportFailed = (_, _) => exportFailuresShown++;
        // The user has confirmed everything there is to confirm.
        Export.ConfirmWeakerExport = (_, _) => true;
        string elsewhere = Path.Combine(_directory, "exported.out");
        bool exported;
        bool exportedOtherSpelling;
        bool exportedElsewhere;
        using var messages = new MessageRecorder();
        try
        {
            exported = Export.SaveExportFile(
                _unreadableFile, format, new SaveFilter(), root, null, service);
            exportedOtherSpelling = Export.SaveExportFile(
                Path.Combine(_directory, ".", "UNREADABLE.xml"), format, new SaveFilter(), root, null, service);
            exportedElsewhere = Export.SaveExportFile(elsewhere, format, new SaveFilter(), root, null, service);
        }
        finally
        {
            Export.ShowExportFailed = showExportFailed;
            Export.ConfirmWeakerExport = confirmWeakerExport;
        }

        Assert.Multiple(() =>
        {
            Assert.That(exported, Is.False);
            Assert.That(exportedOtherSpelling, Is.False);
            Assert.That(messages.Matching(MessageClass.WarningMsg, _unreadableFile)
                                .Where(m => m.BoxKind != MessageBoxKind.None).ToList(),
                        Has.Count.EqualTo(2), "Each refusal is shown.");
            Assert.That(exportFailuresShown, Is.Zero, "A refusal is not a failed export.");
            Assert.That(exportedElsewhere, Is.True, "Export to another file still works.");
            Assert.That(Directory.GetFiles(_directory).Except([elsewhere]), Is.EquivalentTo(filesBefore),
                        "No backup was taken.");
            AssertUnreadableFileUntouched();
        });
    }

    /// <summary>
    /// Every save skipped while running without a file is logged, and the first is shown, once,
    /// with the way out: File &gt; Save As (#463, constraint 5).
    /// </summary>
    [Test]
    public void StartWithoutConnectionsSaysOnceThatNothingIsSavedAndLogsEverySkippedSave()
    {
        UnreadableStartupFile();
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        _answers.Enqueue(() => UnreadableStartupFileChoice.StartWithoutConnections);
        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);
        using var messages = new MessageRecorder();

        service.SaveConnections();
        service.SaveConnections();
        service.SaveConnections();

        IMessage[] shown = messages.Messages
                                   .Where(message => message.Class == MessageClass.WarningMsg
                                                     && message.BoxKind != MessageBoxKind.None)
                                   .ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(shown, Has.Length.EqualTo(1), "Shown once, not after every edit.");
            Assert.That(shown.Select(message => message.Text), Has.All.Contains("Save Connection File As"));
            Assert.That(messages.Matching(MessageClass.InformationMsg, SkippedSaveCounter.LogText)
                                .Where(message => message.BoxKind == MessageBoxKind.None).ToList(),
                        Has.Count.EqualTo(3), "Every skipped save is logged.");
        });
    }

    /// <summary>
    /// Save As to another file leaves the empty-model mode: the file is written, it is the open
    /// file from then on, and it becomes the startup file, as Save As always does.
    /// </summary>
    [Test]
    public void SaveAsToAnotherFileEndsRunningWithoutAFile()
    {
        UnreadableStartupFile();
        string saved = Path.Combine(_directory, "saved.xml");
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        _answers.Enqueue(() => UnreadableStartupFileChoice.StartWithoutConnections);
        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        ConnectionsSaveResult result = service.SaveConnectionsAs(saved);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ConnectionsSaveResult.Saved));
            Assert.That(File.Exists(saved), Is.True);
            Assert.That(service.IsConnectionsFileLoaded, Is.True);
            Assert.That(service.IsRunningWithoutFile, Is.False);
            Assert.That(service.ConnectionFileName, Is.EqualTo(saved));
            Assert.That(ConnectionsService.GetStartupConnectionFileName(), Is.EqualTo(saved));
            Assert.That(() => RuntimeLoadConnectionsTests.NewService().LoadConnections(false, saved), Throws.Nothing);
            AssertUnreadableFileUntouched();
        });
    }

    /// <summary>File &gt; Open later on, from the empty model, opens a file as usual.</summary>
    [Test]
    public void FileOpenFromTheEmptyModelLoadsTheFile()
    {
        string other = ValidFile("other.xml");
        UnreadableStartupFile();
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        _answers.Enqueue(() => UnreadableStartupFileChoice.StartWithoutConnections);
        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);
        _chosenFiles.Enqueue(other);

        Runtime.LoadConnections(service, ConnectionsLoadReason.UserOpen);

        Assert.Multiple(() =>
        {
            Assert.That(service.ConnectionFileName, Is.EqualTo(other));
            Assert.That(service.IsConnectionsFileLoaded, Is.True);
            Assert.That(service.IsRunningWithoutFile, Is.False);
            AssertUnreadableFileUntouched();
        });
    }

    /// <summary>
    /// A cancelled password prompt at startup used to put up a dialog of its own that offered to
    /// create a new file, with the unreadable file as one place to put it. It reaches the same
    /// question as every other unreadable file now.
    /// </summary>
    [Test]
    public void ACancelledPasswordPromptAtStartupAsksWhatToDo()
    {
        RuntimeLoadConnectionsTests.WritePasswordFile(_unreadableFile);
        UnreadableStartupFile(alreadyWritten: true);
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        int prompts = 0;
        service.AskForFilePassword = _ =>
        {
            prompts++;
            return null;
        };
        _answers.Enqueue(() => UnreadableStartupFileChoice.TryAgain);
        _answers.Enqueue(() =>
        {
            service.AskForFilePassword = _ => "secret";
            return UnreadableStartupFileChoice.TryAgain;
        });

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Has.Count.EqualTo(2));
            Assert.That(_asked.Select(asked => asked.Reason), Has.All.Contains("password"));
            Assert.That(prompts, Is.EqualTo(2), "Try again asks for the password again.");
            Assert.That(service.IsConnectionsFileLoaded, Is.True, "The password opens it.");
            Assert.That(_exits, Is.Zero);
        });
    }

    /// <summary>What the user does in the Save As dialog after answering Yes.</summary>
    public enum SaveAsChoice
    {
        AnotherFile,
        TheUnreadableFile,
        Cancelled,
    }

    /// <summary>
    /// The maintainer's decision for #463: running without a file, Exit, File &gt; Open and
    /// File &gt; New ask "save first?" about unsaved edits, as they would about a loaded file. Yes
    /// is Save As - written to the file chosen, which becomes the startup file; refused for the
    /// unreadable file, and then the action is called off, as for a cancelled dialog. No drops the
    /// edits and goes ahead. Cancel calls the action off. In no branch is the unreadable file
    /// written.
    /// </summary>
    [TestCase("exit", DialogResult.Yes, SaveAsChoice.AnotherFile, true)]
    [TestCase("exit", DialogResult.Yes, SaveAsChoice.TheUnreadableFile, false)]
    [TestCase("exit", DialogResult.Yes, SaveAsChoice.Cancelled, false)]
    [TestCase("exit", DialogResult.No, SaveAsChoice.Cancelled, true)]
    [TestCase("exit", DialogResult.Cancel, SaveAsChoice.Cancelled, false)]
    [TestCase("File > Open", DialogResult.Yes, SaveAsChoice.AnotherFile, true)]
    [TestCase("File > Open", DialogResult.Yes, SaveAsChoice.TheUnreadableFile, false)]
    [TestCase("File > Open", DialogResult.Yes, SaveAsChoice.Cancelled, false)]
    [TestCase("File > Open", DialogResult.No, SaveAsChoice.Cancelled, true)]
    [TestCase("File > Open", DialogResult.Cancel, SaveAsChoice.Cancelled, false)]
    [TestCase("File > New", DialogResult.Yes, SaveAsChoice.AnotherFile, true)]
    [TestCase("File > New", DialogResult.No, SaveAsChoice.Cancelled, true)]
    [TestCase("File > New", DialogResult.Cancel, SaveAsChoice.Cancelled, false)]
    public void UnsavedEditsWithoutAFileAreAskedAboutFirst(
        string action,
        DialogResult answer,
        SaveAsChoice saveAs,
        bool goesAhead)
    {
        ConnectionsService service = StartedWithoutConnections();
        // Not null: StartedWithoutConnections assumes the model.
        service.ConnectionTreeModel!.RootNodes.OfType<RootNodeInfo>().First()
               .AddChild(new ConnectionInfo { Name = "edited while running without a file" });
        string saved = Path.Combine(_directory, "saved.xml");
        _saveFirstAnswers.Enqueue(answer);
        _saveAsFiles.Enqueue(saveAs switch
        {
            SaveAsChoice.AnotherFile => saved,
            SaveAsChoice.TheUnreadableFile => _unreadableFile,
            _ => null,
        });
        Assume.That(service.HasUnsavedEditsWithoutFile, Is.True);

        bool wentAhead = action == "exit"
            ? Shutdown.SaveConnectionsBeforeExit(
                service, saveOnExit: true, CloseReason.UserClosing, exitAnyway: () => true)
            : Runtime.SaveFirstWithoutFile(service, action);

        bool savedElsewhere = answer == DialogResult.Yes && saveAs == SaveAsChoice.AnotherFile;
        Assert.Multiple(() =>
        {
            Assert.That(wentAhead, Is.EqualTo(goesAhead));
            Assert.That(_saveFirstAsked, Is.EqualTo(1), "Asked once.");
            Assert.That(_saveAsDialogsShown, Is.EqualTo(answer == DialogResult.Yes ? 1 : 0),
                        "Only Yes shows the Save As dialog.");
            Assert.That(File.Exists(saved), Is.EqualTo(savedElsewhere));
            Assert.That(service.IsRunningWithoutFile, Is.EqualTo(!savedElsewhere));
            Assert.That(service.IsConnectionsFileLoaded, Is.EqualTo(savedElsewhere));
            Assert.That(ConnectionsService.GetStartupConnectionFileName(),
                        Is.EqualTo(savedElsewhere ? saved : _unreadableFile));
            AssertUnreadableFileUntouched();
        });
        if (savedElsewhere)
        {
            Assert.That(() => RuntimeLoadConnectionsTests.NewService().LoadConnections(false, saved),
                        Throws.Nothing, "The edits are in the file saved as.");
        }
    }

    /// <summary>
    /// Changing a property is an edit as much as adding a Connection is: without a file it would be
    /// lost without a question (#531).
    /// </summary>
    [Test]
    public void ChangingAPropertyWithoutAFileIsAnUnsavedEdit()
    {
        ConnectionsService service = StartedWithoutConnections();
        // Not null: StartedWithoutConnections assumes the model.
        RootNodeInfo root = service.ConnectionTreeModel!.RootNodes.OfType<RootNodeInfo>().First();

        root.Name = "renamed while running without a file";

        Assert.That(service.HasUnsavedEditsWithoutFile, Is.True);
    }

    /// <summary>A Session opening or closing changes nothing that a file would hold (#531).</summary>
    [Test]
    public void OpeningASessionWithoutAFileIsNotAnUnsavedEdit()
    {
        ConnectionsService service = StartedWithoutConnections();
        // Not null: StartedWithoutConnections assumes the model.
        RootNodeInfo root = service.ConnectionTreeModel!.RootNodes.OfType<RootNodeInfo>().First();
        int changes = 0;
        root.PropertyChanged += (_, _) => changes++;

        root.OpenConnections.Add(new ProtocolSSH2());

        Assume.That(changes, Is.GreaterThan(0), "The Session was not reported at all.");
        Assert.That(service.HasUnsavedEditsWithoutFile, Is.False);
    }

    /// <summary>
    /// No edits, no question: the exit goes ahead and nothing is written, whatever "save
    /// connections on exit" says.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public void WithoutEditsExitDoesNotAskAndWritesNothing(bool saveOnExit)
    {
        ConnectionsService service = StartedWithoutConnections();

        bool exitGoesAhead = Shutdown.SaveConnectionsBeforeExit(
            service, saveOnExit, CloseReason.UserClosing, exitAnyway: () => false);

        Assert.Multiple(() =>
        {
            Assert.That(exitGoesAhead, Is.True);
            Assert.That(_saveFirstAsked, Is.Zero);
            Assert.That(_saveAsDialogsShown, Is.Zero);
            AssertUnreadableFileUntouched();
        });
    }

    /// <summary>
    /// Windows shutting down is not held up by a question, as for a failed save; the edits are dropped.
    /// </summary>
    [Test]
    public void WindowsShuttingDownDoesNotAsk()
    {
        ConnectionsService service = StartedWithoutConnections();
        // Not null: StartedWithoutConnections assumes the model.
        service.ConnectionTreeModel!.RootNodes.OfType<RootNodeInfo>().First()
               .AddChild(new ConnectionInfo { Name = "edited" });

        bool exitGoesAhead = Shutdown.SaveConnectionsBeforeExit(
            service, saveOnExit: true, CloseReason.WindowsShutDown, exitAnyway: () => false);

        Assert.Multiple(() =>
        {
            Assert.That(exitGoesAhead, Is.True);
            Assert.That(_saveFirstAsked, Is.Zero);
            AssertUnreadableFileUntouched();
        });
    }

    /// <summary>Starts without connections, through the startup load and its dialog.</summary>
    private ConnectionsService StartedWithoutConnections()
    {
        UnreadableStartupFile();
        ConnectionsService service = RuntimeLoadConnectionsTests.NewService();
        _answers.Enqueue(() => UnreadableStartupFileChoice.StartWithoutConnections);
        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);
        Assume.That(service.ConnectionTreeModel, Is.Not.Null);
        Assume.That(service.HasUnsavedEditsWithoutFile, Is.False, "Starting is not an edit.");
        return service;
    }

    /// <summary>
    /// Makes <see cref="_unreadableFile"/> the startup file, damaged unless
    /// <paramref name="alreadyWritten"/>, and remembers its bytes and timestamp.
    /// </summary>
    private void UnreadableStartupFile(bool alreadyWritten = false)
    {
        if (!alreadyWritten)
        {
            File.WriteAllText(_unreadableFile, NotXml);
        }

        // Back far enough that a write in the test could not land on the same timestamp.
        File.SetLastWriteTimeUtc(_unreadableFile, DateTime.UtcNow.AddDays(-1));
        _unreadableBytes = File.ReadAllBytes(_unreadableFile);
        _unreadableWritten = File.GetLastWriteTimeUtc(_unreadableFile);
        Settings.Default.LoadConsFromCustomLocation = true;
        Settings.Default.CustomConsPath = _unreadableFile;
    }

    /// <summary>A loadable connections file in the test's directory; created before the startup path is set.</summary>
    private string ValidFile(string name)
    {
        string file = Path.Combine(_directory, name);
        RuntimeLoadConnectionsTests.NewService().NewConnectionsFile(file);
        Assume.That(File.Exists(file), Is.True);
        return file;
    }

    private void AssertUnreadableFileUntouched()
    {
        Assert.That(File.ReadAllBytes(_unreadableFile), Is.EqualTo(_unreadableBytes),
                    "The unreadable file was written.");
        Assert.That(File.GetLastWriteTimeUtc(_unreadableFile), Is.EqualTo(_unreadableWritten),
                    "The unreadable file's timestamp changed.");
    }

    /// <summary>The message of the exception a load of the file throws, read rather than written here.</summary>
    private static string ReasonItFailsToLoad(string file)
    {
        return Assert.Catch(() => RuntimeLoadConnectionsTests.NewService().LoadConnections(false, file))!.Message;
    }

    private sealed record ConnectionTreeModelLoaded(string SourcePath);

    /// <summary>
    /// Counts the log lines of saves skipped while running without a file. Thread-safe: the
    /// autosave reports from a thread of its own.
    /// </summary>
    private sealed class SkippedSaveCounter : IDisposable
    {
        internal const string LogText = "running without a connections file";

        private int _count;

        public SkippedSaveCounter()
        {
            Runtime.MessageCollector.CollectionChanged += OnCollectionChanged;
        }

        /// <summary>Whether <paramref name="count"/> skipped saves have been logged within ten seconds.</summary>
        public bool WaitFor(int count)
        {
            var waited = Stopwatch.StartNew();
            while (Volatile.Read(ref _count) < count && waited.Elapsed < TimeSpan.FromSeconds(10))
            {
                Thread.Sleep(20);
            }

            return Volatile.Read(ref _count) >= count;
        }

        public void Dispose()
        {
            Runtime.MessageCollector.CollectionChanged -= OnCollectionChanged;
        }

        private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args)
        {
            int matching = args.NewItems?.Cast<IMessage>()
                               .Count(message => message.Text.Contains(LogText, StringComparison.Ordinal)) ?? 0;
            Interlocked.Add(ref _count, matching);
        }
    }
}
