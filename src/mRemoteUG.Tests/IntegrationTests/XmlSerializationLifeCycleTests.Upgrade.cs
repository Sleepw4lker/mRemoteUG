using System.Xml.Linq;

using mRemoteUG.App;
using mRemoteUG.Config.Connections;
using mRemoteUG.Config.DataProviders;
using mRemoteUG.Config.Putty;
using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Connection;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Security.SymmetricEncryption;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.IntegrationTests;

/// <summary>
/// The life of a connections file across the 2.9 to 3.0 upgrade (ADR-0051, "Migration"): a file is
/// saved in the format it was read in until the user agrees to upgrade, the upgrade keeps a copy of
/// the 2.9 file that the rolling backup never prunes, "Never" is remembered, a new file is 3.0,
/// and the 2.9 export is a file a 2.9 reader opens.
/// </summary>
/// <remarks>
/// Real files in a directory of the test's own, through a <see cref="ConnectionsService"/> of the
/// test's own. Every setting a load or save reads or writes is put back afterwards and never
/// saved, so the real user.config is untouched.
/// </remarks>
public partial class XmlSerializationLifeCycleTests
{
    private string _lifeCycleDirectory = null!;
    private string _lifeCycleFile = null!;
    private Func<string, ConnectionsFileUpgradeAnswer> _askToUpgrade = null!;
    private readonly List<string> _upgradePrompts = new List<string>();
    private ConnectionsFileUpgradeAnswer _upgradeAnswer;
    private Dictionary<string, object?> _savedSettings = null!;

    private static readonly string[] s_settingsTouched =
    [
        nameof(Settings.ConnectionFileFormat),
        nameof(Settings.ConnectionFileUpgradePolicy),
        nameof(Settings.ConnectionFileNeverUpgrade),
        nameof(Settings.ConnectionFileKdfIterations),
        nameof(Settings.ConnectionFilePerValueEncryption),
        nameof(Settings.BackupFileNameFormat),
        nameof(Settings.BackupFileEnabled),
        nameof(Settings.BackupFileKeepCount),
        nameof(Settings.LoadConsFromCustomLocation),
        nameof(Settings.CustomConsPath),
    ];

    [SetUp]
    public void SetupLifeCycle()
    {
        _savedSettings = s_settingsTouched.ToDictionary(name => name, name => (object?)Settings.Default[name]);
        Settings.Default.ConnectionFileFormat = EncryptionProfile.ConfVersion30;
        Settings.Default.ConnectionFileUpgradePolicy = nameof(ConnectionsFileUpgradePolicy.Ask);
        Settings.Default.ConnectionFileNeverUpgrade = "";
        Settings.Default.ConnectionFileKdfIterations = ConfVersion30Iterations.Minimum;
        Settings.Default.ConnectionFilePerValueEncryption = false;
        Settings.Default.BackupFileEnabled = true;
        Settings.Default.BackupFileKeepCount = 10;

        _lifeCycleFile = FileTestHelpers.NewTempFilePath(".xml");
        // NewTempFilePath returns a file inside a directory it has just created.
        _lifeCycleDirectory = Path.GetDirectoryName(_lifeCycleFile)!;

        _upgradePrompts.Clear();
        _upgradeAnswer = ConnectionsFileUpgradeAnswer.Later;
        _askToUpgrade = ConnectionsFileUpgrade.AskToUpgrade;
        ConnectionsFileUpgrade.AskToUpgrade = path =>
        {
            _upgradePrompts.Add(path);
            return _upgradeAnswer;
        };
    }

    [TearDown]
    public void TeardownLifeCycle()
    {
        ConnectionsFileUpgrade.AskToUpgrade = _askToUpgrade;
        foreach (KeyValuePair<string, object?> setting in _savedSettings)
        {
            Settings.Default[setting.Key] = setting.Value;
        }

        FileTestHelpers.DeleteDirectory(_lifeCycleDirectory);
    }

