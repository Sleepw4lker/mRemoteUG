using System.Xml.Linq;

using mRemoteUG.Config.Putty;
using mRemoteUG.Connection;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection;

/// <summary>
/// What the open connections file does when the security settings change, and the warning that a
/// file without a password is only obfuscated (ADR-0051).
/// </summary>
public class ConnectionsServiceFileSecurityTests
{
    private const string FilePassword = "a file password of some length";

    private string _file = null!;
    private string _directory = null!;
    private string _format = null!;
    private int _iterations;
    private bool _perValue;
    private bool _loadFromCustomLocation;
    private string _customPath = null!;
    private string _obfuscationShown = null!;

    [SetUp]
    public void Setup()
    {
        _format = Settings.Default.ConnectionFileFormat;
        _iterations = Settings.Default.ConnectionFileKdfIterations;
        _perValue = Settings.Default.ConnectionFilePerValueEncryption;
        _loadFromCustomLocation = Settings.Default.LoadConsFromCustomLocation;
        _customPath = Settings.Default.CustomConsPath;
        _obfuscationShown = Settings.Default.ConnectionFileObfuscationShown;
        Settings.Default.ConnectionFileObfuscationShown = "";
        Settings.Default.ConnectionFileFormat = EncryptionProfile.ConfVersion30;
        Settings.Default.ConnectionFileKdfIterations = ConfVersion30Iterations.Minimum;
        Settings.Default.ConnectionFilePerValueEncryption = false;

        _file = FileTestHelpers.NewTempFilePath(".xml");
        _directory = Path.GetDirectoryName(_file)!;
    }

    [TearDown]
    public void Teardown()
    {
        Settings.Default.ConnectionFileFormat = _format;
        Settings.Default.ConnectionFileKdfIterations = _iterations;
        Settings.Default.ConnectionFilePerValueEncryption = _perValue;
        Settings.Default.LoadConsFromCustomLocation = _loadFromCustomLocation;
        Settings.Default.CustomConsPath = _customPath;
        Settings.Default.ConnectionFileObfuscationShown = _obfuscationShown;
        FileTestHelpers.DeleteDirectory(_directory);
    }

    /// <summary>
    /// A new strength in Options applies to the open 3.0 file at once: its key is re-wrapped at the
    /// new count and the file saved, with the same file key.
    /// </summary>
    [Test]
    public void ANewStrengthReWrapsTheOpen30FileAndSavesIt()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        var before = (ConfVersion30FileCryptography)service.ConnectionTreeModel!.FileCryptography!;

        service.ApplyConfVersion30Settings(150_000);

