using mRemoteUG.App;
using mRemoteUG.Config.Putty;
using mRemoteUG.Connection;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.App;

/// <summary>
/// A failed load is handled by how it was started, not by the name of the file. File &gt; Open
/// that fails says why, keeps the model in use and asks again, and never ends the application;
/// a failed load at startup asks what to do about the unreadable file
/// (<see cref="RuntimeUnreadableStartupFileTests"/>), and a missing startup file asks as before.
/// </summary>
[NonParallelizable]
public class RuntimeLoadConnectionsTests
{
    private const string NotXml = "this is not XML";

    // The buttons of the dialog shown for a missing startup file, by index. Import (2) is not
    // driven here: it shows an open-file dialog of its own.
    private const int CreateAnswer = 0;
    private const int OpenAnswer = 1;
    private const int ExitAnswer = 3;

    // Snapshots taken by Setup and put back by Teardown: a load writes both settings, and the
    // seams are process-wide.
    private bool _loadFromCustomLocation;
    private string _customPath = null!;
    private Func<string?> _chooseConnectionsFile = null!;
    private Action<string, string> _showOpenFailed = null!;
    private Func<string, string, UnreadableStartupFileChoice?> _askAboutUnreadableStartupFile = null!;
    private Func<int> _askAboutMissingStartupFile = null!;
    private Action _exitApplication = null!;

    private string _openFile = null!;
    private string _directory = null!;

    private readonly Queue<string?> _chosenFiles = new Queue<string?>();
    private readonly List<(string Heading, string Explanation)> _shownFailures =
        new List<(string Heading, string Explanation)>();
    private readonly List<string> _startupFailures = new List<string>();
    private readonly List<string> _passwordPrompts = new List<string>();
    private int _dialogsShown;
    private readonly Queue<int> _answers = new Queue<int>();
    private int _asked;
    private int _exits;

    [SetUp]
    public void Setup()
    {
        _loadFromCustomLocation = Settings.Default.LoadConsFromCustomLocation;
        _customPath = Settings.Default.CustomConsPath;
        _chooseConnectionsFile = Runtime.ChooseConnectionsFile;
        _showOpenFailed = Runtime.ShowOpenFailed;
        _askAboutUnreadableStartupFile = Runtime.AskAboutUnreadableStartupFile;
        _askAboutMissingStartupFile = Runtime.AskAboutMissingStartupFile;
        _exitApplication = Runtime.ExitApplication;

        _openFile = FileTestHelpers.NewTempFilePath(".xml");
        // NewTempFilePath returns a file inside a directory it has just created.
        _directory = Path.GetDirectoryName(_openFile)!;

        _chosenFiles.Clear();
        _shownFailures.Clear();
        _startupFailures.Clear();
        _dialogsShown = 0;
        _answers.Clear();
        _asked = 0;
        _exits = 0;

        // An empty queue answers Cancel, so a test that asks too often ends rather than hangs.
        Runtime.ChooseConnectionsFile = () =>
        {
            _dialogsShown++;
            return _chosenFiles.Count > 0 ? _chosenFiles.Dequeue() : null;
        };
        Runtime.ShowOpenFailed = (heading, explanation) => _shownFailures.Add((heading, explanation));
        // Every answer is Exit, so a test that reaches it ends rather than hangs.
        Runtime.AskAboutUnreadableStartupFile = (fileName, _) =>
        {
            _startupFailures.Add(fileName);
            return UnreadableStartupFileChoice.Exit;
        };
        // An empty queue answers Exit, for the same reason.
        Runtime.AskAboutMissingStartupFile = () =>
        {
            _asked++;
            return _answers.Count > 0 ? _answers.Dequeue() : ExitAnswer;
        };
        Runtime.ExitApplication = () => _exits++;
    }