    [Test]
    public void A29FileOpenedAndEditedStays29()
    {
        Write29File(_lifeCycleFile);
        ConnectionsService service = NewLifeCycleService();

        service.LoadConnections(false, _lifeCycleFile);
        RenameFirstConnection(service, "edited");
        service.SaveConnections();

        Assert.Multiple(() =>
        {
            Assert.That(_upgradePrompts, Is.EqualTo(new[] { _lifeCycleFile }), "Ask is the default policy.");
            Assert.That(ConfVersionOf(_lifeCycleFile), Is.EqualTo("2.9"));
            Assert.That(File.ReadAllText(_lifeCycleFile), Does.Contain("Name=\"edited\""));
            Assert.That(Directory.Exists(ConnectionsFileUpgrade.CopyFolder(_lifeCycleFile)), Is.False);
        });
    }

    [Test]
    public void UpgradeNowWritesThePre30CopyAndThen30()
    {
        Write29File(_lifeCycleFile);
        byte[] original29 = File.ReadAllBytes(_lifeCycleFile);
        _upgradeAnswer = ConnectionsFileUpgradeAnswer.UpgradeNow;
        ConnectionsService service = NewLifeCycleService();

        service.LoadConnections(false, _lifeCycleFile);

        string copy = Path.Combine(ConnectionsFileUpgrade.CopyFolder(_lifeCycleFile), Path.GetFileName(_lifeCycleFile));
        Assert.Multiple(() =>
        {
            Assert.That(File.Exists(copy), Is.True, "the pre-3.0 copy");
            Assert.That(File.ReadAllBytes(copy), Is.EqualTo(original29), "the copy is the 2.9 file as it was");
            Assert.That(ConfVersionOf(_lifeCycleFile), Is.EqualTo("3.0"), "saved as 3.0 at once");
            Assert.That(service.ConnectionTreeModel?.FileCryptography, Is.InstanceOf<ConfVersion30FileCryptography>());
        });

        // And it opens again as 3.0, with nothing asked.
        ConnectionsService reopened = NewLifeCycleService();
        reopened.LoadConnections(false, _lifeCycleFile);
        Assert.Multiple(() =>
        {
            Assert.That(_upgradePrompts, Has.Count.EqualTo(1));
            Assert.That(reopened.ConnectionTreeModel?.GetRecursiveChildList().Select(node => node.Name),
                        Does.Contain("con0"));
        });
    }

    /// <summary>
    /// The one place the user learns where the copy from before the upgrade is, after an action of
    /// theirs, so it is shown and not only logged (#517).
    /// </summary>
    [Test]
    public void AnUpgradeShowsWhereTheCopyIs()
    {
        Write29File(_lifeCycleFile);
        ConnectionsService service = NewLifeCycleService();
        service.LoadConnections(false, _lifeCycleFile);
        ConnectionTreeModel model = service.ConnectionTreeModel ?? throw new AssertionException("nothing loaded");
        using var recorder = new MessageRecorder();

        bool upgraded = service.UpgradeConnectionsFile(_lifeCycleFile, model);

        string copy = Path.Combine(ConnectionsFileUpgrade.CopyFolder(_lifeCycleFile), Path.GetFileName(_lifeCycleFile));
        Assert.Multiple(() =>
        {
            Assert.That(upgraded, Is.True);
            Assert.That(recorder.Matching(MessageClass.InformationMsg, copy).Select(message => message.BoxKind),
                        Is.EqualTo(new[] { MessageBoxKind.UserAction }));
        });
    }

