using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using mRemoteUG.App;
using mRemoteUG.Connection;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Tools;
using mRemoteUG.Tree.Root;

namespace mRemoteUG.UI.Forms;

/// <summary>
/// The open 3.0 file's key slots (ADR-0056): lists them, adds a certificate or
/// certificate+password slot, removes one, and sets, changes or removes the file password. Every
/// change is saved at once (<see cref="ConnectionsService.ChangeKeySlots"/>,
/// <see cref="ConnectionsService.ChangeFilePassword"/>). The text at the top says that the file is
/// only as strong as its weakest slot, and which slots are safe against a quantum computer.
/// </summary>
/// <remarks>
/// The password is also set on the root of the connection tree, in the config grid; both go
/// through <see cref="ConnectionsService.ChangeFilePassword"/> (#466). Laid out in code, with no
/// designer file: a table that sizes itself from the font.
/// </remarks>
public sealed class KeySlotsForm : Form
{
    private static readonly CompositeFormat s_dropsSlots =
        CompositeFormat.Parse(Language.strKeySlotsRemovePasswordDropsSlots);

    /// <summary>What the open file's password is, as far as the password actions go (ADR-0056).</summary>
    internal enum FilePasswordState
    {
        /// <summary>No 3.0 file is open.</summary>
        NoFile,

        /// <summary>No slot needs a password: the file is obfuscated or opens with certificates only.</summary>
        None,

        /// <summary>A slot needs the password, and the file was opened with it, or it was set since.</summary>
        Known,

        /// <summary>A slot needs the password, and the file was opened with a certificate: not known.</summary>
        NotKnown
    }

    private readonly ConnectionsService _connectionsService;
    private readonly ICertificateSource _certificateSource;
    private readonly Action<string> _showError;
    private readonly Label _intro;
    private readonly Label _passwordNote;
    private readonly ListView _list;
    private readonly Button _add;
    private readonly Button _remove;
    private readonly Button _password;
    private readonly Button _removePassword;

    public KeySlotsForm()
        : this(Runtime.ConnectionsService, Runtime.ConnectionsService.CertificateSource, null)
    {
    }

