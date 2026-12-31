using mRemoteUG.App;
using mRemoteUG.Connection;
using mRemoteUG.Messages;
using mRemoteUG.Tests.Config.Connections;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Menu;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection;

/// <summary>
/// A save that fails stops what depends on it (#206): Save As does not switch the startup file,
/// "save first" does not go on to open another file, and the exit asks before going ahead. A save
/// that succeeds lets each of them go on as before.
/// </summary>
/// <remarks>
/// The failing save is a real one, to a read-only file - the case the issue names. The backups
/// the saver takes copy the attribute, so Teardown clears it on every file before deleting.
/// </remarks>
public class SaveFailureStopsWhatFollowsTests
{
    // Snapshots taken by Setup and put back by Teardown: Save As writes both.
    private bool _loadFromCustomLocation;
    private string _customPath = null!;

    // Rebuilt for every test in Setup: each test gets files in a directory of its own.
    private string _openFile = null!;
    private string _directory = null!;
    private ConnectionsService _service = null!;

    [SetUp]
    public void Setup()
    {
        _loadFromCustomLocation = Settings.Default.LoadConsFromCustomLocation;
        _customPath = Settings.Default.CustomConsPath;

        _openFile = FileTestHelpers.NewTempFilePath(".xml");
        // NewTempFilePath returns a file inside a directory it has just created.
        _directory = Path.GetDirectoryName(_openFile)!;

        // A service with a file open, as after a load.
        _service = new ConnectionsService
        {
            ConnectionTreeModel = XmlConnectionsSaverTests.ModelWithRootPassword(""),
            ConnectionFileName = _openFile,
            IsConnectionsFileLoaded = true,
        };
        Settings.Default.LoadConsFromCustomLocation = true;
        Settings.Default.CustomConsPath = _openFile;
    }

