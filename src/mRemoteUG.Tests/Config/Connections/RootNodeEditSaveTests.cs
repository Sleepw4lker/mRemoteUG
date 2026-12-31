using System.Diagnostics;

using mRemoteUG.Config.Connections;
using mRemoteUG.Config.Putty;
using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config.Connections;

/// <summary>
/// Renaming the root and setting, changing or removing the connections file password each save
/// the file once (#212). The password used to change the model only, so the file stayed
/// unprotected on disk until some later save; and a save that followed the grid's flag before the
/// dialog had given the password would have written the file with an empty one.
/// </summary>
/// <remarks>
/// The autosave is wired as the application wires it, with "save after every edit" on. The
/// property grid is not: a test sets the Password flag the way the grid does, then completes the
/// change as the config window does after the grid, with a stand-in for the password dialog.
/// The same wiring pins which other tree changes the autosave answers: a node added or removed
/// saves; a session opening or closing, the setting off, the application closing and a tree
/// that has been replaced by a load do not.
/// </remarks>
public class RootNodeEditSaveTests
{
    /// <summary>How long a test waits, once the saves it expects are in, for one more.</summary>
    private static readonly TimeSpan s_quietPeriod = TimeSpan.FromMilliseconds(500);

    // Snapshots taken by Setup and put back by Teardown: a load writes the first two, the
    // tests turn the third on.
    private bool _loadFromCustomLocation;
    private string _customPath = null!;
    private bool _saveAfterEveryEdit;

    // Rebuilt for every test in Setup: each test gets a file in a directory of its own.
    private string _connectionsFile = null!;
    private string _connectionsDirectory = null!;
    private ConnectionsService _service = null!;
    private RootNodeInfo _root = null!;
    private int _saves;
    private volatile bool _closing;

    [SetUp]
    public void Setup()
    {
        _loadFromCustomLocation = Settings.Default.LoadConsFromCustomLocation;
        _customPath = Settings.Default.CustomConsPath;
        _saveAfterEveryEdit = Settings.Default.SaveConnectionsAfterEveryEdit;
        Settings.Default.SaveConnectionsAfterEveryEdit = true;

        _connectionsFile = FileTestHelpers.NewTempFilePath(".xml");
        // NewTempFilePath returns a file inside a directory it has just created.
        _connectionsDirectory = Path.GetDirectoryName(_connectionsFile)!;

        _service = new ConnectionsService(new PuttySessionsManager());
        _closing = false;
        _ = new SaveConnectionsOnEdit(_service, () => _closing);
        _service.NewConnectionsFile(_connectionsFile);
        // Not null: NewConnectionsFile has just loaded the file it created.
        _root = _service.ConnectionTreeModel!.RootNodes
            .OfType<RootNodeInfo>()
            .First(root => root.Type == RootNodeType.Connection);
        _saves = 0;
        _service.ConnectionsSaved += (sender, args) => Interlocked.Increment(ref _saves);
    }

    [TearDown]
    public void Teardown()
    {
        // A save still writing would hold the directory open.
        lock (ConnectionsService.SaveLockForTests)
        {
        }

        Settings.Default.LoadConsFromCustomLocation = _loadFromCustomLocation;
        Settings.Default.CustomConsPath = _customPath;
        Settings.Default.SaveConnectionsAfterEveryEdit = _saveAfterEveryEdit;
        FileTestHelpers.DeleteDirectory(_connectionsDirectory);
    }

    [Test]
    public void RenamingTheRootSavesOnce()
    {
        _root.Name = "Renamed";

        Assert.Multiple(() =>
        {
            Assert.That(SettledSaveCount(1), Is.EqualTo(1));
            Assert.That(File.ReadAllText(_connectionsFile), Does.Contain("Name=\"Renamed\""));
        });
    }

    [Test]
    public void SettingAPasswordSavesOnceAndTheFileIsProtectedAtOnce()
    {
        using var recorder = new MessageRecorder();

        _root.Password = true;
        ConfigWindow.ApplyRootPasswordChange(_root, () => "secret", _service);

        // Read before waiting: the file has to be protected when the change returns.
        bool protectedWithSecret = OpensOnlyWithPassword(_connectionsFile, "secret");

        Assert.Multiple(() =>
        {
            Assert.That(protectedWithSecret, Is.True, "The file on disk is not protected with the new password.");
            Assert.That(SettledSaveCount(1), Is.EqualTo(1));
            // An autosave of the flag alone, before the dialog, has no password to write with and
            // fails, so it shows up here rather than in the count.
            Assert.That(recorder.Matching(MessageClass.ErrorMsg, _connectionsFile), Is.Empty);
        });
    }