    /// <param name="connectionsService">The service whose open file this changes.</param>
    /// <param name="certificateSource">Where certificates and private keys are.</param>
    /// <param name="showError">
    /// Shows a failure. When null it is reported, and shown in one box with the reason a failed save
    /// has reported just before.
    /// </param>
    internal KeySlotsForm(
        ConnectionsService connectionsService,
        ICertificateSource certificateSource,
        Action<string>? showError)
    {
        ArgumentNullException.ThrowIfNull(connectionsService);

        ArgumentNullException.ThrowIfNull(certificateSource);

        _connectionsService = connectionsService;
        _certificateSource = certificateSource;
        _showError = showError ?? (message => Runtime.MessageCollector.AddMessage(
            MessageClass.WarningMsg, message, MessageBoxKind.UserAction));
        Text = Language.strKeySlotsTitle;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        // The designer's pattern, so the 96-DPI sizes below scale with the font (ADR-0010).
        SuspendLayout();
        AutoScaleDimensions = new SizeF(6F, 13F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(640, 340);
        MinimumSize = new Size(480, 280);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(8)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _intro = new Label { Name = "labelIntro", AutoSize = true, Dock = DockStyle.Fill };
        _passwordNote = new Label { Name = "labelPasswordNote", AutoSize = true, Dock = DockStyle.Fill };
        _list = new ListView
        {
            Name = "listSlots",
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false
        };
        _list.Columns.Add(Language.strKeySlotsColumnType, LogicalToDeviceUnits(170));
        _list.Columns.Add(Language.strKeySlotsColumnCertificate, LogicalToDeviceUnits(200));
        _list.Columns.Add(Language.strKeySlotsColumnThumbprint, LogicalToDeviceUnits(150));
        _list.Columns.Add(Language.strKeySlotsColumnExpires, LogicalToDeviceUnits(90));

        _add = new Button { Name = "buttonAdd", Text = Language.strKeySlotsAdd, AutoSize = true };
        _remove = new Button { Name = "buttonRemove", Text = Language.strKeySlotsRemove, AutoSize = true };
        _password = new Button { Name = "buttonPassword", Text = Language.strKeySlotsSetPassword, AutoSize = true };
        _removePassword = new Button
        {
            Name = "buttonRemovePassword",
            Text = Language.strKeySlotsRemovePassword,
            AutoSize = true
        };
        var close = new Button
        {
            Name = "buttonClose",
            Text = Language.strButtonClose,
            DialogResult = DialogResult.Cancel,
            AutoSize = true
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft
        };
        buttons.Controls.Add(close);
        buttons.Controls.Add(_remove);
        buttons.Controls.Add(_add);
        buttons.Controls.Add(_removePassword);
        buttons.Controls.Add(_password);

        layout.Controls.Add(_intro, 0, 0);
        layout.Controls.Add(_passwordNote, 0, 1);
        layout.Controls.Add(_list, 0, 2);
        layout.Controls.Add(buttons, 0, 3);
        Controls.Add(layout);
        ResumeLayout(false);
        PerformLayout();
        CancelButton = close;

        _add.Click += (_, _) => AddFromPicker();
        _remove.Click += (_, _) => RemoveSelected();
        _password.Click += (_, _) => SetPasswordFromDialog();
        _removePassword.Click += (_, _) => RemovePasswordAfterConfirming();
        _list.SelectedIndexChanged += (_, _) => UpdateButtons();
        Resize += (_, _) => WrapLabels();
        WrapLabels();
        RefreshSlots();
    }

    /// <summary>What the open file's password is, which decides the password actions.</summary>
    internal FilePasswordState PasswordState => StateOf(CurrentFile());

    /// <summary>The password button's text: Set password... or Change password....</summary>
    internal string PasswordButtonText => _password.Text;

    /// <summary>Whether a password can be set or changed now.</summary>
    internal bool CanSetPassword => _password.Enabled;

    /// <summary>Whether the password can be removed now.</summary>
    internal bool CanRemovePassword => _removePassword.Enabled;

    /// <summary>The line about the password under the text at the top; empty when there is nothing to say.</summary>
    internal string PasswordNote => _passwordNote.Text;

    /// <summary>The rows as shown: the slot type's name, then the certificate's subject, or empty.</summary>
    internal IReadOnlyList<(string Type, string Certificate)> Rows =>
        _list.Items.Cast<ListViewItem>().Select(item => (item.Text, item.SubItems[1].Text)).ToList();

    /// <summary>Whether a slot can be added now.</summary>
    internal bool CanAdd => _add.Enabled;

    /// <summary>Whether the selected slot can be removed now.</summary>
    internal bool CanRemove => _remove.Enabled;

    /// <summary>The text at the top.</summary>
    internal string IntroText => _intro.Text;

    /// <summary>Selects the slot at <paramref name="index"/>, for a test.</summary>
    internal void SelectSlot(int index)
    {
        _list.Items[index].Selected = true;
        UpdateButtons();
    }

    /// <summary>Adds a slot for <paramref name="certificate"/> and saves; a failure is shown, not thrown.</summary>
    /// <returns>Whether the file was saved with the new slot.</returns>
    internal bool AddCertificate(X509Certificate2 certificate, bool withPassword)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        int iterations = ConfVersion30Iterations.ForWriting(Settings.Default.ConnectionFileKdfIterations);
        return Change(
            file => file.WithCertificateSlot(certificate, withPassword, iterations, _certificateSource),
            Language.strKeySlotsAddFailed);
    }

    /// <summary>Removes the slot at <paramref name="index"/> and saves; a failure is shown, not thrown.</summary>
    /// <returns>Whether the file was saved without the slot.</returns>
    internal bool RemoveSlot(int index)
    {
        if (CurrentFile() is not { } file || index < 0 || index >= file.Slots.Count)
        {
            return false;
        }

        KeySlot slot = file.Slots[index];
        return Change(current => current.WithoutSlot(slot), Language.strKeySlotsRemoveFailed);
    }

