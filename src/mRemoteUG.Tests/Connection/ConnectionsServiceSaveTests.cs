using System.Xml.Linq;

using mRemoteUG.Config.DataProviders;
using mRemoteUG.Connection;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Tests.Config.Connections;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection;

public class ConnectionsServiceSaveTests
{
    /// <summary>The text of the warning a save skipped for want of a loaded file logs.</summary>
    internal const string SkippedSaveText = "no connections file is loaded";

    private static readonly bool[] s_shownThenLoggedThenShownAgain = [false, true, false];
    private static readonly bool[] s_loggedOnlyOnce = [true];

    // Rebuilt for every test in Setup: each test gets a file in a directory of its own.
    private string _connectionsFile = null!;
    private string _connectionsDirectory = null!;

    [SetUp]
    public void Setup()
    {
        _connectionsFile = FileTestHelpers.NewTempFilePath(".xml");
        // NewTempFilePath returns a file inside a directory it has just created.
        _connectionsDirectory = Path.GetDirectoryName(_connectionsFile)!;
    }

    [TearDown]
    public void Teardown()
    {
        FileTestHelpers.DeleteDirectory(_connectionsDirectory);
    }

    [Test]
    public void AFailedSaveIsReportedAsAFailureNotASuccess()
    {
        File.WriteAllText(_connectionsFile, "<the last good connections file/>");
        var service = new ConnectionsService();
        bool savedRaised = false;
        service.ConnectionsSaved += (sender, args) => savedRaised = true;
        using var recorder = new MessageRecorder();
        string format = Settings.Default.ConnectionFileFormat;
        try
        {
            // 2.9 refuses a whitespace-only password, which makes the save fail (see
            // XmlConnectionsSaverTests.ASaveThatCannotEncryptThrowsAndLeavesTheFileAsItWas).
            Settings.Default.ConnectionFileFormat = "2.9";
            service.SaveConnections(
                XmlConnectionsSaverTests.ModelWithRootPassword("   "),
                new SaveFilter(),
                _connectionsFile,
                forceSave: true);
        }
        finally
        {
            Settings.Default.ConnectionFileFormat = format;
        }

        Assert.That(savedRaised, Is.False);
        Assert.That(recorder.Matching(MessageClass.InformationMsg, "Successfully saved connections"), Is.Empty);
        Assert.That(recorder.Matching(MessageClass.ErrorMsg, _connectionsFile), Is.Not.Empty);
    }

