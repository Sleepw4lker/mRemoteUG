using System.Diagnostics;
using System.Text;
using System.Xml;

using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Container;
using mRemoteUG.Security;
using mRemoteUG.Tests.Security;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config.Serializers.ConnectionSerializers.Xml;

/// <summary>
/// A connections file at format 3.0 (ADR-0051), written and read whole: the committed fixtures,
/// the tamper cases, and how many key derivations a load costs.
/// </summary>
/// <remarks>
/// The fixtures under <c>Resources/Golden</c> were written by this code with a fixed sequence in
/// place of the random file key, salt and nonces. The primitives under them are pinned by
/// known-answer vectors computed outside this code (<see cref="ConfVersion30FileCryptographyTests"/>).
/// </remarks>
public class ConfVersion30FileTests
{
    private const string GatewayPassword = "gateway secret";

    /// <summary>
    /// Not ASCII, and not in NFKC: "ﬁ" is one character, the ligature, which NFKC turns into
    /// "fi". The file opens with <see cref="FilePasswordNfkc"/> as well.
    /// </summary>
    private const string FilePassword = "Golden ﬁ pw ü";

    private const string FilePasswordNfkc = "Golden fi pw ü";

    public static IEnumerable<TestCaseData> GoldenFiles()
    {
        yield return new TestCaseData("confCons_v3_0_golden_obfuscated.xml", "", EncryptionScope.PerValue)
            .SetName("ObfuscatedPerValue");
        yield return new TestCaseData("confCons_v3_0_golden_password.xml", FilePassword, EncryptionScope.PerValue)
            .SetName("PasswordPerValue");
        yield return new TestCaseData(
                "confCons_v3_0_golden_password_fullencryption.xml", FilePassword, EncryptionScope.FullFile)
            .SetName("PasswordFullFile");
    }

    [TestCaseSource(nameof(GoldenFiles))]
    public void SavingIsByteIdenticalToTheGoldenFile(string goldenFile, string filePassword, EncryptionScope scope)
    {
        string saved = Save(BuildModel(filePassword), FixedCryptography(filePassword, scope));

        byte[] actual = new UTF8Encoding(false).GetBytes(saved);
        byte[] expected = File.ReadAllBytes(GoldenPath(goldenFile));
        if (!actual.AsSpan().SequenceEqual(expected))
        {
            string actualPath = Path.Combine(TestContext.CurrentContext.WorkDirectory, goldenFile + ".actual");
            File.WriteAllBytes(actualPath, actual);
            TestContext.AddTestAttachment(actualPath);
        }

        Assert.That(actual, Is.EqualTo(expected), $"{goldenFile} differs; what was written is attached.");
    }

    [TestCaseSource(nameof(GoldenFiles))]
    public void TheGoldenFileLoadsWithItsPasswords(string goldenFile, string filePassword, EncryptionScope scope)
    {
        ConnectionTreeModel loaded = Load(ReadGolden(goldenFile), filePassword, out _);
        var root = (RootNodeInfo)loaded.RootNodes[0];

        Assert.Multiple(() =>
        {
            Assert.That(PasswordsOf(loaded), Is.EqualTo(PasswordsOf(BuildModel(filePassword))));
            Assert.That(root.Password, Is.EqualTo(filePassword != ""));
            Assert.That(loaded.FileCryptography?.Profile.FormatVersion, Is.EqualTo("3.0"));
            Assert.That(loaded.FileCryptography?.Profile.Scope, Is.EqualTo(scope));
        });
    }

    /// <summary>The password is normalized (NFKC) before it is encoded.</summary>
    [Test]
    public void TheGoldenFileOpensWithTheNfkcFormOfItsPassword()
    {
        ConnectionTreeModel loaded = Load(
            ReadGolden("confCons_v3_0_golden_password_fullencryption.xml"), FilePasswordNfkc, out _);

        Assert.That(PasswordsOf(loaded), Is.EqualTo(PasswordsOf(BuildModel(FilePassword))));
    }