    /// <summary>
    /// Sets or changes the file password and saves at once, as the root's property does
    /// (<see cref="ConnectionsService.ChangeFilePassword"/>); a failure is shown, not thrown.
    /// </summary>
    /// <returns>Whether the file was saved with the password.</returns>
    internal bool SetPassword(string password)
    {
        if (PasswordState == FilePasswordState.NoFile || string.IsNullOrEmpty(password))
        {
            return false;
        }

        return ChangePassword(password);
    }

    /// <summary>
    /// Removes the file password and saves at once, as the root's property does; only while the
    /// password is known. Opened with a certificate, a save without a password leaves every slot as
    /// it is (ADR-0056), so there is nothing this could remove.
    /// </summary>
    /// <returns>Whether the file was saved without the password.</returns>
    internal bool RemovePassword()
    {
        if (PasswordState != FilePasswordState.Known)
        {
            return false;
        }

        return ChangePassword(null);
    }

    /// <summary>
    /// The question before the password is removed: how many certificate+password slots go with
    /// it, and whether the file is then readable by anyone.
    /// </summary>
    internal static string RemovePasswordConfirmText(ConfVersion30FileCryptography file)
    {
        ArgumentNullException.ThrowIfNull(file);

        var text = new List<string> { Language.strKeySlotsRemovePasswordConfirm };
        int dropped = file.Slots.Count(slot => slot.Type == KeySlotType.CertificatePassword);
        if (dropped > 0)
        {
            text.Add(string.Format(CultureInfo.CurrentCulture, s_dropsSlots, dropped));
        }

        if (!file.Slots.Any(slot => slot.Type == KeySlotType.Certificate))
        {
            text.Add(Language.strKeySlotsRemovePasswordLeavesNothing);
        }

        return string.Join(Environment.NewLine + Environment.NewLine, text);
    }

    private static FilePasswordState StateOf(ConfVersion30FileCryptography? file)
    {
        if (file == null)
        {
            return FilePasswordState.NoFile;
        }

        if (!file.Slots.Any(slot => slot.NeedsPassword))
        {
            return FilePasswordState.None;
        }

        // A file that needs a password and does not hold one cannot have it removed here; that
        // is the certificate-opened file of ADR-0056.
        return file.PasswordAvailable ? FilePasswordState.Known : FilePasswordState.NotKnown;
    }

    private bool ChangePassword(string? password)
    {
        RootNodeInfo? root = _connectionsService.ConnectionTreeModel?.RootNodes.OfType<RootNodeInfo>().FirstOrDefault();
        if (root == null)
        {
            return false;
        }

        try
        {
            ConnectionsSaveResult result = _connectionsService.ChangeFilePassword(root, password);
            if (result == ConnectionsSaveResult.Failed)
            {
                _showError(Language.strKeySlotsPasswordSaveFailed);
            }

            return result == ConnectionsSaveResult.Saved;
        }
        finally
        {
            RefreshSlots();
        }
    }