    [Test]
    public void ChangingThePasswordSavesOnceAndTheFileTakesTheNewOne()
    {
        ProtectWith("old");

        // Already on; the grid sets it again.
        _root.Password = true;
        ConfigWindow.ApplyRootPasswordChange(_root, () => "new", _service);

        bool protectedWithNew = OpensOnlyWithPassword(_connectionsFile, "new");

        Assert.Multiple(() =>
        {
            Assert.That(protectedWithNew, Is.True, "The file on disk is not protected with the new password.");
            Assert.That(SettledSaveCount(1), Is.EqualTo(1));
        });
    }

    [Test]
    public void RemovingThePasswordSavesOnceAndTheFileIsUnprotected()
    {
        ProtectWith("old");

        _root.Password = false;
        ConfigWindow.ApplyRootPasswordChange(_root, () => "never asked", _service);

        bool stillProtected = OpensOnlyWithPassword(_connectionsFile, "old");

        Assert.Multiple(() =>
        {
            Assert.That(stillProtected, Is.False, "The file on disk is still protected.");
            Assert.That(SettledSaveCount(1), Is.EqualTo(1));
        });
    }

    [Test]
    public void CancellingThePasswordDialogDoesNotSave()
    {
        _root.Password = true;
        ConfigWindow.ApplyRootPasswordChange(_root, () => null, _service);

        Assert.Multiple(() =>
        {
            Assert.That(_root.Password, Is.False);
            Assert.That(SettledSaveCount(0), Is.Zero);
        });
    }

    /// <summary>
    /// A password change made inside a batch is saved when the batch ends, once, like any
    /// other save requested in it.
    /// </summary>
    [Test]
    public void APasswordSetInsideABatchSavesOnceWhenTheBatchEnds()
    {
        int savesInsideTheBatch;
        using (_service.BatchedSavingContext())
        {
            _root.Password = true;
            ConfigWindow.ApplyRootPasswordChange(_root, () => "secret", _service);
            savesInsideTheBatch = Volatile.Read(ref _saves);
        }

        Assert.Multiple(() =>
        {
            Assert.That(savesInsideTheBatch, Is.Zero);
            Assert.That(SettledSaveCount(1), Is.EqualTo(1));
            Assert.That(OpensOnlyWithPassword(_connectionsFile, "secret"), Is.True);
        });
    }

    /// <summary>
    /// A session opening or closing is not an edit. Saving on it re-serialised and re-encrypted
    /// the whole file on every connect and disconnect, while the session was still tearing down.
    /// </summary>
    [Test]
    public void OpeningOrClosingASessionDoesNotSave()
    {
        var connection = new ConnectionInfo { Name = "connection" };
        _root.AddChild(connection);
        Assume.That(SettledSaveCount(1), Is.EqualTo(1), "The premise: adding the connection saved.");
        Interlocked.Exchange(ref _saves, 0);
        var session = new DummyProtocol();

        connection.OpenConnections.Add(session);
        int savesAfterOpening = SettledSaveCount(0);
        connection.OpenConnections.Remove(session);
        int savesAfterClosing = SettledSaveCount(0);

        Assert.Multiple(() =>
        {
            Assert.That(savesAfterOpening, Is.Zero, "Opening a session saved the file.");
            Assert.That(savesAfterClosing, Is.Zero, "Closing a session saved the file.");
        });
    }

    [Test]
    public void AddingAConnectionSavesOnceAndTheFileHoldsIt()
    {
        _root.AddChild(new ConnectionInfo { Name = "added" });

        Assert.Multiple(() =>
        {
            Assert.That(SettledSaveCount(1), Is.EqualTo(1));
            Assert.That(NamesInFile(_connectionsFile), Does.Contain("added"));
        });
    }

    [Test]
    public void RemovingAConnectionSavesOnceAndTheFileNoLongerHoldsIt()
    {
        var connection = new ConnectionInfo { Name = "removed" };
        _root.AddChild(connection);
        SettledSaveCount(1);
        Assume.That(NamesInFile(_connectionsFile), Does.Contain("removed"), "The premise: the add was saved.");
        Interlocked.Exchange(ref _saves, 0);

        _root.RemoveChild(connection);

        Assert.Multiple(() =>
        {
            Assert.That(SettledSaveCount(1), Is.EqualTo(1));
            Assert.That(NamesInFile(_connectionsFile), Does.Not.Contain("removed"));
        });
    }