    /// <summary>Full-file: the hostnames are not in the file at all, nor are the slot's secrets.</summary>
    [Test]
    public void AFullyEncryptedFileHidesEveryAttribute()
    {
        string xml = ReadGolden("confCons_v3_0_golden_password_fullencryption.xml");

        Assert.Multiple(() =>
        {
            Assert.That(xml, Does.Not.Contain("example.test"));
            Assert.That(xml, Does.Not.Contain("<Node"));
            Assert.That(xml, Does.Contain("ConfVersion=\"3.0\""));
            Assert.That(xml, Does.Contain("<KeySlot Type=\"password\" Kdf=\"Pbkdf2HmacSha512\" Iterations=\"210000\""));
            Assert.That(xml, Does.Not.Contain("Protected="));
            Assert.That(xml, Does.Not.Contain("KdfIterations="));
        });
    }

    /// <summary>
    /// One PBKDF2 per load of a password-protected file, whatever the number of values; none
    /// for an obfuscated one.
    /// </summary>
    [TestCase("confCons_v3_0_golden_password.xml", FilePassword, 1)]
    [TestCase("confCons_v3_0_golden_password_fullencryption.xml", FilePassword, 1)]
    [TestCase("confCons_v3_0_golden_obfuscated.xml", "", 0)]
    public void ALoadDerivesTheKeyOnce(string goldenFile, string filePassword, int expectedDerivations)
    {
        Load(ReadGolden(goldenFile), filePassword,
             out ConfVersion30FileCryptographyTests.CountingKeyDerivation derivations);

        Assert.That(derivations.Count, Is.EqualTo(expectedDerivations));
    }

    /// <summary>The obfuscated slot needs no prompt: the loader knows that from the slot type.</summary>
    [Test]
    public void AnObfuscatedFileOpensWithoutAPrompt()
    {
        int prompts = 0;
        var deserializer = new XmlConnectionsDeserializer(() =>
        {
            prompts++;
            return null;
        });

        deserializer.DeserializeLoaded(ReadGolden("confCons_v3_0_golden_obfuscated.xml"));

        Assert.That(prompts, Is.Zero);
    }

    /// <summary>A wrong password is asked for again, three times, and then the load gives up.</summary>
    [Test]
    public void AWrongPasswordIsAskedForAgainAndThenTheLoadGivesUp()
    {
        int prompts = 0;
        var deserializer = new XmlConnectionsDeserializer(() =>
        {
            prompts++;
            return "wrong";
        });

        ConnectionTreeModel? loaded = deserializer.Deserialize(ReadGolden("confCons_v3_0_golden_password.xml"));

        Assert.Multiple(() =>
        {
            Assert.That(loaded, Is.Null);
            Assert.That(prompts, Is.EqualTo(3));
        });
    }

    [Test]
    public void ACancelledPromptLoadsNothing()
    {
        var deserializer = new XmlConnectionsDeserializer(() => null);

        Assert.That(deserializer.Deserialize(ReadGolden("confCons_v3_0_golden_password.xml")), Is.Null);
    }

    /// <summary>
    /// Tamper, full-file: any change inside the encrypted document, which holds every attribute,
    /// fails the load rather than loading a changed connection.
    /// </summary>
    [Test]
    public void AChangedFullyEncryptedDocumentFailsTheLoad()
    {
        XmlDocument file = Golden("confCons_v3_0_golden_password_fullencryption.xml");
        XmlElement content = Single(file, "EncryptedContent");
        byte[] envelope = Convert.FromBase64String(content.InnerText);
        envelope[envelope.Length / 2] ^= 0x01;
        content.InnerText = Convert.ToBase64String(envelope);

        Assert.That(() => new XmlConnectionsDeserializer(() => FilePassword).Deserialize(file.OuterXml),
                    Throws.TypeOf<EncryptionException>());
    }

    /// <summary>
    /// Tamper, slot: the slot's parameters are bound into its wrap, so a changed one does not
    /// open with the right password; it presents as a wrong password, like any slot that does
    /// not open.
    /// </summary>
    [TestCase("Iterations", "210001")]
    [TestCase("Salt", "AAAAAAAAAAAAAAAAAAAAAA==")]
    public void AChangedSlotParameterDoesNotOpen(string attribute, string value)
    {
        XmlDocument file = Golden("confCons_v3_0_golden_password.xml");
        Single(file, "KeySlot").SetAttribute(attribute, value);
        int prompts = 0;

        ConnectionTreeModel? loaded = new XmlConnectionsDeserializer(() =>
        {
            prompts++;
            return FilePassword;
        }).Deserialize(file.OuterXml);

        Assert.Multiple(() =>
        {
            Assert.That(loaded, Is.Null);
            Assert.That(prompts, Is.EqualTo(3));
        });
    }

