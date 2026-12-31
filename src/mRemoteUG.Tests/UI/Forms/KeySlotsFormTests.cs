using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;

using mRemoteUG.Config.Putty;
using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Connection;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Forms;

/// <summary>
/// The key slots dialog and the certificate picker (ADR-0056), on a 3.0 file of the test's own,
/// with certificates made in the test. Each change is saved at once.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class KeySlotsFormTests
{
    private const string FilePassword = "a file password of some length";

    private string _file = null!;
    private int _iterations;
    private X509Certificate2 _rsa = null!;
    private X509Certificate2 _ecc = null!;
    private TestCertificateSource _source = null!;
    private List<string> _errors = null!;

    [SetUp]
    public void Setup()
    {
        _iterations = Settings.Default.ConnectionFileKdfIterations;
        Settings.Default.ConnectionFileKdfIterations = ConfVersion30Iterations.Minimum;
        _file = FileTestHelpers.NewTempFilePath(".xml");
        _rsa = TestCertificates.Rsa(subject: "CN=Key slot RSA");
        _ecc = TestCertificates.Ecdh(ECCurve.NamedCurves.nistP256, subject: "CN=Key slot ECC");
        _source = new TestCertificateSource(_rsa, _ecc);
        _errors = [];
    }

    [TearDown]
    public void Teardown()
    {
        Settings.Default.ConnectionFileKdfIterations = _iterations;
        _rsa.Dispose();
        _ecc.Dispose();
        FileTestHelpers.DeleteDirectory(Path.GetDirectoryName(_file)!);
    }

    [Test]
    public void TheDialogSaysTheFileIsOnlyAsStrongAsItsWeakestSlotAndWhichSlotIsQuantumSafe()
    {
        using KeySlotsForm form = Form(ServiceWithOpenFile(FilePassword));

        Assert.Multiple(() =>
        {
            Assert.That(form.IntroText, Is.EqualTo(Language.strKeySlotsIntro));
            Assert.That(Language.strKeySlotsIntro, Does.Contain("weakest slot").And.Contain("quantum"));
        });
    }

    [Test]
    public void AnAddedCertificateSlotIsSavedAtOnceAndListed()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);

        bool saved = form.AddCertificate(_rsa, withPassword: false);

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.True);
            Assert.That(form.Rows, Is.EqualTo(new[]
            {
                (Language.strKeySlotTypePassword, ""),
                (Language.strKeySlotTypeCertificate, _rsa.Subject)
            }));
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("password,certificate"));
            Assert.That(_errors, Is.Empty);
        });
    }

    [Test]
    public void ACertificatePasswordSlotIsAdded()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);

        form.AddCertificate(_ecc, withPassword: true);

        Assert.That(SlotTypesOnDisk(), Is.EqualTo("password,certificate+password"));
    }

    [Test]
    public void AnUnsuitableCertificateIsShownAsAnErrorAndChangesNothing()
    {
        using X509Certificate2 signing = TestCertificates.Rsa(usage: X509KeyUsageFlags.DigitalSignature);
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);

        bool saved = form.AddCertificate(signing, withPassword: false);

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.False);
            Assert.That(_errors, Has.Count.EqualTo(1));
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("password"));
        });
    }

    [Test]
    public void ASlotIsRemovedAndTheLastOneCannotBe()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_rsa, withPassword: false);

        form.SelectSlot(0);
        bool canRemoveOfTwo = form.CanRemove;
        bool removed = form.RemoveSlot(0);
        form.SelectSlot(0);

        Assert.Multiple(() =>
        {
            Assert.That(canRemoveOfTwo, Is.True);
            Assert.That(removed, Is.True);
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("certificate"));
            Assert.That(form.CanRemove, Is.False);
        });
    }

    /// <summary>
    /// #470: removing the password slot with Remove, when no other slot needs the password,
    /// removes the password: the root shows none, and the file opens with the certificate only.
    /// </summary>
    [Test]
    public void RemovingThePasswordSlotLeavesTheFileWithoutAPassword()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_rsa, withPassword: false);

        bool removed = form.RemoveSlot(0);

        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.True);
            Assert.That(Root(service).Password, Is.False);
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.None));
            Assert.That(form.CanRemovePassword, Is.False);
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("certificate"));
            Assert.That(OpensWith(null, _rsa), Is.True);
            Assert.That(OpensWith(FilePassword), Is.False);
            Assert.That(_errors, Is.Empty);
        });
    }

    /// <summary>
    /// #470: a later save writes the same slots: the root holds no password that would bring the
    /// password slot back.
    /// </summary>
    [Test]
    public void ASaveAfterThePasswordSlotIsRemovedKeepsItRemoved()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_rsa, withPassword: false);
        form.RemoveSlot(0);

        service.SaveConnections();

        Assert.Multiple(() =>
        {
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("certificate"));
            Assert.That(OpensWith(null, _rsa), Is.True);
        });
    }

    /// <summary>
    /// #470: setting the same password again after its slot was removed writes a password slot.
    /// It used to count as unchanged and write nothing.
    /// </summary>
    [Test]
    public void AfterThePasswordSlotIsRemovedTheSamePasswordCanBeSetAgain()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_rsa, withPassword: false);
        form.RemoveSlot(0);

        bool saved = form.SetPassword(FilePassword);

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.True);
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("password,certificate"));
            Assert.That(OpensWith(FilePassword), Is.True);
            Assert.That(OpensWith(null, _rsa), Is.True);
            Assert.That(Root(service).Password, Is.True);
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.Known));
        });
    }

    /// <summary>#470: the same, from the root's property in the config grid.</summary>
    [Test]
    public void AfterThePasswordSlotIsRemovedTheRootCanSetTheSamePasswordAgain()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_rsa, withPassword: false);
        form.RemoveSlot(0);
        RootNodeInfo root = Root(service);

        root.Password = true;
        ConfigWindow.ApplyRootPasswordChange(root, () => FilePassword, service);

        Assert.Multiple(() =>
        {
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("password,certificate"));
            Assert.That(OpensWith(FilePassword), Is.True);
        });
    }

    /// <summary>
    /// A removal whose save fails puts the root's password back with the slots, so what is in
    /// memory is still what is on disk.
    /// </summary>
    [Test]
    public void AFailedSaveOfTheRemovalKeepsThePasswordOnTheRoot()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_rsa, withPassword: false);
        File.SetAttributes(_file, FileAttributes.ReadOnly);
        bool removed;
        try
        {
            removed = form.RemoveSlot(0);
        }
        finally
        {
            // The save's backup copy carries the attribute too.
            foreach (string file in Directory.GetFiles(Path.GetDirectoryName(_file)!))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.False);
            Assert.That(Root(service).Password, Is.True);
            Assert.That(Root(service).PasswordString, Is.EqualTo(FilePassword));
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.Known));
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("password,certificate"));
            Assert.That(_errors, Has.Count.EqualTo(1));
        });
    }

    /// <summary>
    /// The form says what the failure means for the slots, in the same box as the reason the save
    /// gives, not in a box of its own on top of that one (ADR-0065).
    /// </summary>
    [Test]
    public void AFailedSaveIsShownInOneBoxWithItsReason()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using var form = new KeySlotsForm(service, _source, null);
        File.SetAttributes(_file, FileAttributes.ReadOnly);
        using var recorder = new MessageRecorder();
        try
        {
            form.AddCertificate(_rsa, withPassword: false);
        }
        finally
        {
            // The save's backup copy carries the attribute too.
            foreach (string file in Directory.GetFiles(Path.GetDirectoryName(_file)!))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        IMessage[] shown = recorder.Messages.Where(message => message.BoxKind != MessageBoxKind.None).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(shown, Has.Length.EqualTo(2));
            Assert.That(shown.Select(message => message.BoxKind), Is.All.EqualTo(MessageBoxKind.UserAction));
            Assert.That(shown[0].Text, Does.Contain(_file));
            Assert.That(shown[^1].Text, Is.EqualTo(Language.strKeySlotsSaveFailed));
        });
    }

    /// <summary>#470: the forgotten password cannot make a certificate+password slot.</summary>
    [Test]
    public void AfterThePasswordSlotIsRemovedNoCertificatePasswordSlotCanBeAdded()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_rsa, withPassword: false);
        form.RemoveSlot(0);

        bool added = form.AddCertificate(_ecc, withPassword: true);

        Assert.Multiple(() =>
        {
            Assert.That(added, Is.False);
            Assert.That(_errors, Has.Count.EqualTo(1));
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("certificate"));
        });
    }

    /// <summary>A certificate+password slot that remains still needs the password, so the root keeps it.</summary>
    [Test]
    public void RemovingThePasswordSlotBesideACertificatePasswordSlotKeepsThePassword()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_ecc, withPassword: true);

        bool removed = form.RemoveSlot(0);
        service.SaveConnections();

        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.True);
            Assert.That(Root(service).Password, Is.True);
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.Known));
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("certificate+password"));
            Assert.That(OpensWith(FilePassword, _ecc), Is.True);
        });
    }

    /// <summary>#470: removing the last slot that needs the password, a certificate+password one, removes it.</summary>
    [Test]
    public void RemovingTheLastCertificatePasswordSlotLeavesTheFileWithoutAPassword()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_rsa, withPassword: false);
        form.AddCertificate(_ecc, withPassword: true);
        form.RemoveSlot(0);
        Assume.That(SlotTypesOnDisk(), Is.EqualTo("certificate,certificate+password"));

        bool removed = form.RemoveSlot(1);
        service.SaveConnections();

        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.True);
            Assert.That(Root(service).Password, Is.False);
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.None));
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("certificate"));
            Assert.That(OpensWith(null, _rsa), Is.True);
        });
    }

    [Test]
    public void WithoutAn30FileNothingCanBeAdded()
    {
        using KeySlotsForm form = Form(new ConnectionsService(new PuttySessionsManager()));

        Assert.Multiple(() =>
        {
            Assert.That(form.CanAdd, Is.False);
            Assert.That(form.IntroText, Is.EqualTo(Language.strKeySlotsNoFile));
        });
    }

    /// <summary>
    /// A model left from a file that is no longer loaded is not a file to change: the dialog says
    /// there is none and offers nothing.
    /// </summary>
    [Test]
    public void AModelWhoseFileIsNoLongerLoadedOffersNothing()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        service.IsConnectionsFileLoaded = false;
        using KeySlotsForm form = Form(service);

        Assert.Multiple(() =>
        {
            Assert.That(form.IntroText, Is.EqualTo(Language.strKeySlotsNoFile));
            Assert.That(form.Rows, Is.Empty);
            Assert.That(form.CanAdd, Is.False);
            Assert.That(form.CanSetPassword, Is.False);
            Assert.That(form.CanRemovePassword, Is.False);
        });
    }

    /// <summary>
    /// The dialog hands out no empty password: with a known password, an empty one is refused and
    /// the file stays as it is.
    /// </summary>
    [Test]
    public void AnEmptyPasswordIsRefusedAndTheFileIsLeftAlone()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        string before = File.ReadAllText(_file);

        bool saved = form.SetPassword("");

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.False);
            Assert.That(File.ReadAllText(_file), Is.EqualTo(before));
            Assert.That(Root(service).PasswordString, Is.EqualTo(FilePassword));
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.Known));
        });
    }

    /// <summary>
    /// The line about the password shows only when there is something to say: an empty label
    /// would still take a line.
    /// </summary>
    [TestCase(null, true)]
    [TestCase(FilePassword, false)]
    public void ThePasswordNoteIsShownOnlyWhenItHasText(string? password, bool shown)
    {
        using KeySlotsForm form = Form(ServiceWithOpenFile(password));
        form.Show();

        Assert.Multiple(() =>
        {
            Assert.That(form.PasswordNote, shown ? Is.Not.Empty : Is.Empty);
            Assert.That(FindControl<Label>(form, "labelPasswordNote").Visible, Is.EqualTo(shown));
        });
    }

    /// <summary>Selecting a slot in the list, as the user does, offers to remove it.</summary>
    [Test]
    public void SelectingASlotInTheListOffersToRemoveIt()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_rsa, withPassword: false);
        form.Show();
        Assume.That(form.CanRemove, Is.False);

        FindControl<ListView>(form, "listSlots").Items[1].Selected = true;

        Assert.That(form.CanRemove, Is.True);
    }

    /// <summary>Every certificate+password slot that goes with the password is counted in the warning.</summary>
    [Test]
    public void TheRemovalWarningCountsEveryCertificatePasswordSlot()
    {
        ConfVersion30FileCryptography file = ConfVersion30FileCryptography
            .Create(FilePassword, ConfVersion30Iterations.Minimum, EncryptionScope.FullFile)
            .WithCertificateSlot(_ecc, true, ConfVersion30Iterations.Minimum, _source)
            .WithCertificateSlot(_rsa, true, ConfVersion30Iterations.Minimum, _source);

        string text = KeySlotsForm.RemovePasswordConfirmText(file);

        Assert.That(text, Does.Contain(string.Format(
            CultureInfo.CurrentCulture, CompositeFormat.Parse(Language.strKeySlotsRemovePasswordDropsSlots), 2)));
    }

    /// <summary>With no certificate+password slot, the warning speaks of no slots going with the password.</summary>
    [Test]
    public void TheRemovalWarningMentionsNoDroppedSlotsWhenNoneGo()
    {
        ConfVersion30FileCryptography file = ConfVersion30FileCryptography
            .Create(FilePassword, ConfVersion30Iterations.Minimum, EncryptionScope.FullFile)
            .WithCertificateSlot(_rsa, false, ConfVersion30Iterations.Minimum, _source);

        string text = KeySlotsForm.RemovePasswordConfirmText(file);

        Assert.That(text, Is.EqualTo(Language.strKeySlotsRemovePasswordConfirm));
    }

    /// <summary>
    /// Each button of the dialog opens what it promises, and changes nothing when that is
    /// cancelled (#531).
    /// </summary>
    [TestCase("buttonAdd", nameof(Language.strCertificatePickerTitle))]
    [TestCase("buttonRemove", nameof(Language.strKeySlotsTitle))]
    [TestCase("buttonPassword", null)]
    [TestCase("buttonRemovePassword", nameof(Language.strKeySlotsTitle))]
    public void AButtonAsksFirstAndChangesNothingWhenCancelled(string button, string? titleResource)
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_rsa, withPassword: false);
        form.Show();
        form.SelectSlot(1);
        // The password dialog's title names the file.
        string title = titleResource == null
            ? string.Format(CultureInfo.CurrentCulture, CompositeFormat.Parse(Language.strTitlePasswordWithName),
                            Path.GetFileName(_file))
            : Language.ResourceManager.GetString(titleResource, Language.Culture)!;

        IReadOnlyList<string> opened = ModalDialogProbe.TitlesOpenedBy(
            () => FindControl<Button>(form, button).PerformClick());

        Assert.Multiple(() =>
        {
            Assert.That(opened, Has.Count.EqualTo(1), "The button opened no dialog.");
            if (ModalDialogProbe.DialogsCanOpen)
            {
                Assert.That(opened, Is.EqualTo(new[] { title }));
            }

            Assert.That(SlotTypesOnDisk(), Is.EqualTo("password,certificate"));
        });
    }

    /// <summary>OK in the picker is offered only once a certificate is selected.</summary>
    [Test]
    public void ThePickerOffersOkOnlyOnceACertificateIsSelected()
    {
        using var picker = new CertificatePickerForm(_source, passwordAvailable: true);
        picker.Show();
        bool before = FindControl<Button>(picker, "buttonOk").Enabled;

        FindControl<ListView>(picker, "listCertificates").Items[0].Selected = true;

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.False);
            Assert.That(FindControl<Button>(picker, "buttonOk").Enabled, Is.True);
        });
    }

    [Test]
    public void ThePickerListsOnlyCertificatesThatCanHoldASlot()
    {
        using X509Certificate2 signing = TestCertificates.Rsa(
            subject: "CN=Signing only", usage: X509KeyUsageFlags.DigitalSignature);
        var source = new TestCertificateSource(_rsa, signing, _ecc);

        using var picker = new CertificatePickerForm(source, passwordAvailable: true);
        picker.Select(0);

        Assert.Multiple(() =>
        {
            Assert.That(picker.ListedSubjects, Is.EqualTo(new[] { _ecc.Subject, _rsa.Subject }));
            Assert.That(picker.Selected?.Thumbprint, Is.EqualTo(_ecc.Thumbprint));
            Assert.That(picker.WithPassword, Is.True);
        });
    }

    [Test]
    public void ThePickerOffersNoPasswordSlotWithoutAKnownPassword()
    {
        using var picker = new CertificatePickerForm(_source, passwordAvailable: false);

        Assert.That(picker.WithPassword, Is.False);
    }

    /// <summary>An expired certificate still opens the file; a save warns once to add a current one.</summary>
    [Test]
    public void ASaveWarnsOnceAboutAnExpiredSlotCertificate()
    {
        using X509Certificate2 expired = TestCertificates.Rsa(subject: "CN=Expired", expired: true);
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using var recorder = new MessageRecorder();
        service.ChangeKeySlots(file => file.WithCertificateSlot(
            expired, false, ConfVersion30Iterations.Minimum, new TestCertificateSource(expired)));

        service.SaveConnections();
        service.SaveConnections();

        Assert.That(recorder.Matching(MessageClass.WarningMsg, expired.Thumbprint), Has.Count.EqualTo(1));
    }

    /// <summary>An expired certificate is warned about as expired, not as revoked.</summary>
    [Test]
    public void TheWarningAboutAnExpiredSlotCertificateSaysItExpired()
    {
        using X509Certificate2 expired = TestCertificates.Rsa(subject: "CN=Expired", expired: true);
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using var recorder = new MessageRecorder();
        service.ChangeKeySlots(file => file.WithCertificateSlot(
            expired, false, ConfVersion30Iterations.Minimum, new TestCertificateSource(expired)));

        IMessage warning = recorder.Matching(MessageClass.WarningMsg, expired.Thumbprint).Single();

        Assert.That(warning.Text, Is.EqualTo(string.Format(
            CultureInfo.CurrentCulture, CompositeFormat.Parse(Language.strConnectionFileCertificateExpired),
            expired.Subject, expired.Thumbprint, expired.NotAfter)));
    }

    /// <summary>
    /// A file opened only by a certificate is not "only obfuscated", though its root has no password.
    /// </summary>
    [Test]
    public void ACertificateOnlyFileIsNotWarnedAboutAsObfuscated()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        service.ChangeKeySlots(file => file.WithCertificateSlot(_rsa, false, ConfVersion30Iterations.Minimum, _source));
        service.ChangeKeySlots(file => file.WithoutSlot(file.Slots[0]));
        var root = (RootNodeInfo)service.ConnectionTreeModel!.RootNodes[0];
        root.PasswordString = "";
        using var recorder = new MessageRecorder();

        service.SaveConnections();

        Assert.Multiple(() =>
        {
            Assert.That(ConnectionsService.IsOnlyObfuscated(service.ConnectionTreeModel!), Is.False);
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("certificate"));
            Assert.That(recorder.Matching(MessageClass.WarningMsg, Language.strConnectionFileObfuscatedWarning),
                        Is.Empty);
        });
    }

    [Test]
    public void AFileWithAKnownPasswordOffersToChangeAndRemoveIt()
    {
        using KeySlotsForm form = Form(ServiceWithOpenFile(FilePassword));

        Assert.Multiple(() =>
        {
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.Known));
            Assert.That(form.PasswordButtonText, Is.EqualTo(Language.strKeySlotsChangePassword));
            Assert.That(form.CanSetPassword, Is.True);
            Assert.That(form.CanRemovePassword, Is.True);
            Assert.That(form.PasswordNote, Is.Empty);
        });
    }

    [Test]
    public void AnObfuscatedOnlyFileOffersToSetAPasswordAndSaysAnyoneCanOpenIt()
    {
        using KeySlotsForm form = Form(ServiceWithOpenFile(null));

        Assert.Multiple(() =>
        {
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.None));
            Assert.That(form.PasswordButtonText, Is.EqualTo(Language.strKeySlotsSetPassword));
            Assert.That(form.CanSetPassword, Is.True);
            Assert.That(form.CanRemovePassword, Is.False);
            Assert.That(form.PasswordNote, Is.EqualTo(Language.strKeySlotsPasswordNoteObfuscated));
        });
    }

    [Test]
    public void ACertificateOnlyFileOffersToSetAPassword()
    {
        ConnectionsService service = ServiceWithOpenFile(null);
        service.ChangeKeySlots(file => file.WithCertificateSlot(_rsa, false, ConfVersion30Iterations.Minimum, _source));
        Assume.That(SlotTypesOnDisk(), Is.EqualTo("certificate"));
        using KeySlotsForm form = Form(service);

        Assert.Multiple(() =>
        {
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.None));
            Assert.That(form.PasswordButtonText, Is.EqualTo(Language.strKeySlotsSetPassword));
            Assert.That(form.CanSetPassword, Is.True);
            Assert.That(form.CanRemovePassword, Is.False);
            Assert.That(form.PasswordNote, Is.Empty);
        });
    }

    /// <summary>
    /// ADR-0056: opened with a certificate, the password is not known. A new one replaces it, and
    /// removing it is not offered: a save without a password leaves every slot as it is.
    /// </summary>
    [Test]
    public void AFileOpenedByCertificateOffersToReplaceThePasswordButNotToRemoveIt()
    {
        using KeySlotsForm form = Form(ServiceOpenedByCertificate());

        Assert.Multiple(() =>
        {
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.NotKnown));
            Assert.That(form.PasswordButtonText, Is.EqualTo(Language.strKeySlotsChangePassword));
            Assert.That(form.CanSetPassword, Is.True);
            Assert.That(form.CanRemovePassword, Is.False);
            Assert.That(form.PasswordNote, Is.EqualTo(Language.strKeySlotsPasswordNoteNotKnown));
        });
    }

    [Test]
    public void WithoutAn30FileThePasswordCannotBeChangedHere()
    {
        using KeySlotsForm form = Form(new ConnectionsService(new PuttySessionsManager()));

        Assert.Multiple(() =>
        {
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.NoFile));
            Assert.That(form.CanSetPassword, Is.False);
            Assert.That(form.CanRemovePassword, Is.False);
        });
    }

    /// <summary>ADR-0056: setting a password on an obfuscated file replaces the obfuscated slot.</summary>
    [Test]
    public void SettingAPasswordOnAnObfuscatedFileSavesAtOnceWithOnlyAPasswordSlot()
    {
        ConnectionsService service = ServiceWithOpenFile(null);
        using KeySlotsForm form = Form(service);

        bool saved = form.SetPassword("the new file password");

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.True);
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("password"));
            Assert.That(OpensWith("the new file password"), Is.True);
            Assert.That(Root(service).Password, Is.True);
            Assert.That(form.Rows, Is.EqualTo(new[] { (Language.strKeySlotTypePassword, "") }));
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.Known));
            Assert.That(_errors, Is.Empty);
        });
    }

    /// <summary>ADR-0052 and ADR-0056: a new key; the certificate+password slot takes the new password.</summary>
    [Test]
    public void ChangingAKnownPasswordRewrapsTheCertificateSlotsWithTheNewOne()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_rsa, withPassword: false);
        form.AddCertificate(_ecc, withPassword: true);

        bool saved = form.SetPassword("the new file password");

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.True);
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("password,certificate,certificate+password"));
            Assert.That(OpensWith("the new file password"), Is.True);
            Assert.That(OpensWith(FilePassword), Is.False);
            Assert.That(OpensWith("the new file password", _ecc), Is.True);
            Assert.That(OpensWith(null, _rsa), Is.True);
            Assert.That(_errors, Is.Empty);
        });
    }

    /// <summary>
    /// ADR-0056: removing the password drops the certificate+password slots and keeps the certificate ones.
    /// </summary>
    [Test]
    public void RemovingAKnownPasswordKeepsThePlainCertificateSlotsAndDropsTheOthers()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);
        form.AddCertificate(_rsa, withPassword: false);
        form.AddCertificate(_ecc, withPassword: true);
        using var recorder = new MessageRecorder();

        bool saved = form.RemovePassword();

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.True);
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("certificate"));
            Assert.That(OpensWith(null, _rsa), Is.True);
            Assert.That(Root(service).Password, Is.False);
            Assert.That(form.Rows, Is.EqualTo(new[] { (Language.strKeySlotTypeCertificate, _rsa.Subject) }));
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.None));
            Assert.That(recorder.Matching(MessageClass.WarningMsg,
                                          Language.strConnectionFileCertificatePasswordSlotsDropped),
                        Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void RemovingTheOnlyProtectionLeavesAnObfuscatedFile()
    {
        ConnectionsService service = ServiceWithOpenFile(FilePassword);
        using KeySlotsForm form = Form(service);

        bool saved = form.RemovePassword();

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.True);
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("obfuscated"));
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.None));
        });
    }

    /// <summary>ADR-0056: a new password on a file opened by certificate is a change, with every slot kept.</summary>
    [Test]
    public void ANewPasswordOnAFileOpenedByCertificateReplacesTheOldOne()
    {
        ConnectionsService service = ServiceOpenedByCertificate();
        using KeySlotsForm form = Form(service);

        bool saved = form.SetPassword("the new file password");

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.True);
            Assert.That(SlotTypesOnDisk(), Is.EqualTo("password,certificate,certificate+password"));
            Assert.That(OpensWith("the new file password"), Is.True);
            Assert.That(OpensWith(FilePassword), Is.False);
            Assert.That(OpensWith("the new file password", _ecc), Is.True);
            Assert.That(OpensWith(null, _rsa), Is.True);
            Assert.That(form.PasswordState, Is.EqualTo(KeySlotsForm.FilePasswordState.Known));
        });
    }

    [Test]
    public void RemovingThePasswordOfAFileOpenedByCertificateChangesNothing()
    {
        ConnectionsService service = ServiceOpenedByCertificate();
        string before = File.ReadAllText(_file);
        using KeySlotsForm form = Form(service);

        bool saved = form.RemovePassword();

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.False);
            Assert.That(File.ReadAllText(_file), Is.EqualTo(before));
        });
    }

    /// <summary>The dialog and the root's property are one implementation, so they write the same slots.</summary>
    [TestCase("set on an obfuscated file")]
    [TestCase("change a known password")]
    [TestCase("remove a known password")]
    [TestCase("set on a file opened by certificate")]
    public void TheDialogAndTheRootPropertyWriteTheSameSlots(string change)
    {
        string viaDialog = SlotsAfter(change, (service, password) =>
        {
            using KeySlotsForm form = Form(service);
            return password == null ? form.RemovePassword() : form.SetPassword(password);
        });
        string viaRoot = SlotsAfter(change, (service, password) =>
        {
            RootNodeInfo root = Root(service);
            // The grid sets the flag before the window completes the change.
            root.Password = password != null;
            ConfigWindow.ApplyRootPasswordChange(root, () => password, service);
            return true;
        });

        Assert.That(viaDialog, Is.EqualTo(viaRoot));
    }

    [Test]
    public void RemovingAPasswordWarnsAboutTheSlotsThatGoWithIt()
    {
        ConfVersion30FileCryptography file = ConfVersion30FileCryptography
            .Create(FilePassword, ConfVersion30Iterations.Minimum, EncryptionScope.FullFile)
            .WithCertificateSlot(_ecc, true, ConfVersion30Iterations.Minimum, _source);
        ConfVersion30FileCryptography withPlain = file
            .WithCertificateSlot(_rsa, false, ConfVersion30Iterations.Minimum, _source);

        string onlyPassword = KeySlotsForm.RemovePasswordConfirmText(file);
        string withCertificate = KeySlotsForm.RemovePasswordConfirmText(withPlain);

        Assert.Multiple(() =>
        {
            Assert.That(onlyPassword, Does.StartWith(Language.strKeySlotsRemovePasswordConfirm));
            Assert.That(onlyPassword, Does.Contain(string.Format(
                CultureInfo.CurrentCulture, CompositeFormat.Parse(Language.strKeySlotsRemovePasswordDropsSlots), 1)));
            Assert.That(onlyPassword, Does.Contain(Language.strKeySlotsRemovePasswordLeavesNothing));
            Assert.That(withCertificate, Does.Not.Contain(Language.strKeySlotsRemovePasswordLeavesNothing));
        });
    }

    /// <summary>
    /// The slots on disk, type and certificate, after <paramref name="change"/> made by <paramref name="route"/>.
    /// </summary>
    private string SlotsAfter(string change, Func<ConnectionsService, string?, bool> route)
    {
        ConnectionsService service = change switch
        {
            "set on an obfuscated file" => ServiceWithOpenFile(null),
            "set on a file opened by certificate" => ServiceOpenedByCertificate(),
            _ => ServiceWithOpenFile(FilePassword)
        };
        if (change is "change a known password" or "remove a known password")
        {
            service.ChangeKeySlots(file => file.WithCertificateSlot(
                _rsa, false, ConfVersion30Iterations.Minimum, _source));
            service.ChangeKeySlots(file => file.WithCertificateSlot(
                _ecc, true, ConfVersion30Iterations.Minimum, _source));
        }

        string? password = change == "remove a known password" ? null : "the new file password";
        Assume.That(route(service, password), Is.True);
        return string.Join(",", XDocument.Load(_file).Root!.Elements("KeySlot")
            .Select(slot => slot.Attribute("Type")!.Value + " " +
                            (slot.Attribute("Thumbprint")?.Value ?? "")));
    }

    /// <summary>
    /// A file with a password, a certificate slot and a certificate+password slot, opened with the
    /// certificate slot, so the password is not known (ADR-0056).
    /// </summary>
    private ConnectionsService ServiceOpenedByCertificate()
    {
        ConfVersion30FileCryptography file = ConfVersion30FileCryptography
            .Create(FilePassword, ConfVersion30Iterations.Minimum, EncryptionScope.FullFile)
            .WithCertificateSlot(_rsa, false, ConfVersion30Iterations.Minimum, _source)
            .WithCertificateSlot(_ecc, true, ConfVersion30Iterations.Minimum, _source);
        byte[] secret = CertificateKeySlots.RecoverSecret(file.Slots[1].Certificate!, _source);
        var opened = ConfVersion30FileCryptography.Open(
            file.Slots, file.Slots[1], null, secret, EncryptionScope.FullFile, Pbkdf2HmacSha512KeyDerivation.Instance);
        Assume.That(opened.PasswordKnown, Is.False);

        var model = new ConnectionTreeModel();
        // The root of a file opened by certificate shows no password.
        model.AddRootNode(new RootNodeInfo(RootNodeType.Connection) { PasswordString = "" });
        model.FileCryptography = opened;
        var service = new ConnectionsService(new PuttySessionsManager()) { CertificateSource = _source };
        service.SaveConnections(model, new SaveFilter(), _file, forceSave: true);
        service.ConnectionTreeModel = model;
        service.IsConnectionsFileLoaded = true;
        Assume.That(SlotTypesOnDisk(), Is.EqualTo("password,certificate,certificate+password"));
        return service;
    }

    private static RootNodeInfo Root(ConnectionsService service)
    {
        return service.ConnectionTreeModel!.RootNodes.OfType<RootNodeInfo>().First();
    }

    /// <summary>
    /// Whether the file on disk opens with <paramref name="password"/> (asked for once, if at all)
    /// and the private keys of <paramref name="certificates"/>.
    /// </summary>
    private bool OpensWith(string? password, params X509Certificate2[] certificates)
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
        })
        {
            CertificateSource = new TestCertificateSource(certificates)
        };

        try
        {
            return deserializer.Deserialize(File.ReadAllText(_file)) != null;
        }
        catch (Exception ex) when (ex is EncryptionException
                                       or InvalidOperationException
                                       or CertificateNotFoundException
                                       // Every slot needs a certificate that was not given.
                                       or InvalidDataException)
        {
            return false;
        }
    }

    private static T FindControl<T>(Form form, string name)
        where T : Control
    {
        Control[] matches = form.Controls.Find(name, true);
        Assert.That(matches, Is.Not.Empty, $"No control named '{name}' on {form.GetType().Name}.");
        return (T)matches[0];
    }

    private KeySlotsForm Form(ConnectionsService service)
    {
        return new KeySlotsForm(service, _source, message => _errors.Add(message));
    }

    /// <param name="password">The file password, or null for an obfuscated file.</param>
    private ConnectionsService ServiceWithOpenFile(string? password)
    {
        var model = new ConnectionTreeModel();
        model.AddRootNode(new RootNodeInfo(RootNodeType.Connection) { PasswordString = password ?? "" });
        var service = new ConnectionsService(new PuttySessionsManager()) { CertificateSource = _source };
        model.FileCryptography = ConfVersion30FileCryptography.Create(
            password, ConfVersion30Iterations.Minimum, EncryptionScope.FullFile);
        service.SaveConnections(model, new SaveFilter(), _file, forceSave: true);
        service.ConnectionTreeModel = model;
        service.IsConnectionsFileLoaded = true;
        return service;
    }

    /// <summary>The slot types in the file, comma-separated.</summary>
    private string SlotTypesOnDisk()
    {
        return string.Join(",", XDocument.Load(_file).Root!.Elements("KeySlot")
            .Select(slot => slot.Attribute("Type")!.Value));
    }
}