    [TearDown]
    public void Teardown()
    {
        Settings.Default.LoadConsFromCustomLocation = _loadFromCustomLocation;
        Settings.Default.CustomConsPath = _customPath;

        if (Directory.Exists(_directory))
        {
            foreach (string file in Directory.GetFiles(_directory))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        FileTestHelpers.DeleteDirectory(_directory);
    }

    #region Shown in a message box

    /// <summary>
    /// A failing autosave is shown once until a save succeeds; a save the user asked for is shown
    /// every time, or the command would seem to have done nothing (ADR-0065).
    /// </summary>
    [Test]
    public void AFailedSaveByHandIsShownEveryTimeAndAFailedAutosaveOnce()
    {
        MakeReadOnly(_openFile);
        using var recorder = new MessageRecorder();

        _service.SaveConnections();
        _service.SaveConnections();
        _service.SaveConnections(byHand: true);
        _service.SaveConnections(byHand: true);
        _service.SaveConnections();

        Assert.That(recorder.Matching(MessageClass.ErrorMsg, _openFile).Select(message => message.BoxKind),
                    Is.EqualTo(new[]
                    {
                        MessageBoxKind.Background, MessageBoxKind.None,
                        MessageBoxKind.UserAction, MessageBoxKind.UserAction, MessageBoxKind.None,
                    }));
    }

    /// <summary>The box would otherwise open on top of the question whether to exit anyway.</summary>
    [Test]
    public void TheBoxAboutAFailedSaveAtExitWaitsForTheQuestion()
    {
        MakeReadOnly(_openFile);
        bool heldDuringTheQuestion = false;

        Shutdown.SaveConnectionsBeforeExit(_service, saveOnExit: true, CloseReason.UserClosing, () =>
        {
            heldDuringTheQuestion = Runtime.MessageCollector.MessageBoxesHeld;
            return false;
        });

        Assert.Multiple(() =>
        {
            Assert.That(heldDuringTheQuestion, Is.True);
            Assert.That(Runtime.MessageCollector.MessageBoxesHeld, Is.False);
        });
    }

    /// <summary>
    /// A new file that cannot be written gives the reason once: that it cannot be loaded either
    /// follows from it, and is only logged.
    /// </summary>
    [Test]
    public void ANewFileThatCannotBeWrittenIsShownOnce()
    {
        string target = _directory; // a folder, so the save fails
        using var recorder = new MessageRecorder();

        _service.NewConnectionsFile(target);

        IMessage[] shown = recorder.Messages.Where(message => message.BoxKind != MessageBoxKind.None).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(shown.Select(message => message.BoxKind), Is.EqualTo(new[] { MessageBoxKind.UserAction }));
            Assert.That(recorder.Matching(MessageClass.ErrorMsg, Language.strCouldNotCreateNewConnectionsFile),
                        Has.Count.EqualTo(1));
        });
    }

    #endregion

    #region The contract

    [Test]
    public void ASaveThatWritesTheFileSaysSaved()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_service.SaveConnections(), Is.EqualTo(ConnectionsSaveResult.Saved));
            Assert.That(File.Exists(_openFile), Is.True);
        });
    }

    [Test]
    public void ASaveThatCannotWriteTheFileSaysFailed()
    {
        MakeReadOnly(_openFile);
        using var recorder = new MessageRecorder();

        ConnectionsSaveResult result = _service.SaveConnections();

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ConnectionsSaveResult.Failed));
            Assert.That(recorder.Matching(MessageClass.ErrorMsg, _openFile), Is.Not.Empty,
                        "A failure is still reported by the save itself.");
        });
    }

    [Test]
    public void ASaveWithNoFileLoadedSaysSkippedNotFailed()
    {
        _service.IsConnectionsFileLoaded = false;

        Assert.Multiple(() =>
        {
            Assert.That(_service.SaveConnections(), Is.EqualTo(ConnectionsSaveResult.Skipped));
            Assert.That(File.Exists(_openFile), Is.False);
        });
    }

    [Test]
    public void ASaveBeforeAnyFileWasLoadedSaysSkipped()
    {
        var service = new ConnectionsService();

        Assert.That(service.SaveConnections(), Is.EqualTo(ConnectionsSaveResult.Skipped));
    }

    [Test]
    public void ASaveInsideABatchSaysDeferredAndTheBatchStillSavesAtItsEnd()
    {
        ConnectionsSaveResult result;
        using (_service.BatchedSavingContext())
        {
            result = _service.SaveConnections();
            Assert.That(File.Exists(_openFile), Is.False, "The premise: nothing is written inside the batch.");
        }

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ConnectionsSaveResult.Deferred));
            Assert.That(File.Exists(_openFile), Is.True);
        });
    }

    #endregion

    #region Save As

    [Test]
    public void AFailedSaveAsLeavesTheStartupFileAsItWas()
    {
        string target = Path.Combine(_directory, "read-only target.xml");
        File.WriteAllText(target, "<someone else's file/>");
        MakeReadOnly(target);
        using var recorder = new MessageRecorder();

        ConnectionsSaveResult result = _service.SaveConnectionsAs(target);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ConnectionsSaveResult.Failed));
            Assert.That(Settings.Default.CustomConsPath, Is.EqualTo(_openFile),
                        "The next start would open the file the save could not write.");
            Assert.That(Settings.Default.LoadConsFromCustomLocation, Is.True);
            Assert.That(_service.ConnectionFileName, Is.EqualTo(_openFile));
        });
    }

    [Test]
    public void ASuccessfulSaveAsMakesTheNewFileTheStartupFile()
    {
        string target = Path.Combine(_directory, "saved as.xml");

        ConnectionsSaveResult result = _service.SaveConnectionsAs(target);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ConnectionsSaveResult.Saved));
            Assert.That(File.Exists(target), Is.True);
            Assert.That(Settings.Default.LoadConsFromCustomLocation, Is.True);
            Assert.That(Settings.Default.CustomConsPath, Is.EqualTo(target));
            Assert.That(_service.ConnectionFileName, Is.EqualTo(target));
        });
    }

    #endregion

    #region Save first, then open another file

    [Test]
    public void YesToSaveFirstDoesNotOpenAnotherFileWhenTheSaveFails()
    {
        MakeReadOnly(_openFile);
        using var recorder = new MessageRecorder();

        bool open = AppMenu.SaveFirstAllowsTheOpen(DialogResult.Yes, _service);

        Assert.That(open, Is.False, "The edits the save could not write would be replaced by the other file.");
    }

    [Test]
    public void YesToSaveFirstOpensAnotherFileOnceTheSaveHasWritten()
    {
        bool open = AppMenu.SaveFirstAllowsTheOpen(DialogResult.Yes, _service);

        Assert.Multiple(() =>
        {
            Assert.That(open, Is.True);
            Assert.That(File.Exists(_openFile), Is.True);
        });
    }

    [Test]
    public void NoToSaveFirstOpensAnotherFileWithoutSaving()
    {
        bool open = AppMenu.SaveFirstAllowsTheOpen(DialogResult.No, _service);

        Assert.Multiple(() =>
        {
            Assert.That(open, Is.True);
            Assert.That(File.Exists(_openFile), Is.False);
        });
    }

    [Test]
    public void CancelToSaveFirstNeitherSavesNorOpens()
    {
        bool open = AppMenu.SaveFirstAllowsTheOpen(DialogResult.Cancel, _service);

        Assert.Multiple(() =>
        {
            Assert.That(open, Is.False);
            Assert.That(File.Exists(_openFile), Is.False);
        });
    }

    #endregion

    #region The save at exit

    [Test]
    public void AFailedSaveAtExitAsksAndNoKeepsTheApplicationOpen()
    {
        MakeReadOnly(_openFile);
        using var recorder = new MessageRecorder();
        int asked = 0;

        bool exit = Shutdown.SaveConnectionsBeforeExit(
            _service, saveOnExit: true, CloseReason.UserClosing, () => { asked++; return false; });

        Assert.Multiple(() =>
        {
            Assert.That(asked, Is.EqualTo(1));
            Assert.That(exit, Is.False);
        });
    }

    [Test]
    public void AFailedSaveAtExitAsksAndYesExitsAnyway()
    {
        MakeReadOnly(_openFile);
        using var recorder = new MessageRecorder();
        int asked = 0;

        bool exit = Shutdown.SaveConnectionsBeforeExit(
            _service, saveOnExit: true, CloseReason.UserClosing, () => { asked++; return true; });

        Assert.Multiple(() =>
        {
            Assert.That(asked, Is.EqualTo(1));
            Assert.That(exit, Is.True);
        });
    }

    [Test]
    public void ASuccessfulSaveAtExitExitsWithoutAsking()
    {
        bool exit = Shutdown.SaveConnectionsBeforeExit(
            _service, saveOnExit: true, CloseReason.UserClosing, NotAsked);

        Assert.Multiple(() =>
        {
            Assert.That(exit, Is.True);
            Assert.That(File.Exists(_openFile), Is.True);
        });
    }

    [Test]
    public void WithSaveOnExitOffTheExitNeitherSavesNorAsks()
    {
        MakeReadOnly(_openFile);

        bool exit = Shutdown.SaveConnectionsBeforeExit(
            _service, saveOnExit: false, CloseReason.UserClosing, NotAsked);

        Assert.That(exit, Is.True);
    }

    [Test]
    public void WithNoFileLoadedTheExitDoesNotAsk()
    {
        _service.IsConnectionsFileLoaded = false;

        bool exit = Shutdown.SaveConnectionsBeforeExit(
            _service, saveOnExit: true, CloseReason.UserClosing, NotAsked);

        Assert.That(exit, Is.True);
    }

    /// <summary>
    /// Windows is logging off or shutting down: a question would hold that up, and Windows ends
    /// the process soon anyway. The failure has been reported; the exit goes ahead as before.
    /// </summary>
    [Test]
    public void AFailedSaveWhileWindowsShutsDownExitsWithoutAsking()
    {
        MakeReadOnly(_openFile);
        using var recorder = new MessageRecorder();

        bool exit = Shutdown.SaveConnectionsBeforeExit(
            _service, saveOnExit: true, CloseReason.WindowsShutDown, NotAsked);

        Assert.That(exit, Is.True);
    }

    /// <summary>
    /// No to "exit without saving?" cancels the main window's close, so the single-instance lock
    /// stays held, as it does for a No to the exit confirmation (#307).
    /// </summary>
    [Test]
    [Apartment(ApartmentState.STA)]
    public void StayingAfterAFailedSaveAtExitKeepsTheSingleInstanceLock()
    {
        MakeReadOnly(_openFile);
        using var recorder = new MessageRecorder();
        string name = "mRemoteUG_Test_SingleInstanceMutex_" + Guid.NewGuid().ToString("N");
        using var instanceLock = SingleInstanceLock.TryAcquire(name);
        Assert.That(instanceLock, Is.Not.Null, "A fresh name should always be free.");
        using var mainForm = new Form { ShowInTaskbar = false };
        _ = mainForm.Handle;
        instanceLock!.ReleaseWhenClosed(mainForm);
        // What FrmMain's FormClosing does, with No for an answer.
        mainForm.FormClosing += (_, e) =>
            e.Cancel = !Shutdown.SaveConnectionsBeforeExit(_service, true, e.CloseReason, () => false);

        Shutdown.Quit(mainForm);

        using var second = SingleInstanceLock.TryAcquire(name);
        Assert.Multiple(() =>
        {
            Assert.That(mainForm.IsDisposed, Is.False, "The close was meant to be cancelled.");
            Assert.That(second, Is.Null, "A second instance could start while this one stays open.");
        });
    }

    #endregion

    private static bool NotAsked()
    {
        Assert.Fail("The user was asked whether to exit without saving.");
        return false;
    }

    private static void MakeReadOnly(string path)
    {
        if (!File.Exists(path))
        {
            File.WriteAllText(path, "<the last good connections file/>");
        }

        File.SetAttributes(path, FileAttributes.ReadOnly);
    }
}