    /// <summary>An obfuscated slot that does not open is a damaged file, not a password to ask for.</summary>
    [Test]
    public void AChangedObfuscatedSlotFailsTheLoadWithoutAPrompt()
    {
        XmlDocument file = Golden("confCons_v3_0_golden_obfuscated.xml");
        XmlElement slot = Single(file, "KeySlot");
        byte[] wrapped = Convert.FromBase64String(slot.GetAttribute("WrappedKey"));
        wrapped[^1] ^= 0x01;
        slot.SetAttribute("WrappedKey", Convert.ToBase64String(wrapped));
        int prompts = 0;

        Assert.Multiple(() =>
        {
            Assert.That(() => new XmlConnectionsDeserializer(() =>
                        {
                            prompts++;
                            return null;
                        }).Deserialize(file.OuterXml),
                        Throws.TypeOf<InvalidDataException>());
            Assert.That(prompts, Is.Zero);
        });
    }

    /// <summary>
    /// Tamper, per-value: a connection's Password swapped with its RDGatewayPassword does not
    /// decrypt, because the attribute name is in the associated data.
    /// </summary>
    [Test]
    public void ASwappedValueFailsTheLoad()
    {
        XmlDocument file = Golden("confCons_v3_0_golden_password.xml");
        XmlElement rdp = Node(file, "rdp");
        string password = rdp.GetAttribute("Password");
        rdp.SetAttribute("Password", rdp.GetAttribute("RDGatewayPassword"));
        rdp.SetAttribute("RDGatewayPassword", password);

        Assert.That(() => new XmlConnectionsDeserializer(() => FilePassword).Deserialize(file.OuterXml),
                    Throws.TypeOf<InvalidDataException>().With.InnerException.TypeOf<EncryptionException>());
    }

    /// <summary>
    /// What per-value does not protect, by decision: the connection Id is not bound (the reader
    /// makes one up when it is missing), so a Password moved to another connection still loads.
    /// Only full-file encryption prevents that (ADR-0051).
    /// </summary>
    [Test]
    public void APasswordMovedToAnotherConnectionStillLoadsPerValue()
    {
        XmlDocument file = Golden("confCons_v3_0_golden_password.xml");
        Node(file, "no password").SetAttribute("Password", Node(file, "rdp").GetAttribute("Password"));

        ConnectionTreeModel loaded = Load(file.OuterXml, FilePassword, out _);

        Assert.That(
            loaded.GetRecursiveChildList().Single(node => node.Name == "no password").Password,
            Is.EqualTo("password"));
    }

    /// <summary>
    /// The header MAC (#358) covers every root attribute and the whole slot list. Each of these
    /// changes leaves the slot opening with the right password, and fails the load as modified.
    /// </summary>
    [TestCase("confCons_v3_0_golden_password.xml", "Name", "Other connections")]
    [TestCase("confCons_v3_0_golden_password.xml", "FullFileEncryption", "true")]
    [TestCase("confCons_v3_0_golden_password_fullencryption.xml", "FullFileEncryption", "false")]
    [TestCase("confCons_v3_0_golden_password.xml", "Export", "true")]
    [TestCase("confCons_v3_0_golden_password.xml", "Extra", "added")]
    [TestCase("confCons_v3_0_golden_obfuscated.xml", "Name", "Other connections")]
    public void AChangedRootAttributeFailsTheLoadAsModified(string goldenFile, string attribute, string value)
    {
        XmlDocument file = Golden(goldenFile);
        file.DocumentElement!.SetAttribute(attribute, value);

        AssertRefusedAsModified(file);
    }

    [Test]
    public void AFileWithoutItsHeaderMacFailsTheLoadAsModified()
    {
        XmlDocument file = Golden("confCons_v3_0_golden_password.xml");
        file.DocumentElement!.RemoveAttribute(ConfVersion30Header.MacAttributeName);

        AssertRefusedAsModified(file);
    }

    /// <summary>The second slot, which the load does not open, is covered as well.</summary>
    [Test]
    public void AFileWithTwoSlotsAndItsMacLoads()
    {
        XmlDocument file = WithSecondSlot();

        Assert.That(Load(file.OuterXml, FilePassword, out _).GetRecursiveChildList(), Is.Not.Empty);
    }