    [Test]
    public void WithSaveAfterEveryEditOffAnEditDoesNotSave()
    {
        Settings.Default.SaveConnectionsAfterEveryEdit = false;

        _root.Name = "Renamed";
        _root.AddChild(new ConnectionInfo { Name = "added" });

        Assert.Multiple(() =>
        {
            Assert.That(SettledSaveCount(0), Is.Zero);
            Assert.That(NamesInFile(_connectionsFile), Has.None.EqualTo("Renamed").And.None.EqualTo("added"));
        });
    }

    /// <summary>
    /// While the application closes, its exit save writes the file; an autosave then would
    /// race it.
    /// </summary>
    [Test]
    public void WhileTheApplicationClosesAnEditDoesNotSave()
    {
        _closing = true;

        _root.Name = "Renamed";
        _root.AddChild(new ConnectionInfo { Name = "added" });

        Assert.Multiple(() =>
        {
            Assert.That(SettledSaveCount(0), Is.Zero);
            Assert.That(NamesInFile(_connectionsFile), Has.None.EqualTo("Renamed").And.None.EqualTo("added"));
        });
    }

    /// <summary>
    /// A load replaces the tree, and the autosave lets go of the one before. Open sessions can
    /// still hold on to the old tree, and an edit there used to save the new file.
    /// </summary>
    [Test]
    public void AfterALoadAnEditToThePreviousTreeDoesNotSave()
    {
        RootNodeInfo previousRoot = _root;
        string otherFile = Path.Combine(_connectionsDirectory, "other.xml");
        _service.NewConnectionsFile(otherFile);
        Assume.That(_service.ConnectionFileName, Is.EqualTo(otherFile), "The premise: the new file is loaded.");
        SettledSaveCount(0);
        Interlocked.Exchange(ref _saves, 0);

        previousRoot.Name = "stale";
        previousRoot.AddChild(new ConnectionInfo { Name = "stale child" });

        Assert.Multiple(() =>
        {
            Assert.That(SettledSaveCount(0), Is.Zero);
            Assert.That(NamesInFile(otherFile), Has.None.EqualTo("stale").And.None.EqualTo("stale child"));
        });
    }

    /// <summary>Protects the loaded file with <paramref name="password"/>, then forgets the saves.</summary>
    private void ProtectWith(string password)
    {
        _root.PasswordString = password;
        _service.SaveConnections();
        SettledSaveCount(1);
        Assume.That(OpensOnlyWithPassword(_connectionsFile, password), Is.True);
        Interlocked.Exchange(ref _saves, 0);
    }

    /// <summary>
    /// The number of saves once <paramref name="atLeast"/> are in (or ten seconds have passed)
    /// and no further one has landed in the quiet period after. An autosave runs on a thread of
    /// its own, so a second save would come after the test's own action has returned.
    /// </summary>
    private int SettledSaveCount(int atLeast)
    {
        var waited = Stopwatch.StartNew();
        while (Volatile.Read(ref _saves) < atLeast && waited.Elapsed < TimeSpan.FromSeconds(10))
        {
            Thread.Sleep(20);
        }

        Thread.Sleep(s_quietPeriod);
        // One still writing finishes first.
        lock (ConnectionsService.SaveLockForTests)
        {
        }

        return Volatile.Read(ref _saves);
    }

    /// <summary>
    /// Whether the file on disk asks for a password, and opens with <paramref name="password"/>.
    /// </summary>
    private static bool OpensOnlyWithPassword(string connectionsFile, string password)
    {
        bool asked = false;
        var deserializer = new XmlConnectionsDeserializer(() =>
        {
            if (asked)
            {
                return null;
            }

            asked = true;
            return password;
        });

        string xml;
        lock (ConnectionsService.SaveLockForTests)
        {
            xml = File.ReadAllText(connectionsFile);
        }

        ConnectionTreeModel? model = deserializer.Deserialize(xml);
        return asked && model != null;
    }

    /// <summary>
    /// The names of every root and node in the file on disk. The test file is fully encrypted
    /// under an obfuscated slot, so the names are read by loading it, not from its text.
    /// </summary>
    private static List<string> NamesInFile(string connectionsFile)
    {
        string xml;
        lock (ConnectionsService.SaveLockForTests)
        {
            xml = File.ReadAllText(connectionsFile);
        }

        ConnectionTreeModel model = new XmlConnectionsDeserializer().Deserialize(xml)
                                    ?? throw new AssertionException($"'{connectionsFile}' did not load.");
        return
        [
            .. model.RootNodes.Select(root => root.Name),
            .. model.GetRecursiveChildList().Select(node => node.Name),
        ];
    }

    /// <summary>A session, as far as the tree can tell.</summary>
    private sealed class DummyProtocol : ProtocolBase
    {
    }
}
