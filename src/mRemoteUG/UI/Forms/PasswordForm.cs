using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace mRemoteUG.UI.Forms;

public partial class PasswordForm
{
    /// <summary>The fewest characters a new password may have (ADR-0051).</summary>
    internal const int MinimumLength = 8;

    /// <summary>Below this many characters a new password is accepted only after a warning (ADR-0051).</summary>
    internal const int RecommendedLength = 15;

    private readonly string? _passwordName;
    private string _password = "";

    /// <summary>The new password the short-password warning was last shown for; OK again with it accepts.</summary>
    private string? _warnedFor;

    /// <summary>
    /// Puts the dialog into the New Password mode. An extra
    /// password box is shown which must match the first password
    /// to continue.
    /// </summary>
    private bool NewPasswordMode { get; }

    /// <summary>
    /// Creates a new password form for entering or setting a password.
    /// </summary>
    /// <param name="passwordName"></param>
    /// <param name="newPasswordMode">
    /// Puts the dialog into the New Password mode. An extra
    /// password box is shown which must match the first password
    /// to continue.
    /// </param>
    public PasswordForm(string? passwordName = null, bool newPasswordMode = true)
    {
        InitializeComponent();
        _passwordName = passwordName;
        NewPasswordMode = newPasswordMode;
    }

    /// <summary>
    /// Dispaly a dialog box requesting that the user 
    /// enter their password.
    /// </summary>
    /// <returns>The password entered, or null if the dialog was cancelled.</returns>
    public string? GetKey()
    {
        DialogResult dialog = ShowDialog();
        return dialog == DialogResult.OK
            ? _password
            : null;
    }

    #region Event Handlers
    [SuppressMessage("Style", "IDE1006", Justification = "The name is wired in PasswordForm.Designer.cs.")]
    private void frmPassword_Load(object sender, EventArgs e)
    {
        ApplyLanguage();

        if (NewPasswordMode)
        {
            return;
        }

        Height = Height - (txtVerify.Top - txtPassword.Top);
        lblVerify.Visible = false;
        txtVerify.Visible = false;
    }

    private void PasswordForm_FormClosed(object sender, FormClosedEventArgs e)
    {
        _password = txtPassword.Text;
        txtPassword.Text = "";
        txtVerify.Text = "";
        if (NewPasswordMode)
        {
            return;
        }

        Height = Height + (txtVerify.Top - txtPassword.Top);
    }

    [SuppressMessage("Style", "IDE1006", Justification = "The name is wired in PasswordForm.Designer.cs.")]
    private void btnCancel_Click(object sender, EventArgs e)
    {
        DialogResult = DialogResult.Cancel;
        Close();
    }

    [SuppressMessage("Style", "IDE1006", Justification = "The name is wired in PasswordForm.Designer.cs.")]
    private void btnOK_Click(object sender, EventArgs e)
    {
        // The dialog stays open, showing why, until the new password meets the rule.
        if (NewPasswordMode && !VerifyNewPassword())
        {
            return;
        }

        // A short one is warned about once; OK again with the same password accepts it.
        if (NewPasswordMode)
        {
            string? warning = NewPasswordWarning(txtPassword.Text);
            if (warning != null && !string.Equals(_warnedFor, txtPassword.Text, StringComparison.Ordinal))
            {
                _warnedFor = txtPassword.Text;
                ShowStatus(warning);
                return;
            }
        }

        DialogResult = DialogResult.OK;
    }

    [SuppressMessage("Style", "IDE1006", Justification = "The name is wired in PasswordForm.Designer.cs.")]
    private void txtPassword_TextChanged(object sender, EventArgs e)
    {
        HideStatus();
    }
    #endregion

    #region Private Methods
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    private void ApplyLanguage()
    {
        Text = string.IsNullOrEmpty(_passwordName)
            ? Language.strTitlePassword
            : string.Format(CultureInfo.CurrentCulture, Language.strTitlePasswordWithName, _passwordName);

        lblPassword.Text = Language.strLabelPassword;
        lblVerify.Text = Language.strLabelVerify;
        btnCancel.Text = Language.strButtonCancel;
        btnOK.Text = Language.strButtonOK;
    }

    private bool VerifyNewPassword()
    {
        string? problem = NewPasswordProblem(txtPassword.Text, txtVerify.Text);
        if (problem == null)
        {
            return true;
        }

        ShowStatus(problem);
        return false;
    }

    /// <summary>The rule a new password has to meet.</summary>
    /// <remarks>
    /// At least <see cref="MinimumLength"/> characters (ADR-0051), counted as the user sees them:
    /// a character outside the Basic Multilingual Plane is one, not the two UTF-16 code units .NET
    /// counts. The rule applies only when a password is set or changed, so a file with a shorter
    /// password still opens.
    /// </remarks>
    /// <returns>The status message saying why it is refused, or null when it is accepted.</returns>
    internal static string? NewPasswordProblem(string password, string verification)
    {
        // Format 3.0 (#318) encodes the password with a strict UTF-8 encoder, which cannot encode
        // half a surrogate pair. Refusing it when it is set keeps such a password out of any file.
        // First, because a lone surrogate cannot be counted as a character.
        if (HasLoneSurrogate(password))
        {
            return Language.strPasswordStatusBrokenUnicode;
        }

        if (CharacterCount(password) < MinimumLength)
        {
            return Language.strPasswordStatusTooShort;
        }

        // The encryption refuses a password of whitespace only, so the dialog must not hand one out.
        if (string.IsNullOrWhiteSpace(password))
        {
            return Language.strPasswordStatusWhitespace;
        }

        if (password != verification)
        {
            return Language.strPasswordStatusMustMatch;
        }

        return null;
    }

    /// <summary>
    /// The warning for a new password that meets the rule but is shorter than
    /// <see cref="RecommendedLength"/> characters, or null for none.
    /// </summary>
    internal static string? NewPasswordWarning(string password)
    {
        return CharacterCount(password) < RecommendedLength ? Language.strPasswordStatusShortWarning : null;
    }

    private static int CharacterCount(string text)
    {
        return text.EnumerateRunes().Count();
    }

    private static bool HasLoneSurrogate(string text)
    {
        ReadOnlySpan<char> rest = text;
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out _, out int consumed) != OperationStatus.Done)
            {
                return true;
            }

            rest = rest[consumed..];
        }

        return false;
    }

    private void ShowStatus(string status)
    {
        lblStatus.Visible = true;
        lblStatus.Text = status;
    }

    private void HideStatus()
    {
        lblStatus.Visible = false;
    }
    #endregion
}