    [TearDown]
    public void Teardown()
    {
        Runtime.ChooseConnectionsFile = _chooseConnectionsFile;
        Runtime.ShowOpenFailed = _showOpenFailed;
        Runtime.AskAboutUnreadableStartupFile = _askAboutUnreadableStartupFile;
        Runtime.AskAboutMissingStartupFile = _askAboutMissingStartupFile;
        Runtime.ExitApplication = _exitApplication;
        Settings.Default.LoadConsFromCustomLocation = _loadFromCustomLocation;
        Settings.Default.CustomConsPath = _customPath;
        FileTestHelpers.DeleteDirectory(_directory);
    }

    /// <summary>
    /// #308: the reason used to go to the log only, and the open-file dialog came back without
    /// a word.
    /// </summary>
    [Test]
    public void AFailedOpenOfAnotherFileSaysWhyKeepsTheOpenFileAndAsksAgain()
    {
        ConnectionsService service = NewService();
        service.NewConnectionsFile(_openFile);
        ConnectionTreeModel? openModel = service.ConnectionTreeModel;
        Assume.That(openModel, Is.Not.Null);
        string brokenFile = Path.Combine(_directory, "broken.xml");
        File.WriteAllText(brokenFile, NotXml);
        string reason = ReasonItFailsToLoad(brokenFile);
        _chosenFiles.Enqueue(brokenFile);

        Runtime.LoadConnections(service, ConnectionsLoadReason.UserOpen);

        AssertSaidWhyKeptTheModelAndAskedAgain(service, openModel, brokenFile, reason);
    }

    /// <summary>
    /// #207: File &gt; Open of the file already open, which now fails to load, used to be taken for
    /// a failed startup - a message box, then the application quit. Another spelling of the same
    /// path took the other branch instead, so neither may decide.
    /// </summary>
    [TestCase(false, TestName = "AFailedReopenOfTheOpenFileSaysWhyKeepsItsModelAndDoesNotExit")]
    [TestCase(true, TestName = "AFailedReopenOfTheOpenFileSpelledDifferentlySaysWhyKeepsItsModelAndDoesNotExit")]
    public void AFailedReopenOfTheOpenFileSaysWhyKeepsItsModelAndDoesNotExit(bool spelledDifferently)
    {
        ConnectionsService service = NewService();
        service.NewConnectionsFile(_openFile);
        ConnectionTreeModel? openModel = service.ConnectionTreeModel;
        Assume.That(openModel, Is.Not.Null);
        Assume.That(ConnectionsService.GetStartupConnectionFileName(), Is.EqualTo(_openFile));
        File.WriteAllText(_openFile, NotXml);
        string reason = ReasonItFailsToLoad(_openFile);
        string chosenFile = spelledDifferently
            ? Path.Combine(_directory, ".", Path.GetFileName(_openFile))
            : _openFile;
        _chosenFiles.Enqueue(chosenFile);

        Runtime.LoadConnections(service, ConnectionsLoadReason.UserOpen);

        AssertSaidWhyKeptTheModelAndAskedAgain(service, openModel, chosenFile, reason);

        // Still saveable: the save writes the model back over the damaged file.
        service.SaveConnections();
        Assert.That(() => NewService().LoadConnections(false, _openFile), Throws.Nothing);
    }

    /// <summary>
    /// #463: a cancelled password prompt used to put up a dialog of its own from inside the load,
    /// offering to create a new file. It is now a failed load like any other: File &gt; Open says
    /// why and asks for a file again.
    /// </summary>
    [Test]
    public void AFileOpenWhosePasswordPromptIsCancelledSaysWhyKeepsTheOpenFileAndAsksAgain()
    {
        ConnectionsService service = NewService();
        service.NewConnectionsFile(_openFile);
        ConnectionTreeModel? openModel = service.ConnectionTreeModel;
        Assume.That(openModel, Is.Not.Null);
        string passwordFile = Path.Combine(_directory, "password.xml");
        WritePasswordFile(passwordFile);
        service.AskForFilePassword = file =>
        {
            _passwordPrompts.Add(file);
            return null;
        };
        _chosenFiles.Enqueue(passwordFile);

        Runtime.LoadConnections(service, ConnectionsLoadReason.UserOpen);

        Assert.That(_passwordPrompts, Is.EqualTo(new[] { passwordFile }), "Asked for the password once.");
        AssertSaidWhyKeptTheModelAndAskedAgain(service, openModel, passwordFile, "password");
    }