    [Test]
    public void ARemovedSlotFailsTheLoadAsModified()
    {
        XmlDocument file = WithSecondSlot();
        file.DocumentElement!.RemoveChild(Slots(file)[1]);

        AssertRefusedAsModified(file);
    }

    [Test]
    public void AnAddedSlotFailsTheLoadAsModified()
    {
        XmlDocument file = Golden("confCons_v3_0_golden_password.xml");
        XmlElement slot = Slots(file)[0];
        file.DocumentElement!.InsertAfter(slot.CloneNode(true), slot);

        AssertRefusedAsModified(file);
    }

    [TestCase("Iterations", "300000")]
    [TestCase("Salt", "AAAAAAAAAAAAAAAAAAAAAA==")]
    public void AChangedParameterOfTheOtherSlotFailsTheLoadAsModified(string attribute, string value)
    {
        XmlDocument file = WithSecondSlot();
        Slots(file)[1].SetAttribute(attribute, value);

        AssertRefusedAsModified(file);
    }

    [TestCase("mlkem-hybrid")]
    [TestCase("dpapi")]
    public void AFileWithAnUnsupportedSlotTypeIsRefusedByNameWithoutAPrompt(string slotType)
    {
        XmlDocument file = Golden("confCons_v3_0_golden_password.xml");
        Single(file, "KeySlot").SetAttribute("Type", slotType);
        int prompts = 0;

        Assert.Multiple(() =>
        {
            Assert.That(() => new XmlConnectionsDeserializer(() =>
                        {
                            prompts++;
                            return FilePassword;
                        }).Deserialize(file.OuterXml),
                        Throws.TypeOf<UnknownEncryptionNameException>().With.Message.Contains(slotType));
            Assert.That(prompts, Is.Zero);
        });
    }

    [TestCase("Kdf", "Argon2id", typeof(UnknownEncryptionNameException))]
    [TestCase("Kdf", "Pbkdf2HmacSha1", typeof(InvalidDataException))]
    [TestCase("Iterations", "99999", typeof(InvalidDataException))]
    [TestCase("Iterations", "10000001", typeof(InvalidDataException))]
    [TestCase("Iterations", "many", typeof(InvalidDataException))]
    public void ASlotOutsideWhatThisBuildReadsIsRefusedWithoutAPrompt(string attribute, string value, Type expected)
    {
        XmlDocument file = Golden("confCons_v3_0_golden_password.xml");
        Single(file, "KeySlot").SetAttribute(attribute, value);
        int prompts = 0;

        Assert.Multiple(() =>
        {
            Assert.That(() => new XmlConnectionsDeserializer(() =>
                        {
                            prompts++;
                            return FilePassword;
                        }).Deserialize(file.OuterXml),
                        Throws.TypeOf(expected).With.Message.Contains(value));
            Assert.That(prompts, Is.Zero);
        });
    }

    /// <summary>
    /// A password slot missing its count or its salt, or with a salt that is too short or not
    /// base64, is a damaged file, refused before any password is asked for. A salt shorter than
    /// 16 bytes would otherwise reach PBKDF2 and present as a wrong password.
    /// </summary>
    [TestCase("Iterations", null, "without Iterations")]
    [TestCase("Salt", null, "without Salt")]
    [TestCase("Salt", "AAAA", "3-byte salt; format 3.0 uses 16.")]
    [TestCase("Salt", "not base64 !!", "Salt is not base64")]
    public void ADamagedPasswordSlotIsRefusedWithoutAPrompt(string attribute, string? value, string message)
    {
        XmlDocument file = Golden("confCons_v3_0_golden_password.xml");
        XmlElement slot = Single(file, "KeySlot");
        if (value == null)
        {
            slot.RemoveAttribute(attribute);
        }
        else
        {
            slot.SetAttribute(attribute, value);
        }

        int prompts = 0;

        Assert.Multiple(() =>
        {
            Assert.That(() => new XmlConnectionsDeserializer(() =>
                        {
                            prompts++;
                            return FilePassword;
                        }).Deserialize(file.OuterXml),
                        Throws.TypeOf<InvalidDataException>().With.Message.Contains(message));
            Assert.That(prompts, Is.Zero);
        });
    }

