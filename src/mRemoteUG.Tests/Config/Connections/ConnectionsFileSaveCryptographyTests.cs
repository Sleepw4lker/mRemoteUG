using System.Security.Cryptography.X509Certificates;

using mRemoteUG.Config.Connections;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config.Connections;

/// <summary>
/// Which format and key a save writes (ADR-0051, "Migration"): an existing file keeps the format
/// it was read in, and a new file follows the format setting, whose default is 3.0 since the
/// upgrade flow (#326).
/// </summary>
public class ConnectionsFileSaveCryptographyTests
{
    private static readonly ConnectionsFileSaveSettings s_defaults = new(
        Format: "2.9",
        Iterations29: 1000,
        FullFile29: false,
        Iterations30: 210_000,
        PerValue30: false);

    [Test]
    public void TheDefaultFormatSettingIs30()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Settings.Default.Properties["ConnectionFileFormat"]?.DefaultValue, Is.EqualTo("3.0"));
            Assert.That(Settings.Default.Properties["ConnectionFileUpgradePolicy"]?.DefaultValue, Is.EqualTo("Ask"));
            Assert.That(Settings.Default.Properties["ConnectionFileNeverUpgrade"]?.DefaultValue, Is.EqualTo(""));
            Assert.That(Settings.Default.Properties["ConnectionFileKdfIterations"]?.DefaultValue,
                        Is.EqualTo("210000"));
            Assert.That(Settings.Default.Properties["ConnectionFilePerValueEncryption"]?.DefaultValue,
                        Is.EqualTo("False"));
        });
    }

    [Test]
    public void ANewFileFollowsTheFormatSetting29()
    {
        IConnectionsFileCryptography chosen = ConnectionsFileSaveCryptography.Choose(
            null, Root("pw"), s_defaults with { Iterations29 = 2000, FullFile29 = true });

        Assert.Multiple(() =>
        {
            Assert.That(chosen, Is.InstanceOf<ConfVersion29FileCryptography>());
            Assert.That(chosen.Profile.KeyDerivationIterations, Is.EqualTo(2000));
            Assert.That(chosen.Profile.Scope, Is.EqualTo(EncryptionScope.FullFile));
        });
    }

    [TestCase("pw", false, KeySlotType.Password, EncryptionScope.FullFile)]
    [TestCase("", false, KeySlotType.Obfuscated, EncryptionScope.FullFile)]
    [TestCase("pw", true, KeySlotType.Password, EncryptionScope.PerValue)]
    public void ANewFileFollowsTheFormatSetting30(
        string password, bool perValue, KeySlotType expectedSlot, EncryptionScope expectedScope)
    {
        IConnectionsFileCryptography chosen = ConnectionsFileSaveCryptography.Choose(
            null, Root(password), s_defaults with { Format = "3.0", Iterations30 = 100_000, PerValue30 = perValue });

        var file = (ConfVersion30FileCryptography)chosen;
        Assert.Multiple(() =>
        {
            Assert.That(file.Slot.Type, Is.EqualTo(expectedSlot));
            Assert.That(file.Profile.Scope, Is.EqualTo(expectedScope));
            Assert.That(file.Slot.Iterations, Is.EqualTo(expectedSlot == KeySlotType.Password ? 100_000 : 0));
        });
    }

    /// <summary>
    /// A hand-edited user.config cannot take a new file below the floor or above the Options maximum.
    /// </summary>
    [TestCase(5, 100_000)]
    [TestCase(99_999, 100_000)]
    [TestCase(2_000_001, 2_000_000)]
    public void TheIterationSettingIsKeptInsideItsRange(int configured, int expected)
    {
        var chosen = (ConfVersion30FileCryptography)ConnectionsFileSaveCryptography.Choose(
            null, Root("pw"), s_defaults with { Format = "3.0", Iterations30 = configured });

        Assert.That(chosen.Slot.Iterations, Is.EqualTo(expected));
    }

    /// <summary>
    /// Only "2.9" chooses the old format; anything else a hand-edited user.config holds gets the
    /// default, 3.0, so a typo cannot weaken a new file.
    /// </summary>
    [TestCase("4.0")]
    [TestCase("")]
    [TestCase("3")]
    [TestCase("2.9 ")]
    public void AnUnknownFormatSettingWrites30(string format)
    {
        IConnectionsFileCryptography chosen = ConnectionsFileSaveCryptography.Choose(
            null, Root("pw"), s_defaults with { Format = format, Iterations30 = 100_000 });

        Assert.That(chosen, Is.InstanceOf<ConfVersion30FileCryptography>());
    }

    /// <summary>A file read as 2.9 is saved as 2.9 until the user upgrades it, whatever the setting.</summary>
    [Test]
    public void AFileReadAs29StaysAt29()
    {
        IConnectionsFileCryptography loaded = new ConfVersion29FileCryptography(
            EncryptionProfile.ForConfVersion29(1000, EncryptionScope.PerValue), "pw");

        IConnectionsFileCryptography chosen = ConnectionsFileSaveCryptography.Choose(
            loaded, Root("pw"), s_defaults with { Format = "3.0" });

        Assert.That(chosen.Profile.FormatVersion, Is.EqualTo("2.9"));
    }

    /// <summary>
    /// A file read as 3.0 is never saved as 2.9, not even with the "2.9 compatible" setting, and
    /// keeps its key for the session.
    /// </summary>
    [Test]
    public void AFileReadAs30StaysAt30WithItsKey()
    {
        var loaded =
            ConfVersion30FileCryptography.Create("pw", 100_000, EncryptionScope.FullFile);

        IConnectionsFileCryptography chosen = ConnectionsFileSaveCryptography.Choose(
            loaded, Root("pw"), s_defaults with { Format = "2.9" });

        Assert.That(chosen, Is.SameAs(loaded));
    }

    [Test]
    public void AFileReadAs30WithANewPasswordGetsANewKey()
    {
        var loaded =
            ConfVersion30FileCryptography.Create("pw", 100_000, EncryptionScope.FullFile);

        var chosen = (ConfVersion30FileCryptography)ConnectionsFileSaveCryptography.Choose(
            loaded, Root("new pw"), s_defaults with { Iterations30 = 100_000 });

        Assert.Multiple(() =>
        {
            Assert.That(chosen.FileKeyId, Is.Not.EqualTo(loaded.FileKeyId));
            Assert.That(chosen.Slot.Type, Is.EqualTo(KeySlotType.Password));
        });
    }

    /// <summary>
    /// Removing the password takes the certificate+password slot with it (ADR-0056), and the user
    /// is warned; a save that keeps every slot, or drops only other kinds, warns of nothing.
    /// </summary>
    [TestCase("", true)]
    [TestCase("pw", false)]
    public void RemovingThePasswordWarnsThatTheCertificatePasswordSlotsWentWithIt(string password, bool warned)
    {
        using X509Certificate2 certificate = TestCertificates.Rsa();
        var source = new TestCertificateSource(certificate);
        ConfVersion30FileCryptography loaded = ConfVersion30FileCryptography
            .Create("pw", 100_000, EncryptionScope.FullFile)
            .WithCertificateSlot(certificate, true, 100_000, source);

        ConnectionsFileSaveSettings settings = s_defaults with { Iterations30 = 100_000 };
        string warning = $"{MessageClass.WarningMsg}: {Language.strConnectionFileCertificatePasswordSlotsDropped}";

        (IConnectionsFileCryptography chosen, string[] messages) = Logged(
            () => ConnectionsFileSaveCryptography.Choose(loaded, Root(password), settings));

        Assert.Multiple(() =>
        {
            Assert.That(((ConfVersion30FileCryptography)chosen).Slots.Select(slot => slot.Type),
                        Is.EqualTo(warned
                                       ? new[] { KeySlotType.Obfuscated }
                                       : new[] { KeySlotType.Password, KeySlotType.CertificatePassword }));
            Assert.That(messages, warned ? Is.EqualTo(new[] { warning }) : Is.Empty);
        });
    }

    /// <summary>
    /// While its saves fail the file stays the open one, and every autosave drops the slots again:
    /// that is logged each time, and shown the first.
    /// </summary>
    [Test]
    public void DroppingTheSameSlotsAgainIsNotShownAgain()
    {
        using X509Certificate2 certificate = TestCertificates.Rsa();
        ConfVersion30FileCryptography loaded = ConfVersion30FileCryptography
            .Create("pw", 100_000, EncryptionScope.FullFile)
            .WithCertificateSlot(certificate, true, 100_000, new TestCertificateSource(certificate));
        ConnectionsFileSaveSettings settings = s_defaults with { Iterations30 = 100_000 };
        using var recorder = new MessageRecorder();

        ConnectionsFileSaveCryptography.Choose(loaded, Root(""), settings);
        ConnectionsFileSaveCryptography.Choose(loaded, Root(""), settings);

        Assert.That(recorder.Matching(MessageClass.WarningMsg,
                                      Language.strConnectionFileCertificatePasswordSlotsDropped)
                            .Select(message => message.BoxKind),
                    Is.EqualTo(new[] { MessageBoxKind.UserAction, MessageBoxKind.None }));
    }

    /// <summary>
    /// The export says which slots it writes, and how many certificate+password slots it leaves
    /// out because the password is not known; with the password, it leaves none out.
    /// </summary>
    [Test]
    public void TheExportSaysWhichSlotsItWritesAndWhichItLeavesOut()
    {
        using X509Certificate2 rsa = TestCertificates.Rsa();
        using X509Certificate2 other = TestCertificates.Rsa();
        var source = new TestCertificateSource(rsa, other);
        ConfVersion30FileCryptography file = ConfVersion30FileCryptography
            .Create("pw", 100_000, EncryptionScope.FullFile)
            .WithCertificateSlot(rsa, false, 100_000, source)
            .WithCertificateSlot(other, true, 100_000, source);
        byte[] secret = CertificateKeySlots.RecoverSecret(file.Slots[1].Certificate!, source);
        var openedWithCertificate = ConfVersion30FileCryptography.Open(
            file.Slots, file.Slots[1], null, secret, EncryptionScope.FullFile, Pbkdf2HmacSha512KeyDerivation.Instance);
        ConnectionsFileSaveSettings settings = s_defaults with { Iterations30 = 100_000, PerValue30 = true };

        (_, string[] withoutPassword) = Logged(
            () => ConnectionsFileSaveCryptography.ForExport(openedWithCertificate, Root(""), settings));
        (ConfVersion30FileCryptography export, string[] withPassword) = Logged(
            () => ConnectionsFileSaveCryptography.ForExport(file, Root("pw"), settings));

        Assert.Multiple(() =>
        {
            Assert.That(withoutPassword, Is.EqualTo(new[]
            {
                $"{MessageClass.InformationMsg} (log only): XML export, format 3.0: key slots certificate; " +
                "1 certificate+password slot(s) left out, because the file password is not known."
            }));
            Assert.That(withPassword, Is.EqualTo(new[]
            {
                $"{MessageClass.InformationMsg} (log only): XML export, format 3.0: key slots password, " +
                "certificate, certificate+password."
            }));
            Assert.That(export.Profile.Scope, Is.EqualTo(EncryptionScope.PerValue));
        });
    }

    private static (T Result, string[] Messages) Logged<T>(Func<T> action)
    {
        using var recorder = new MessageRecorder();
        T result = action();
        string[] messages = recorder.Messages
            .Select(m => $"{m.Class}{(m.BoxKind == MessageBoxKind.None ? " (log only)" : "")}: {m.Text}")
            .ToArray();
        return (result, messages);
    }

    private static RootNodeInfo Root(string password)
    {
        return new RootNodeInfo(RootNodeType.Connection) { PasswordString = password };
    }
}