    private void SetPasswordFromDialog()
    {
        if (PasswordState == FilePasswordState.NotKnown
            && MessageBox.Show(this, Language.strKeySlotsReplacePasswordConfirm, Language.strKeySlotsTitle,
                               MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
        {
            return;
        }

        string? password = MiscTools.PasswordDialog(Path.GetFileName(_connectionsService.ConnectionFileName));
        if (string.IsNullOrEmpty(password))
        {
            return;
        }

        SetPassword(password);
    }

    private void RemovePasswordAfterConfirming()
    {
        ConfVersion30FileCryptography? file = CurrentFile();
        if (file == null
            || MessageBox.Show(this, RemovePasswordConfirmText(file), Language.strKeySlotsTitle,
                               MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
        {
            return;
        }

        RemovePassword();
    }

    private void WrapLabels()
    {
        var maximum = new Size(Math.Max(ClientSize.Width - 24, 100), 0);
        _intro.MaximumSize = maximum;
        _passwordNote.MaximumSize = maximum;
    }

    private ConfVersion30FileCryptography? CurrentFile()
    {
        return _connectionsService.IsConnectionsFileLoaded
            ? _connectionsService.ConnectionTreeModel?.FileCryptography as ConfVersion30FileCryptography
            : null;
    }

    private bool Change(
        Func<ConfVersion30FileCryptography, ConfVersion30FileCryptography> change,
        string failureFormat)
    {
        try
        {
            ConnectionsSaveResult result = _connectionsService.ChangeKeySlots(change);
            if (result == ConnectionsSaveResult.Failed)
            {
                _showError(Language.strKeySlotsSaveFailed);
            }

            return result == ConnectionsSaveResult.Saved;
        }
        catch (Exception ex) when (ex is ArgumentException
                                       or InvalidOperationException
                                       or CryptographicException
                                       or CertificateNotFoundException
                                       or EncryptionException)
        {
            _showError(string.Format(CultureInfo.CurrentCulture, failureFormat, ex.Message));
            return false;
        }
        finally
        {
            RefreshSlots();
        }
    }

    private void AddFromPicker()
    {
        ConfVersion30FileCryptography? file = CurrentFile();
        if (file == null)
        {
            return;
        }

        using var picker = new CertificatePickerForm(_certificateSource, file.PasswordAvailable);
        if (picker.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        X509Certificate2? certificate = picker.Selected;
        if (certificate is null)
        {
            return;
        }

        AddCertificate(certificate, picker.WithPassword);
    }

    private void RemoveSelected()
    {
        int? index = SelectedIndex();
        if (index is null)
        {
            return;
        }

        if (MessageBox.Show(this, Language.strKeySlotsRemoveConfirm, Language.strKeySlotsTitle,
                            MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
        {
            return;
        }

        RemoveSlot(index.Value);
    }

    private void RefreshSlots()
    {
        ConfVersion30FileCryptography? file = CurrentFile();
        _list.Items.Clear();
        _intro.Text = file == null ? Language.strKeySlotsNoFile : Language.strKeySlotsIntro;
        if (file != null)
        {
            foreach (KeySlot slot in file.Slots)
            {
                var item = new ListViewItem(TypeName(slot.Type));
                item.SubItems.Add(slot.Certificate?.Subject ?? "");
                item.SubItems.Add(slot.Certificate?.Thumbprint ?? "");
                item.SubItems.Add(slot.Certificate?.NotAfter.ToString("d", CultureInfo.CurrentCulture) ?? "");
                _list.Items.Add(item);
            }
        }

        UpdateButtons();
    }

    private void UpdateButtons()
    {
        ConfVersion30FileCryptography? file = CurrentFile();
        _add.Enabled = file != null;
        _remove.Enabled = file != null && file.Slots.Count > 1 && SelectedIndex() != null;

        FilePasswordState state = StateOf(file);
        _password.Enabled = state != FilePasswordState.NoFile;
        _password.Text = state is FilePasswordState.Known or FilePasswordState.NotKnown
            ? Language.strKeySlotsChangePassword
            : Language.strKeySlotsSetPassword;
        _removePassword.Enabled = state == FilePasswordState.Known;
        _passwordNote.Text = state switch
        {
            FilePasswordState.NotKnown => Language.strKeySlotsPasswordNoteNotKnown,
            FilePasswordState.None when file is { IsOnlyObfuscated: true } =>
                Language.strKeySlotsPasswordNoteObfuscated,
            _ => ""
        };
        // An empty label would still take a line.
        _passwordNote.Visible = _passwordNote.Text.Length > 0;
    }

    /// <summary>The selected row, read from the items: a ListView without a window reports no selection.</summary>
    private int? SelectedIndex()
    {
        return _list.Items.Cast<ListViewItem>().FirstOrDefault(item => item.Selected)?.Index;
    }

    private static string TypeName(KeySlotType type)
    {
        return type switch
        {
            KeySlotType.Password => Language.strKeySlotTypePassword,
            KeySlotType.Obfuscated => Language.strKeySlotTypeObfuscated,
            KeySlotType.Certificate => Language.strKeySlotTypeCertificate,
            KeySlotType.CertificatePassword => Language.strKeySlotTypeCertificatePassword,
            _ => type.ToString()
        };
    }
}