    /// <summary>
    /// The header MAC covers the root's attributes and the slots, not the content beside them, so
    /// the content has to match what <c>FullFileEncryption</c> says. A fully encrypted file with
    /// anything next to its one encrypted document, or a per-value file holding one, is refused
    /// rather than loaded with the extra part silently dropped.
    /// </summary>
    [TestCase("confCons_v3_0_golden_password_fullencryption.xml", "second EncryptedContent",
              "exactly one EncryptedContent element.")]
    [TestCase("confCons_v3_0_golden_password_fullencryption.xml", "plain Node",
              "exactly one EncryptedContent element.")]
    [TestCase("confCons_v3_0_golden_password.xml", "EncryptedContent",
              "holds an EncryptedContent element but says it is not fully encrypted.")]
    public void ContentThatDoesNotMatchTheFullFileEncryptionFlagIsRefused(
        string goldenFile,
        string added,
        string message)
    {
        XmlDocument file = Golden(goldenFile);
        XmlNode extra = added switch
        {
            "second EncryptedContent" => Single(file, "EncryptedContent").CloneNode(true),
            "plain Node" => file.CreateElement("Node"),
            _ => file.CreateElement("EncryptedContent"),
        };
        file.DocumentElement!.AppendChild(extra);

        Assert.That(() => new XmlConnectionsDeserializer(() => FilePassword).Deserialize(file.OuterXml),
                    Throws.TypeOf<InvalidDataException>().With.Message.Contains(message));
    }

    /// <summary>The read range runs from the Options floor to ten million (ADR-0051).</summary>
    [TestCase("100000", 100_000)]
    [TestCase("10000000", 10_000_000)]
    public void TheReadRangeEndsAreAccepted(string value, int expected)
    {
        Assert.That(ConfVersion30Iterations.ParseFromSlot(value), Is.EqualTo(expected));
    }

    [Test]
    public void AFileWhoseCipherIsNotAesGcmIsRefused()
    {
        XmlDocument file = Golden("confCons_v3_0_golden_obfuscated.xml");
        file.DocumentElement!.SetAttribute("EncryptionEngine", "Serpent");

        Assert.That(() => new XmlConnectionsDeserializer().Deserialize(file.OuterXml),
                    Throws.TypeOf<InvalidDataException>().With.Message.Contains("Serpent"));
    }

    /// <summary>
    /// A loaded 3.0 file keeps its file key for the session: saving it again under the same
    /// password neither derives nor re-wraps, and what it writes opens with the same password.
    /// </summary>
    [Test]
    public void ALoadedFileSavesWithItsKeyAndLoadsAgain()
    {
        ConnectionTreeModel loaded = Load(ReadGolden("confCons_v3_0_golden_password_fullencryption.xml"),
                                          FilePassword, out ConfVersion30FileCryptographyTests.CountingKeyDerivation _);
        var fileCryptography = (ConfVersion30FileCryptography)loaded.FileCryptography!;
        var root = (RootNodeInfo)loaded.RootNodes[0];

        ConfVersion30FileCryptography forSave =
            fileCryptography.ForSave(root.PasswordString, 210_000, EncryptionScope.FullFile);
        string saved = Save(loaded, forSave);
        ConnectionTreeModel reloaded = Load(saved, FilePassword, out _);

        Assert.Multiple(() =>
        {
            Assert.That(forSave, Is.SameAs(fileCryptography));
            Assert.That(PasswordsOf(reloaded), Is.EqualTo(PasswordsOf(BuildModel(FilePassword))));
            Assert.That(reloaded.FileCryptography?.Profile.Scope, Is.EqualTo(EncryptionScope.FullFile));
        });
    }

    /// <summary>
    /// About 500 connections, each with a password and a gateway password, fully encrypted at
    /// the default strength: one derivation, and the time it takes is logged for the record
    /// (ADR-0013, ADR-0018). No time limit is asserted; the runner's speed is not this test's.
    /// </summary>
    [Test]
    public void FiveHundredConnectionsLoadWithOneDerivation()
    {
        ConnectionTreeModel model = BuildLargeModel("large file pw", 500);
        string xml = Save(model, ConfVersion30FileCryptography.Create(
            "large file pw", ConfVersion30Iterations.Default, EncryptionScope.FullFile));

        var stopwatch = Stopwatch.StartNew();
        ConnectionTreeModel loaded = Load(xml, "large file pw",
                                          out ConfVersion30FileCryptographyTests.CountingKeyDerivation derivations);
        stopwatch.Stop();

        TestContext.Out.WriteLine(
            $"3.0 full-file, {ConfVersion30Iterations.Default} iterations, 500 connections, " +
            $"{xml.Length} characters: loaded in {stopwatch.ElapsedMilliseconds} ms.");
        Assert.Multiple(() =>
        {
            Assert.That(derivations.Count, Is.EqualTo(1));
            Assert.That(loaded.GetRecursiveChildList(), Has.Count.EqualTo(500));
            Assert.That(loaded.GetRecursiveChildList().Select(node => node.Password), Has.All.StartWith("pw "));
        });
    }