    [Test]
    public void AFailedStartupLoadTakesTheStartupPath()
    {
        string brokenFile = Path.Combine(_directory, "broken.xml");
        File.WriteAllText(brokenFile, NotXml);
        Settings.Default.LoadConsFromCustomLocation = true;
        Settings.Default.CustomConsPath = brokenFile;
        ConnectionsService service = NewService();

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(_startupFailures, Is.EqualTo(new[] { brokenFile }));
            Assert.That(_shownFailures, Is.Empty);
            Assert.That(_dialogsShown, Is.Zero);
            Assert.That(service.ConnectionTreeModel, Is.Null);
            Assert.That(service.IsConnectionsFileLoaded, Is.False);
        });
    }

    /// <summary>
    /// A missing startup file is not a failed load: the user is asked what to do, and Create
    /// makes the file where startup looked for it and loads it.
    /// </summary>
    [Test]
    public void AMissingStartupFileTheUserCreatesIsCreatedThereAndLoaded()
    {
        string startup = MissingStartupFile();
        ConnectionsService service = NewService();
        _answers.Enqueue(CreateAnswer);

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Is.EqualTo(1), "Asked once.");
            Assert.That(File.Exists(startup), Is.True, "The file is created at the startup path.");
            Assert.That(service.ConnectionTreeModel, Is.Not.Null);
            Assert.That(service.ConnectionFileName, Is.EqualTo(startup));
            Assert.That(_dialogsShown, Is.Zero, "Create shows no open-file dialog.");
            Assert.That(_exits, Is.Zero);
            Assert.That(_startupFailures, Is.Empty, "A missing file is not an unreadable one.");
        });
    }

    /// <summary>An open-file dialog cancelled leaves nothing loaded, so the question comes back.</summary>
    [Test]
    public void AMissingStartupFileAsksAgainWhenTheOpenIsCancelled()
    {
        string startup = MissingStartupFile();
        ConnectionsService service = NewService();
        _answers.Enqueue(OpenAnswer);
        _answers.Enqueue(CreateAnswer);

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Is.EqualTo(2), "Asked again after the cancelled open.");
            Assert.That(_startupFailures, Is.Empty, "A missing file is not an unreadable one.");
            Assert.That(_dialogsShown, Is.EqualTo(1), "Open shows the open-file dialog.");
            Assert.That(File.Exists(startup), Is.True);
            Assert.That(service.ConnectionTreeModel, Is.Not.Null);
            Assert.That(_exits, Is.Zero);
        });
    }

    [Test]
    public void AMissingStartupFileOpensTheFileTheUserChooses()
    {
        string other = Path.Combine(_directory, "other.xml");
        // First: loading a file makes it the startup file.
        NewService().NewConnectionsFile(other);
        string startup = MissingStartupFile();
        ConnectionsService service = NewService();
        _chosenFiles.Enqueue(other);
        _answers.Enqueue(OpenAnswer);

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Is.EqualTo(1));
            Assert.That(_dialogsShown, Is.EqualTo(1));
            Assert.That(service.ConnectionTreeModel, Is.Not.Null);
            Assert.That(service.ConnectionFileName, Is.EqualTo(other));
            Assert.That(File.Exists(startup), Is.False, "Open creates nothing at the startup path.");
            Assert.That(_startupFailures, Is.Empty, "A missing file is not an unreadable one.");
            Assert.That(_exits, Is.Zero);
        });
    }

    [Test]
    public void AMissingStartupFileExitsWhenTheUserChoosesExit()
    {
        string startup = MissingStartupFile();
        ConnectionsService service = NewService();
        _answers.Enqueue(ExitAnswer);
        using var messages = new MessageRecorder();

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(messages.Matching(MessageClass.InformationMsg, startup), Has.Count.EqualTo(1),
                        "The log says which file was missing.");
            Assert.That(_asked, Is.EqualTo(1), "Exit stops asking.");
            Assert.That(_exits, Is.EqualTo(1));
            Assert.That(File.Exists(startup), Is.False, "Exit creates nothing.");
            Assert.That(_startupFailures, Is.Empty, "A missing file is not an unreadable one.");
            Assert.That(service.ConnectionTreeModel, Is.Null);
            Assert.That(_dialogsShown, Is.Zero);
        });
    }

    /// <summary>
    /// A Create that fails leaves no model, so the question comes back rather than startup going
    /// on without one: the main menu assumes a model.
    /// </summary>
    [Test]
    public void AMissingStartupFileAsksAgainWhenCreatingItFails()
    {
        // A directory cannot be created where a file already is.
        File.WriteAllText(_openFile, "");
        MissingStartupFile(Path.Combine(_openFile, "missing.xml"));
        ConnectionsService service = NewService();
        _answers.Enqueue(CreateAnswer);
        _answers.Enqueue(ExitAnswer);

        Runtime.LoadConnections(service, ConnectionsLoadReason.Startup);

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Is.EqualTo(2), "Asked again after the failed create.");
            Assert.That(_startupFailures, Is.Empty, "A missing file is not an unreadable one.");
            Assert.That(_exits, Is.EqualTo(1));
            Assert.That(service.ConnectionTreeModel, Is.Null);
        });
    }

    /// <summary>
    /// Writes a connections file at <paramref name="file"/> that opens only with a password, then
    /// puts the startup settings back: creating a file makes it the startup file.
    /// </summary>
    internal static void WritePasswordFile(string file)
    {
        bool loadFromCustomLocation = Settings.Default.LoadConsFromCustomLocation;
        string customPath = Settings.Default.CustomConsPath;
        ConnectionsService service = NewService();
        service.NewConnectionsFile(file);
        // Not null: NewConnectionsFile has just loaded the file it created.
        service.ConnectionTreeModel!.RootNodes.OfType<RootNodeInfo>().First().PasswordString = "secret";
        Assume.That(service.SaveConnections(), Is.EqualTo(ConnectionsSaveResult.Saved));
        Settings.Default.LoadConsFromCustomLocation = loadFromCustomLocation;
        Settings.Default.CustomConsPath = customPath;
    }

    /// <summary>Points the startup path at a file that does not exist, and returns it.</summary>
    private string MissingStartupFile(string? path = null)
    {
        string startup = path ?? Path.Combine(_directory, "missing.xml");
        Settings.Default.LoadConsFromCustomLocation = true;
        Settings.Default.CustomConsPath = startup;
        Assume.That(File.Exists(startup), Is.False);
        return startup;
    }

    private void AssertSaidWhyKeptTheModelAndAskedAgain(
        ConnectionsService service,
        ConnectionTreeModel? openModel,
        string chosenFile,
        string reason)
    {
        Assert.Multiple(() =>
        {
            Assert.That(_shownFailures, Has.Count.EqualTo(1), "The failure is shown, once.");
            Assert.That(_shownFailures.Select(failure => failure.Heading),
                        Has.All.Contains(chosenFile));
            Assert.That(_shownFailures.Select(failure => failure.Explanation),
                        Has.All.Contains(reason));
            Assert.That(_startupFailures, Is.Empty, "A File > Open never ends the application.");
            Assert.That(_dialogsShown, Is.EqualTo(2), "The open-file dialog is shown again.");
            Assert.That(service.ConnectionTreeModel, Is.SameAs(openModel));
            Assert.That(service.IsConnectionsFileLoaded, Is.True);
            Assert.That(service.ConnectionFileName, Is.EqualTo(_openFile));
        });
    }

    /// <summary>The message of the exception a load of the file throws, read rather than written here.</summary>
    private static string ReasonItFailsToLoad(string file)
    {
        return Assert.Catch(() => NewService().LoadConnections(false, file))!.Message;
    }

    /// <summary>A service of its own, so the process-wide Runtime.ConnectionsService is untouched.</summary>
    internal static ConnectionsService NewService()
    {
        return new ConnectionsService(new PuttySessionsManager());
    }
}