    /// <summary>
    /// An upgrade whose save fails puts the 2.9 cryptography back. Otherwise the model would
    /// say 3.0 while the file on disk is 2.9, and the next save would upgrade, silently, a file
    /// whose upgrade the user had just seen fail.
    /// </summary>
    [Test]
    public void AnUpgradeWhoseSaveFailsLeavesTheFileAndTheModelAt29()
    {
        Write29File(_lifeCycleFile);
        ConnectionsService service = NewLifeCycleService();
        service.LoadConnections(false, _lifeCycleFile);
        ConnectionTreeModel model = service.ConnectionTreeModel ?? throw new AssertionException("nothing loaded");
        Assume.That(model.FileCryptography, Is.InstanceOf<ConfVersion29FileCryptography>(),
                    "The premise: \"Later\" kept the file at 2.9.");
        byte[] before = File.ReadAllBytes(_lifeCycleFile);
        bool upgraded;
        byte[] after;
        using var recorder = new MessageRecorder();

        File.SetAttributes(_lifeCycleFile, FileAttributes.ReadOnly);
        try
        {
            upgraded = service.UpgradeConnectionsFile(_lifeCycleFile, model);
            after = File.ReadAllBytes(_lifeCycleFile);
        }
        finally
        {
            // The backup and the pre-3.0 copy are copies of the read-only file, and inherit the
            // attribute; Teardown could not delete the directory with any of them left.
            foreach (string file in Directory.GetFiles(_lifeCycleDirectory, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(upgraded, Is.False);
            Assert.That(model.FileCryptography, Is.InstanceOf<ConfVersion29FileCryptography>());
            Assert.That(after, Is.EqualTo(before));
            Assert.That(recorder.Matching(MessageClass.WarningMsg, Language.strConnectionsFileUpgradeFailed),
                        Is.Not.Empty);
        });

        // Writable again, the next save writes the file as it is on disk: 2.9.
        service.SaveConnections();
        Assert.That(ConfVersionOf(_lifeCycleFile), Is.EqualTo("2.9"));
    }

    [Test]
    public void AnUpgradeKeepsAnEarlierCopyAndWritesTheNextBesideIt()
    {
        Write29File(_lifeCycleFile);
        string folder = ConnectionsFileUpgrade.CopyFolder(_lifeCycleFile);
        Directory.CreateDirectory(folder);
        string earlier = Path.Combine(folder, Path.GetFileName(_lifeCycleFile));
        File.WriteAllText(earlier, "an earlier copy");

        string copy = ConnectionsFileUpgrade.CopyBeforeUpgrade(_lifeCycleFile);

        Assert.Multiple(() =>
        {
            Assert.That(File.ReadAllText(earlier), Is.EqualTo("an earlier copy"));
            Assert.That(copy, Is.Not.EqualTo(earlier));
            Assert.That(Path.GetDirectoryName(copy), Is.EqualTo(folder));
            Assert.That(File.ReadAllText(copy), Is.EqualTo(File.ReadAllText(_lifeCycleFile)));
        });
    }

    /// <summary>
    /// The rolling backup finds its files through the user's name format. With <c>{0}.{1}.bak</c>,
    /// a fixed name such as <c>confCons.xml.pre-3.0.bak</c> beside the file would be one of them and
    /// pruned; the copy in its subfolder never is, even when every backup is pruned.
    /// </summary>
    [TestCase("{0}.{1}.bak")]
    [TestCase("{0}.{1:yyyyMMdd-HHmmssffff}.backup")]
    [TestCase("{0}{1}")]
    [TestCase(@"pre-3.0\{0}{1}")]
    public void TheRollingBackupNeverPrunesThePre30Copy(string backupNameFormat)
    {
        Settings.Default.BackupFileNameFormat = backupNameFormat;
        Write29File(_lifeCycleFile);
        string copy = ConnectionsFileUpgrade.CopyBeforeUpgrade(_lifeCycleFile);
        string fixedNameBeside = _lifeCycleFile + ".pre-3.0.bak";
        File.WriteAllText(fixedNameBeside, "the name the ADR rejected");

        FileBackupPruner.PruneBackupFiles(_lifeCycleFile, 0);

        Assert.That(File.Exists(copy), Is.True);
        if (backupNameFormat == "{0}.{1}.bak")
        {
            Assert.That(File.Exists(fixedNameBeside), Is.False,
                        "the premise: this format's search pattern matches a fixed name beside the file");
        }
    }

    [Test]
    public void NeverForThisFileIsRememberedAndKeepsIt29()
    {
        Write29File(_lifeCycleFile);
        _upgradeAnswer = ConnectionsFileUpgradeAnswer.Never;

        NewLifeCycleService().LoadConnections(false, _lifeCycleFile);
        ConnectionsService again = NewLifeCycleService();
        again.LoadConnections(false, _lifeCycleFile.ToUpperInvariant());
        RenameFirstConnection(again, "edited");
        again.SaveConnections();

        Assert.Multiple(() =>
        {
            Assert.That(_upgradePrompts, Has.Count.EqualTo(1), "asked once, then remembered");
            Assert.That(
                ConnectionsFileUpgrade.IsNeverUpgraded(_lifeCycleFile, Settings.Default.ConnectionFileNeverUpgrade),
                Is.True);
            Assert.That(ConfVersionOf(_lifeCycleFile), Is.EqualTo("2.9"));
        });
    }

    /// <summary>"Never for this file" wins over the global policy (ADR-0051, precedence 1).</summary>
    [Test]
    public void NeverForThisFileWinsOverAutomatically()
    {
        Write29File(_lifeCycleFile);
        Settings.Default.ConnectionFileNeverUpgrade =
            ConnectionsFileUpgrade.RememberNever(_lifeCycleFile, "");
        Settings.Default.ConnectionFileUpgradePolicy = nameof(ConnectionsFileUpgradePolicy.Automatically);

        NewLifeCycleService().LoadConnections(false, _lifeCycleFile);

        Assert.Multiple(() =>
        {
            Assert.That(_upgradePrompts, Is.Empty);
            Assert.That(ConfVersionOf(_lifeCycleFile), Is.EqualTo("2.9"));
        });
    }

    [Test]
    public void ThePolicyAutomaticallyUpgradesWithoutAsking()
    {
        Write29File(_lifeCycleFile);
        Settings.Default.ConnectionFileUpgradePolicy = nameof(ConnectionsFileUpgradePolicy.Automatically);

        NewLifeCycleService().LoadConnections(false, _lifeCycleFile);

        Assert.Multiple(() =>
        {
            Assert.That(_upgradePrompts, Is.Empty);
            Assert.That(ConfVersionOf(_lifeCycleFile), Is.EqualTo("3.0"));
            Assert.That(Directory.GetFiles(ConnectionsFileUpgrade.CopyFolder(_lifeCycleFile)), Has.Length.EqualTo(1));
        });
    }

    [Test]
    public void ThePolicyNeverNeitherAsksNorUpgrades()
    {
        Write29File(_lifeCycleFile);
        Settings.Default.ConnectionFileUpgradePolicy = nameof(ConnectionsFileUpgradePolicy.Never);

        ConnectionsService service = NewLifeCycleService();
        service.LoadConnections(false, _lifeCycleFile);
        service.SaveConnections();

        Assert.Multiple(() =>
        {
            Assert.That(_upgradePrompts, Is.Empty);
            Assert.That(ConfVersionOf(_lifeCycleFile), Is.EqualTo("2.9"));
        });
    }

    /// <summary>A 3.0 file is not offered an upgrade, and is never saved back as 2.9.</summary>
    [Test]
    public void A30FileStays30WhenTheFormatSettingIs29()
    {
        ConnectionsService service = NewLifeCycleService();
        service.NewConnectionsFile(_lifeCycleFile);
        Settings.Default.ConnectionFileFormat = EncryptionProfile.ConfVersion29;

        ConnectionsService reopened = NewLifeCycleService();
        reopened.LoadConnections(false, _lifeCycleFile);
        reopened.SaveConnections();

        Assert.Multiple(() =>
        {
            Assert.That(_upgradePrompts, Is.Empty);
            Assert.That(ConfVersionOf(_lifeCycleFile), Is.EqualTo("3.0"));
        });
    }

    [Test]
    public void ANewFileIs30()
    {
        Settings.Default.ConnectionFileFormat =
            (string)Settings.Default.Properties[nameof(Settings.ConnectionFileFormat)]!.DefaultValue;

        NewLifeCycleService().NewConnectionsFile(_lifeCycleFile);

        Assert.That(ConfVersionOf(_lifeCycleFile), Is.EqualTo("3.0"));
    }

    /// <summary>
    /// "2.9 compatible" applies to new files only (ADR-0051, precedence 3), and a new 2.9 file is
    /// not offered an upgrade the moment it is created.
    /// </summary>
    [Test]
    public void ANewFileFollowsThe29CompatibleSettingWithoutAnOffer()
    {
        Settings.Default.ConnectionFileFormat = EncryptionProfile.ConfVersion29;

        NewLifeCycleService().NewConnectionsFile(_lifeCycleFile);

        Assert.Multiple(() =>
        {
            Assert.That(ConfVersionOf(_lifeCycleFile), Is.EqualTo("2.9"));
            Assert.That(_upgradePrompts, Is.Empty);
        });
    }

    /// <summary>
    /// The 2.9 export is what a 2.9-only build reads: ConfVersion 2.9, the 2.9 root attributes,
    /// and the Protected marker and every password in the 2.9 envelope under the file's password.
    /// </summary>
    [Test]
    public void The29ExportIsReadByThe29Reader()
    {
        const string filePassword = "an export password";
        ConnectionTreeModel model = SetupConnectionTreeModel();
        RootNodeInfo root = model.RootNodes.OfType<RootNodeInfo>().First();
        root.PasswordString = filePassword;
        ConnectionInfo connection = model.GetRecursiveChildList().First(node => node.Name == "con1");
        connection.Inheritance.TurnOffInheritanceCompletely();
        connection.Password = "a stored password";
        var filter = new SaveFilter { SavePassword = true };

        string exported = Export.CreateXmlExportSerializer(root, filter, SaveFormat.mRXML29, null).Serialize(root);

        XElement exportRoot = XDocument.Parse(exported).Root!;
        var aead29 = new AeadCryptographyProvider();
        string storedPassword = exportRoot.Descendants("Node")
                                          .First(node => node.Attribute("Name")?.Value == "con1")
                                          .Attribute("Password")!.Value;
        Assert.Multiple(() =>
        {
            Assert.That(exportRoot.Attribute("ConfVersion")?.Value, Is.EqualTo("2.9"));
            Assert.That(exportRoot.Elements("KeySlot"), Is.Empty);
            Assert.That(exportRoot.Attribute("KdfIterations"), Is.Not.Null);
            Assert.That(aead29.Decrypt(exportRoot.Attribute("Protected")!.Value, filePassword),
                        Is.EqualTo("ThisIsProtected"));
            Assert.That(aead29.Decrypt(storedPassword, filePassword), Is.EqualTo("a stored password"));
        });

        // And this build's reader opens it as 2.9.
        var deserializer = new XmlConnectionsDeserializer(() => filePassword);
        ConnectionTreeModel? read = deserializer.Deserialize(exported);
        Assert.That(read?.FileCryptography?.Profile.FormatVersion, Is.EqualTo("2.9"));
    }

    private static ConnectionsService NewLifeCycleService()
    {
        return new ConnectionsService(new PuttySessionsManager());
    }

    /// <summary>A genuine 2.9 file without a password, written by the 2.9 serializer.</summary>
    private static void Write29File(string path)
    {
        ConnectionTreeModel model = SetupConnectionTreeModel();
        IConnectionsFileCryptography fileCryptography = TestFileCryptography.ConfVersion29(
            model.RootNodes.OfType<RootNodeInfo>().First().PasswordString);
        var nodeSerializer = new XmlConnectionNodeSerializer(fileCryptography, new SaveFilter());
        File.WriteAllText(path, new XmlConnectionsSerializer(fileCryptography, nodeSerializer).Serialize(model));
    }

    private static void RenameFirstConnection(ConnectionsService service, string name)
    {
        ConnectionTreeModel model = service.ConnectionTreeModel ?? throw new AssertionException("nothing loaded");
        model.GetRecursiveChildList().First(node => node.Name == "con0").Name = name;
    }

    private static string? ConfVersionOf(string path)
    {
        return XDocument.Load(path).Root?.Attribute("ConfVersion")?.Value;
    }
}