    /// <summary>
    /// The same 500 connections at 2.9's default, one derivation per value, logged beside the
    /// 3.0 figure for comparison. No time limit is asserted.
    /// </summary>
    [Test]
    public void FiveHundredConnectionsLoadTimeAtConfVersion29()
    {
        ConnectionTreeModel model = BuildLargeModel("large file pw", 500);
        string xml = Save(model, TestFileCryptography.ConfVersion29("large file pw"));

        var stopwatch = Stopwatch.StartNew();
        ConnectionTreeModel loaded = new XmlConnectionsDeserializer(() => "large file pw").DeserializeLoaded(xml);
        stopwatch.Stop();

        TestContext.Out.WriteLine(
            $"2.9 per-value, 1000 iterations, 500 connections: loaded in {stopwatch.ElapsedMilliseconds} ms.");
        Assert.That(loaded.GetRecursiveChildList(), Has.Count.EqualTo(500));
    }

    private static ConnectionTreeModel Load(
        string xml,
        string filePassword,
        out ConfVersion30FileCryptographyTests.CountingKeyDerivation derivations)
    {
        derivations = new ConfVersion30FileCryptographyTests.CountingKeyDerivation();
        var deserializer = new XmlConnectionsDeserializer(() => filePassword)
        {
            PasswordKeyDerivation = derivations
        };
        return deserializer.DeserializeLoaded(xml);
    }

    /// <summary>The same tree as the 2.9 golden files, under <paramref name="filePassword"/>.</summary>
    private static ConnectionTreeModel BuildModel(string filePassword)
    {
        var root = new RootNodeInfo(RootNodeType.Connection, "0e5c1b1e-0000-4000-8000-000000000000")
        {
            Name = "Connections",
            PasswordString = filePassword
        };
        var folder = new ContainerInfo("0e5c1b1e-0000-4000-8000-000000000001")
        {
            Name = "Servers",
            Username = "folder user",
            Domain = "EXAMPLE",
            Password = "folder password"
        };
        var rdp = new ConnectionInfo("0e5c1b1e-0000-4000-8000-000000000002")
        {
            Name = "rdp",
            Protocol = ProtocolType.RDP,
            Hostname = "rdp.example.test",
            Username = "rdp user",
            Password = "password",
            RDGatewayPassword = GatewayPassword
        };
        var ssh = new ConnectionInfo("0e5c1b1e-0000-4000-8000-000000000003")
        {
            Name = "ssh",
            Protocol = ProtocolType.SSH2,
            Hostname = "ssh.example.test"
        };
        var unicode = new ConnectionInfo("0e5c1b1e-0000-4000-8000-000000000004")
        {
            Name = "unicode",
            Protocol = ProtocolType.RDP,
            Hostname = "unicode.example.test",
            Password = "pässwörd ✓"
        };
        var noPassword = new ConnectionInfo("0e5c1b1e-0000-4000-8000-000000000005")
        {
            Name = "no password",
            Protocol = ProtocolType.RDP,
            Hostname = "plain.example.test"
        };
        foreach (ConnectionInfo node in new[] { folder, rdp, ssh, unicode, noPassword })
        {
            node.Inheritance.TurnOffInheritanceCompletely();
        }

        ssh.Inheritance.Password = true;
        root.AddChild(folder);
        folder.AddChild(rdp);
        folder.AddChild(ssh);
        root.AddChild(unicode);
        root.AddChild(noPassword);
        var model = new ConnectionTreeModel();
        model.AddRootNode(root);
        return model;
    }

