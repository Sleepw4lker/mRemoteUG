using System.Diagnostics.CodeAnalysis;

using mRemoteUG.UI.Forms;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Forms;

[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _passwordForm after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class PasswordFormTests
{
    // Rebuilt by [SetUp] before each test, so null! rather than an initializer here;
    // see ADR-0022 on when that is the right answer.
    private PasswordForm _passwordForm = null!;

    [SetUp]
    public void Setup()
    {
        _passwordForm = new PasswordForm();
        _passwordForm.Show();
    }

    [TearDown]
    public void Teardown()
    {
        _passwordForm.Dispose();
    }

    [Test]
    public void PasswordFormText()
    {
        Assert.That(_passwordForm.Text, Does.Match("Password"));
    }

    [Test]
    public void ClickingCancelClosesPasswordForm()
    {
        bool eventFired = false;
        _passwordForm.FormClosed += (o, e) => eventFired = true;

        Button cancelButton = FindButton("btnCancel");
        cancelButton.PerformClick();

        Assert.That(eventFired, Is.True);
    }

    [Test]
    public void ANewPasswordOfSpacesOnlyIsRefused()
    {
        Assert.That(PasswordForm.NewPasswordProblem("        ", "        "),
                    Is.EqualTo(Language.strPasswordStatusWhitespace));
    }

    [Test]
    public void ANewPasswordThatIsTooShortIsRefused()
    {
        Assert.That(PasswordForm.NewPasswordProblem("ab", "ab"), Is.EqualTo(Language.strPasswordStatusTooShort));
    }

    // ADR-0051: at least 8 characters, enforced when a password is set or changed.
    [TestCase("1234567", false)]
    [TestCase("12345678", true)]
    public void ANewPasswordNeedsAtLeastEightCharacters(string password, bool accepted)
    {
        Assert.That(
            PasswordForm.NewPasswordProblem(password, password),
            accepted ? Is.Null : Is.EqualTo(Language.strPasswordStatusTooShort));
    }

    /// <summary>
    /// A character outside the Basic Multilingual Plane is one character, as the user sees it, not
    /// the two UTF-16 code units .NET counts: seven emoji are fourteen code units and still too short.
    /// </summary>
    [Test]
    public void TheLengthCountsCharactersNotCodeUnits()
    {
        string sevenEmoji = string.Concat(Enumerable.Repeat("😀", 7));
        Assume.That(sevenEmoji, Has.Length.EqualTo(14));

        Assert.That(
            PasswordForm.NewPasswordProblem(sevenEmoji, sevenEmoji),
            Is.EqualTo(Language.strPasswordStatusTooShort));
    }

    // ADR-0051: a warning below 15 characters, which the user can accept.
    [TestCase("12345678", true)]
    [TestCase("12345678901234", true)]
    [TestCase("123456789012345", false)]
    public void ANewPasswordShorterThanFifteenCharactersIsWarnedAbout(string password, bool warned)
    {
        Assert.That(
            PasswordForm.NewPasswordWarning(password),
            warned ? Is.EqualTo(Language.strPasswordStatusShortWarning) : Is.Null);
    }

    [Test]
    public void OkWithAShortNewPasswordWarnsFirstAndAcceptsTheSecondTime()
    {
        FindControl<System.Windows.Forms.TextBox>("txtPassword").Text = "12345678";
        FindControl<System.Windows.Forms.TextBox>("txtVerify").Text = "12345678";

        FindButton("btnOK").PerformClick();
        DialogResult afterFirst = _passwordForm.DialogResult;
        string status = FindControl<Label>("lblStatus").Text;
        FindButton("btnOK").PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(afterFirst, Is.Not.EqualTo(DialogResult.OK));
            Assert.That(status, Is.EqualTo(Language.strPasswordStatusShortWarning));
            Assert.That(_passwordForm.DialogResult, Is.EqualTo(DialogResult.OK));
        });
    }

    [Test]
    public void ChangingTheShortPasswordAfterTheWarningWarnsAgain()
    {
        FindControl<System.Windows.Forms.TextBox>("txtPassword").Text = "12345678";
        FindControl<System.Windows.Forms.TextBox>("txtVerify").Text = "12345678";
        FindButton("btnOK").PerformClick();

        FindControl<System.Windows.Forms.TextBox>("txtPassword").Text = "123456789";
        FindControl<System.Windows.Forms.TextBox>("txtVerify").Text = "123456789";
        FindButton("btnOK").PerformClick();

        Assert.That(_passwordForm.DialogResult, Is.Not.EqualTo(DialogResult.OK));
    }

    [Test]
    public void ANewPasswordWhoseTwoEntriesDifferIsRefused()
    {
        Assert.That(
            PasswordForm.NewPasswordProblem("a long secret", "a long secreT"),
            Is.EqualTo(Language.strPasswordStatusMustMatch));
    }

    // Format 3.0 (#318) encodes the password with a strict UTF-8 encoder, which cannot encode
    // half a surrogate pair. A new password is refused before it can be set.
    // A TestCaseSource, not [TestCase]: attribute arguments are stored as UTF-8 in the assembly's
    // metadata, which turns a lone surrogate into U+FFFD before the test ever sees it.
    private static readonly TestCaseData[] s_brokenUnicodePasswords =
    [
        new TestCaseData("abc\uD800def").SetArgDisplayNames("a lone high surrogate"),
        new TestCaseData("abc\uDC00def").SetArgDisplayNames("a lone low surrogate"),
        new TestCaseData("abcdef\uD83D").SetArgDisplayNames("a high surrogate at the end"),
        new TestCaseData("\uDE00abcdef").SetArgDisplayNames("a low surrogate at the start"),
        new TestCaseData("abc\uDE00\uD83Ddef").SetArgDisplayNames("a pair in the wrong order"),
    ];

    [TestCaseSource(nameof(s_brokenUnicodePasswords))]
    public void ANewPasswordWithBrokenUnicodeIsRefused(string password)
    {
        Assert.That(password.Any(char.IsSurrogate), Is.True, "The test data lost its surrogate on the way in.");
        Assert.That(
            PasswordForm.NewPasswordProblem(password, password),
            Is.EqualTo(Language.strPasswordStatusBrokenUnicode));
    }

    [Test]
    public void ANewPasswordWithAWholeSurrogatePairIsAccepted()
    {
        const string password = "abc😀defghij";

        Assert.That(PasswordForm.NewPasswordProblem(password, password), Is.Null);
    }

    [Test]
    public void OkWithANewPasswordWithBrokenUnicodeKeepsTheDialogOpenAndSaysWhy()
    {
        FindControl<System.Windows.Forms.TextBox>("txtPassword").Text = "abc\uD800def";
        FindControl<System.Windows.Forms.TextBox>("txtVerify").Text = "abc\uD800def";

        FindButton("btnOK").PerformClick();

        Assert.That(_passwordForm.DialogResult, Is.Not.EqualTo(DialogResult.OK));
        Assert.That(FindControl<Label>("lblStatus").Text, Is.EqualTo(Language.strPasswordStatusBrokenUnicode));
    }

    [Test]
    public void AValidNewPasswordIsAccepted()
    {
        Assert.That(PasswordForm.NewPasswordProblem(" s e c r e t ", " s e c r e t "), Is.Null);
    }

    [Test]
    public void OkWithARefusedNewPasswordKeepsTheDialogOpenAndSaysWhy()
    {
        FindControl<System.Windows.Forms.TextBox>("txtPassword").Text = "ab";
        FindControl<System.Windows.Forms.TextBox>("txtVerify").Text = "ab";

        FindButton("btnOK").PerformClick();

        Assert.That(_passwordForm.DialogResult, Is.Not.EqualTo(DialogResult.OK));
        Assert.That(FindControl<Label>("lblStatus").Text, Is.EqualTo(Language.strPasswordStatusTooShort));
        Assert.That(FindControl<Label>("lblStatus").Visible, Is.True, "The reason is set but not shown.");
    }

    [TestCase("txtPassword")]
    [TestCase("txtVerify")]
    public void TypingAfterARefusalHidesTheReason(string box)
    {
        FindControl<System.Windows.Forms.TextBox>("txtPassword").Text = "ab";
        FindControl<System.Windows.Forms.TextBox>("txtVerify").Text = "ab";
        FindButton("btnOK").PerformClick();
        Assume.That(FindControl<Label>("lblStatus").Visible, Is.True);

        FindControl<System.Windows.Forms.TextBox>(box).Text = "abc";

        Assert.That(FindControl<Label>("lblStatus").Visible, Is.False);
    }

    [Test]
    public void ANewPasswordIsAskedForTwice()
    {
        Assert.Multiple(() =>
        {
            Assert.That(FindControl<System.Windows.Forms.TextBox>("txtVerify").Visible, Is.True);
            Assert.That(FindControl<Label>("lblVerify").Visible, Is.True);
        });
    }

    [Test]
    public void AnExistingPasswordIsAskedForOnce()
    {
        _passwordForm.Dispose();
        _passwordForm = new PasswordForm(newPasswordMode: false);
        _passwordForm.Show();

        Assert.Multiple(() =>
        {
            Assert.That(FindControl<System.Windows.Forms.TextBox>("txtVerify").Visible, Is.False);
            Assert.That(FindControl<Label>("lblVerify").Visible, Is.False);
        });
    }

    /// <summary>The password does not stay in the dialog's boxes once it is closed.</summary>
    [Test]
    public void ClosingTheDialogClearsBothBoxes()
    {
        System.Windows.Forms.TextBox password = FindControl<System.Windows.Forms.TextBox>("txtPassword");
        System.Windows.Forms.TextBox verify = FindControl<System.Windows.Forms.TextBox>("txtVerify");
        password.Text = "a secret of 15+ chars";
        verify.Text = "a secret of 15+ chars";
        string? afterClose = null;
        _passwordForm.FormClosed += (_, _) => afterClose = password.Text + "|" + verify.Text;

        FindButton("btnCancel").PerformClick();

        Assert.That(afterClose, Is.EqualTo("|"));
    }

    [Test]
    public void OkWithAValidNewPasswordAccepts()
    {
        FindControl<System.Windows.Forms.TextBox>("txtPassword").Text = "a secret of 15+ chars";
        FindControl<System.Windows.Forms.TextBox>("txtVerify").Text = "a secret of 15+ chars";

        FindButton("btnOK").PerformClick();

        Assert.That(_passwordForm.DialogResult, Is.EqualTo(DialogResult.OK));
    }

    private Button FindButton(string name)
    {
        return FindControl<Button>(name);
    }

    private T FindControl<T>(string name)
        where T : Control
    {
        Control[] matches = _passwordForm.Controls.Find(name, true);
        Assert.That(matches, Is.Not.Empty, $"No control named '{name}' on {nameof(PasswordForm)}.");
        Assert.That(matches[0], Is.InstanceOf<T>());
        return (T)matches[0];
    }
}