        var after = (ConfVersion30FileCryptography)service.ConnectionTreeModel!.FileCryptography!;
        Assert.Multiple(() =>
        {
            Assert.That(after.FileKeyId, Is.EqualTo(before.FileKeyId));
            Assert.That(after.Slot.Iterations, Is.EqualTo(150_000));
            Assert.That(SlotOnDisk().Attribute("Iterations")?.Value, Is.EqualTo("150000"));
        });
    }

    [Test]
    public void ANewScopeSavesTheOpen30FileInIt()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        Assume.That(XDocument.Load(_file).Root?.Element("EncryptedContent"), Is.Not.Null);

        Settings.Default.ConnectionFilePerValueEncryption = true;
        service.ApplyConfVersion30Settings(null);

        Assert.That(XDocument.Load(_file).Root?.Element("EncryptedContent"), Is.Null);
    }

    [Test]
    public void UnchangedSettingsDoNotSave()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        DateTime written = File.GetLastWriteTimeUtc(_file);
        File.SetLastWriteTimeUtc(_file, written.AddMinutes(-5));

        service.ApplyConfVersion30Settings(null);
        service.ApplyConfVersion30Settings(ConfVersion30Iterations.Minimum);

        Assert.That(File.GetLastWriteTimeUtc(_file), Is.EqualTo(written.AddMinutes(-5)));
    }

    [Test]
    public void AFileWithoutAPasswordIsWarnedAboutOncePerSession()
    {
        using var recorder = new MessageRecorder();
        ConnectionsService service = NewService();

        service.NewConnectionsFile(_file);
        service.SaveConnections();
        service.LoadConnections(false, _file);

        Assert.That(recorder.Matching(MessageClass.WarningMsg, Language.strConnectionFileObfuscatedWarning),
                    Has.Count.EqualTo(1));
    }

    [Test]
    public void AFileWithAPasswordIsNotWarnedAbout()
    {
        using var recorder = new MessageRecorder();

        ServiceWithOpenFile(FilePassword).SaveConnections();

        Assert.That(recorder.Matching(MessageClass.WarningMsg, Language.strConnectionFileObfuscatedWarning),
                    Is.Empty);
    }

    /// <summary>
    /// Opening a file without a password warns on its own, before anything is saved: the save
    /// warns too, and a test that saves first cannot tell the two apart.
    /// </summary>
    [Test]
    public void OpeningAFileWithoutAPasswordWarnsBeforeAnySave()
    {
        ConnectionsService writer = NewService();
        writer.NewConnectionsFile(_file);
        writer.SaveConnections();
        using var recorder = new MessageRecorder();

        NewService().LoadConnections(false, _file);

        Assert.That(recorder.Matching(MessageClass.WarningMsg, Language.strConnectionFileObfuscatedWarning),
                    Has.Count.EqualTo(1));
    }

    /// <summary>Saving a file without a password warns, though it was never opened from disk.</summary>
    [Test]
    public void SavingAFileWithoutAPasswordWarns()
    {
        var model = new ConnectionTreeModel();
        model.AddRootNode(new RootNodeInfo(RootNodeType.Connection));
        using var recorder = new MessageRecorder();

        NewService().SaveConnections(model, new SaveFilter(), _file, forceSave: true);

        Assert.That(recorder.Matching(MessageClass.WarningMsg, Language.strConnectionFileObfuscatedWarning),
                    Has.Count.EqualTo(1));
    }

    /// <summary>
    /// The box is shown once per file, not on every start: a new service, as after a restart, only
    /// logs the warning. Until a box has shown it, it counts as not seen (ADR-0065).
    /// </summary>
    [Test]
    public void TheWarningIsShownOncePerFileAcrossSessionsAndThenOnlyLogged()
    {
        IMessage neverShown = WarningOf(service => service.NewConnectionsFile(_file));
        IMessage shown = WarningOf(service => service.LoadConnections(false, _file));
        shown.BoxShown?.Invoke();
        IMessage afterwards = WarningOf(service => service.LoadConnections(false, _file.ToUpperInvariant()));
        IMessage otherFile = WarningOf(service => service.NewConnectionsFile(_file + ".other.xml"));

        Assert.Multiple(() =>
        {
            Assert.That(neverShown.BoxKind, Is.EqualTo(MessageBoxKind.Background));
            Assert.That(shown.BoxKind, Is.EqualTo(MessageBoxKind.Background));
            Assert.That(afterwards.BoxKind, Is.EqualTo(MessageBoxKind.None));
            Assert.That(otherFile.BoxKind, Is.EqualTo(MessageBoxKind.Background));
        });
    }

    [Test]
    public void AFileThatLosesItsPasswordAgainIsShownAgain()
    {
        ConnectionsService service = ServiceWithOpenFile("");
        RootNodeInfo root = service.ConnectionTreeModel!.RootNodes.OfType<RootNodeInfo>().First();
        Settings.Default.ConnectionFileObfuscationShown = _file;

        service.ChangeFilePassword(root, FilePassword);
        string rememberedWhileEncrypted = Settings.Default.ConnectionFileObfuscationShown;
        using var recorder = new MessageRecorder();
        service.ChangeFilePassword(root, null);

        Assert.Multiple(() =>
        {
            Assert.That(rememberedWhileEncrypted, Is.Empty);
            Assert.That(recorder.Matching(MessageClass.WarningMsg, Language.strConnectionFileObfuscatedWarning)
                                .Select(message => message.BoxKind).ToList(),
                        Has.Count.EqualTo(1).And.All.EqualTo(MessageBoxKind.Background));
        });
    }

    /// <summary>The one warning a new session reports for what <paramref name="act"/> does.</summary>
    private static IMessage WarningOf(Action<ConnectionsService> act)
    {
        using var recorder = new MessageRecorder();
        act(NewService());
        return recorder.Matching(MessageClass.WarningMsg, Language.strConnectionFileObfuscatedWarning).Single();
    }

    /// <summary>
    /// A file not yet given 3.0 cryptography (a 2.9 file, or a model before its first save) is only
    /// obfuscated exactly when its connection root has no password.
    /// </summary>
    [TestCase("", true)]
    [TestCase(FilePassword, false)]
    public void WithoutA30FileTheRootPasswordDecidesWhetherItIsOnlyObfuscated(string password, bool obfuscated)
    {
        var model = new ConnectionTreeModel();
        model.AddRootNode(new RootNodeInfo(RootNodeType.Connection) { PasswordString = password });
        Assume.That(model.FileCryptography, Is.Null);

        Assert.That(ConnectionsService.IsOnlyObfuscated(model), Is.EqualTo(obfuscated));
    }

    /// <summary>
    /// Only the connection root counts: a model with nothing but a PuTTY sessions root has no
    /// file password to miss.
    /// </summary>
    [Test]
    public void WithoutAConnectionRootAModelIsNotOnlyObfuscated()
    {
        var model = new ConnectionTreeModel();
        model.AddRootNode(new RootPuttySessionsNodeInfo());

        Assert.That(ConnectionsService.IsOnlyObfuscated(model), Is.False);
    }

    private ConnectionsService ServiceWithOpenFile(string password)
    {
        var model = new ConnectionTreeModel();
        model.AddRootNode(new RootNodeInfo(RootNodeType.Connection) { PasswordString = password });
        ConnectionsService service = NewService();
        service.SaveConnections(model, new SaveFilter(), _file, forceSave: true);
        service.ConnectionTreeModel = model;
        service.IsConnectionsFileLoaded = true;
        return service;
    }

    private XElement SlotOnDisk()
    {
        return XDocument.Load(_file).Root?.Element("KeySlot") ?? throw new AssertionException("no key slot");
    }

    private static ConnectionsService NewService()
    {
        return new ConnectionsService(new PuttySessionsManager());
    }
}