    /// <summary>
    /// Autosave runs after every edit, so a failure that persists - a read-only or locked file,
    /// a full disk - used to put the same message box up after every edit. Every failure is still
    /// logged; only the first in a row is shown, until a save succeeds again.
    /// </summary>
    [Test]
    public void ASaveThatKeepsFailingIsShownOnceUntilASaveSucceeds()
    {
        var service = new ConnectionsService();
        ConnectionTreeModel model = XmlConnectionsSaverTests.ModelWithRootPassword("");
        File.WriteAllText(_connectionsFile, "<the last good connections file/>");
        using var recorder = new MessageRecorder();

        try
        {
            File.SetAttributes(_connectionsFile, FileAttributes.ReadOnly);
            Save(service, model);
            Save(service, model);

            File.SetAttributes(_connectionsFile, FileAttributes.Normal);
            Save(service, model);
            Assert.That(recorder.Matching(MessageClass.InformationMsg, "Successfully saved connections"),
                        Has.Count.EqualTo(1),
                        "The save in between has to succeed, or this test proves nothing about the reset.");

            File.SetAttributes(_connectionsFile, FileAttributes.ReadOnly);
            Save(service, model);
        }
        finally
        {
            // The backups the saver takes are copies of the read-only file, and inherit the
            // attribute; Teardown could not delete the directory with any of them left.
            foreach (string file in Directory.GetFiles(_connectionsDirectory))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        IReadOnlyList<IMessage> failures = recorder.Matching(MessageClass.ErrorMsg, _connectionsFile);
        Assert.That(failures.Select(failure => failure.BoxKind == MessageBoxKind.None),
                    Is.EqualTo(s_shownThenLoggedThenShownAgain));
    }

    /// <summary>
    /// A save attempted while the file was read-only leaves a read-only backup behind. Once the
    /// file is writable again, the next save succeeds and the main window's ConnectionsSaved
    /// handler prunes that backup. Its delete used to throw into the save, which then reported
    /// that it could not save although the file had been written.
    /// </summary>
    [Test]
    public void PruningAReadOnlyBackupAfterASaveDoesNotReportTheSaveAsFailed()
    {
        var service = new ConnectionsService();
        ConnectionTreeModel model = XmlConnectionsSaverTests.ModelWithRootPassword("");
        File.WriteAllText(_connectionsFile, "<the last good connections file/>");
        // What FrmMain.ConnectionsServiceOnConnectionsSaved does, with a keep count of one.
        service.ConnectionsSaved += (sender, args) => FileBackupPruner.PruneBackupFiles(args.ConnectionFileName, 1);
        string[] readOnlyBackups;

        try
        {
            File.SetAttributes(_connectionsFile, FileAttributes.ReadOnly);
            Save(service, model);
            File.SetAttributes(_connectionsFile, FileAttributes.Normal);
            readOnlyBackups = Directory.GetFiles(_connectionsDirectory)
                                      .Where(file => file != _connectionsFile)
                                      .ToArray();
            Assert.That(readOnlyBackups, Is.Not.Empty, "The premise: the failed save took a backup.");
            Assert.That(readOnlyBackups.Select(File.GetAttributes),
                        Has.All.Matches<FileAttributes>(attributes => attributes.HasFlag(FileAttributes.ReadOnly)),
                        "The premise: the failed save left a read-only backup.");

            using var recorder = new MessageRecorder();
            Save(service, model);

            Assert.Multiple(() =>
            {
                Assert.That(recorder.Matching(MessageClass.ErrorMsg, _connectionsFile), Is.Empty);
                Assert.That(recorder.Matching(MessageClass.InformationMsg, "Successfully saved connections"),
                            Has.Count.EqualTo(1));
            });
        }
        finally
        {
            foreach (string file in Directory.GetFiles(_connectionsDirectory))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        Assert.That(readOnlyBackups.Where(File.Exists), Is.Empty, "The read-only backup was not pruned.");
    }

    /// <summary>
    /// A save skipped because no file is loaded leaves a trace in the log, once: autosave runs
    /// after every edit, and one line says all there is to say until a file is loaded.
    /// </summary>
    [Test]
    public void ASkippedSaveIsLoggedOnceAndOnlyInTheLog()
    {
        var service = new ConnectionsService();
        ConnectionTreeModel model = XmlConnectionsSaverTests.ModelWithRootPassword("");
        using var recorder = new MessageRecorder();

        service.SaveConnections(model, new SaveFilter(), _connectionsFile);
        service.SaveConnections(model, new SaveFilter(), _connectionsFile);

        IReadOnlyList<IMessage> warnings = recorder.Matching(MessageClass.WarningMsg, SkippedSaveText);
        Assert.Multiple(() =>
        {
            Assert.That(warnings.Select(warning => warning.BoxKind == MessageBoxKind.None),
                        Is.EqualTo(s_loggedOnlyOnce));
            Assert.That(File.Exists(_connectionsFile), Is.False);
        });
    }

    /// <summary>
    /// A batch that asked for a save saves once, when it ends. The request used to outlive the
    /// batch, so every later batch saved again, with nothing to save.
    /// </summary>
    [Test]
    public void ABatchSavesOnceAndALaterEmptyBatchDoesNotSave()
    {
        var service = new ConnectionsService
        {
            ConnectionTreeModel = XmlConnectionsSaverTests.ModelWithRootPassword(""),
            ConnectionFileName = _connectionsFile,
            IsConnectionsFileLoaded = true,
        };
        int saves = 0;
        service.ConnectionsSaved += (sender, args) => saves++;

        service.BeginBatchingSaves();
        service.SaveConnections();
        service.EndBatchingSaves();
        int savesAfterTheFirstBatch = saves;

        service.BeginBatchingSaves();
        service.EndBatchingSaves();

        Assert.Multiple(() =>
        {
            Assert.That(savesAfterTheFirstBatch, Is.EqualTo(1));
            Assert.That(saves, Is.EqualTo(1), "The empty batch saved again.");
        });
    }

    /// <summary>
    /// An autosave asked for inside a batch waits for the batch, and however many were asked
    /// for, one runs when it ends.
    /// </summary>
    /// <remarks>
    /// The test holds the save lock across the batch, as a long autosave would. An autosave
    /// thread started inside the batch would then still be waiting when the batch ended, and
    /// would save once it got the lock: more than one save.
    /// </remarks>
    [Test]
    public void AutosavesAskedForInABatchRunOnceWhenItEnds()
    {
        var service = new ConnectionsService
        {
            ConnectionTreeModel = XmlConnectionsSaverTests.ModelWithRootPassword(""),
            ConnectionFileName = _connectionsFile,
            IsConnectionsFileLoaded = true,
        };
        int saves = 0;
        using var saved = new ManualResetEventSlim();
        service.ConnectionsSaved += (sender, args) =>
        {
            Interlocked.Increment(ref saves);
            saved.Set();
        };

        Monitor.Enter(ConnectionsService.SaveLockForTests);
        try
        {
            service.BeginBatchingSaves();
            service.SaveConnectionsAsync();
            service.SaveConnectionsAsync();
            service.EndBatchingSaves();
        }
        finally
        {
            Monitor.Exit(ConnectionsService.SaveLockForTests);
        }

        bool savedAtTheEnd = saved.Wait(TimeSpan.FromSeconds(10));
        // A second autosave, had one been started, would be waiting for the lock or writing.
        Thread.Sleep(500);
        lock (ConnectionsService.SaveLockForTests)
        {
        }

        Assert.Multiple(() =>
        {
            Assert.That(savedAtTheEnd, Is.True, "The end of the batch did not save.");
            Assert.That(Volatile.Read(ref saves), Is.EqualTo(1));
            Assert.That(File.Exists(_connectionsFile), Is.True);
        });
    }

    /// <summary>
    /// A save made on the UI thread - at exit, File > Open's "save first", Save As - waits for
    /// an autosave that is still writing. It used to write the same file at the same time, and
    /// an autosave that had started before the last edit could finish after the exit save and
    /// leave the file without that edit.
    /// </summary>
    [Test]
    public void ASynchronousSaveWaitsForAnAutosaveThatHoldsTheSaveLock()
    {
        var service = new ConnectionsService();
        ConnectionTreeModel model = XmlConnectionsSaverTests.ModelWithRootPassword("");
        Task save;

        // What an autosave thread does for as long as it writes.
        Monitor.Enter(ConnectionsService.SaveLockForTests);
        try
        {
            save = Task.Run(() => Save(service, model));

            Assert.Multiple(() =>
            {
                Assert.That(save.Wait(TimeSpan.FromMilliseconds(500)), Is.False,
                            "The save finished while the autosave still held the lock.");
                Assert.That(File.Exists(_connectionsFile), Is.False);
            });
        }
        finally
        {
            Monitor.Exit(ConnectionsService.SaveLockForTests);
        }

        Assert.Multiple(() =>
        {
            Assert.That(save.Wait(TimeSpan.FromSeconds(30)), Is.True, "The save never finished.");
            Assert.That(File.Exists(_connectionsFile), Is.True);
        });
    }

    /// <summary>
    /// The export leaves passwords out by default; the connections file is where they live, so
    /// its save keeps writing them, encrypted.
    /// </summary>
    [Test]
    public void TheConnectionsFileSaveStillWritesPasswords()
    {
        const string password = "connection-password";
        ConnectionTreeModel model = XmlConnectionsSaverTests.ModelWithRootPassword("");
        ConnectionInfo connection = model.RootNodes[0].Children[0];
        connection.Password = password;
        connection.RDGatewayPassword = password;

        bool perValue = Settings.Default.ConnectionFilePerValueEncryption;
        try
        {
            // Per value, so the connection's attributes can be read without decrypting the file.
            Settings.Default.ConnectionFilePerValueEncryption = true;
            Save(new ConnectionsService(), model);
        }
        finally
        {
            Settings.Default.ConnectionFilePerValueEncryption = perValue;
        }

        XElement node = XDocument.Load(_connectionsFile).Descendants("Node").Single();
        Assert.Multiple(() =>
        {
            Assert.That(node.Attribute("Password")?.Value, Is.Not.Empty);
            Assert.That(node.Attribute("RDGatewayPassword")?.Value, Is.Not.Empty);
            Assert.That(File.ReadAllText(_connectionsFile), Does.Not.Contain(password));
        });
    }

    private void Save(ConnectionsService service, ConnectionTreeModel model)
    {
        service.SaveConnections(model, new SaveFilter(), _connectionsFile, forceSave: true);
    }
}