    private static ConnectionTreeModel BuildLargeModel(string filePassword, int count)
    {
        var root = new RootNodeInfo(RootNodeType.Connection) { PasswordString = filePassword };
        for (int i = 0; i < count; i++)
        {
            var connection = new ConnectionInfo
            {
                Name = $"server {i}",
                Protocol = ProtocolType.RDP,
                Hostname = $"server{i}.example.test",
                Username = $"user {i}",
                Password = $"pw {i}",
                RDGatewayPassword = $"gateway {i}"
            };
            connection.Inheritance.TurnOffInheritanceCompletely();
            root.AddChild(connection);
        }

        var model = new ConnectionTreeModel();
        model.AddRootNode(root);
        return model;
    }

    /// <summary>
    /// 3.0 cryptography whose file key, salt and nonces come from a fixed sequence, at the
    /// default strength.
    /// </summary>
    private static ConfVersion30FileCryptography FixedCryptography(string filePassword, EncryptionScope scope)
    {
        return ConfVersion30FileCryptography.Create(
            filePassword == "" ? null : filePassword,
            ConfVersion30Iterations.Default,
            scope,
            Pbkdf2HmacSha512KeyDerivation.Instance,
            new FixedSequence().Next);
    }

    private static string Save(ConnectionTreeModel model, IConnectionsFileCryptography fileCryptography)
    {
        var nodeSerializer = new XmlConnectionNodeSerializer(fileCryptography, new SaveFilter());
        return new XmlConnectionsSerializer(fileCryptography, nodeSerializer).Serialize(model);
    }

    private static List<(string Name, string Password, string Gateway)> PasswordsOf(ConnectionTreeModel model)
    {
        return model.GetRecursiveChildList()
            .Select(node => (node.Name, node.Password, node.RDGatewayPassword))
            .ToList();
    }

    private static string ReadGolden(string goldenFile)
    {
        return File.ReadAllText(GoldenPath(goldenFile), Encoding.UTF8);
    }

    private static XmlDocument Golden(string goldenFile)
    {
        var document = new XmlDocument();
        document.LoadXml(ReadGolden(goldenFile));
        return document;
    }

    private static XmlElement Single(XmlDocument file, string elementName)
    {
        return file.DocumentElement!.ChildNodes.OfType<XmlElement>().Single(element => element.Name == elementName);
    }

    private static List<XmlElement> Slots(XmlDocument file)
    {
        return file.DocumentElement!.ChildNodes.OfType<XmlElement>()
            .Where(element => element.Name == "KeySlot")
            .ToList();
    }

    /// <summary>
    /// The password fixture with a second password slot (the first one copied), and its header
    /// MAC recomputed with the file key, as a writer of two slots would.
    /// </summary>
    private static XmlDocument WithSecondSlot()
    {
        XmlDocument file = Golden("confCons_v3_0_golden_password.xml");
        XmlElement slot = Slots(file)[0];
        file.DocumentElement!.InsertAfter(slot.CloneNode(true), slot);
        var fileCryptography = ConfVersion30FileCryptography.Open(
            KeySlotXml.Parse(slot), FilePassword, EncryptionScope.PerValue);
        file.DocumentElement.SetAttribute(
            ConfVersion30Header.MacAttributeName,
            ConfVersion30HeaderXml.ComputeMac(file.DocumentElement, fileCryptography));
        return file;
    }

    private static void AssertRefusedAsModified(XmlDocument file)
    {
        Assert.That(() => new XmlConnectionsDeserializer(() => FilePassword).Deserialize(file.OuterXml),
                    Throws.TypeOf<InvalidDataException>().With.Message.Contains("has been modified"));
    }

    private static XmlElement Node(XmlDocument file, string name)
    {
        return file.GetElementsByTagName("Node").OfType<XmlElement>()
            .Single(element => element.GetAttribute("Name") == name);
    }

    private static string GoldenPath(string goldenFile)
    {
        return Path.Combine(TestContext.CurrentContext.TestDirectory, "Resources", "Golden", goldenFile);
    }

    /// <summary>Bytes 0, 1, 2, ... wrapping at 256, continued across calls.</summary>
    private sealed class FixedSequence
    {
        private byte _next;

        public byte[] Next(int count)
        {
            byte[] bytes = new byte[count];
            for (int i = 0; i < count; i++)
            {
                bytes[i] = _next++;
            }

            return bytes;
        }
    }
}
