using System.Globalization;
using System.Security.Cryptography.X509Certificates;

using mRemoteUG.Security;

namespace mRemoteUG.UI.Forms;

/// <summary>
/// Chooses the certificate for a new certificate slot (ADR-0056): the certificates with a private
/// key that <see cref="CertificateKeySlots.MethodFor"/> accepts, and whether the slot needs the
/// file password as well.
/// </summary>
/// <remarks>
/// Laid out in code, with no designer file: a table that sizes itself from the font. It has no
/// parameterless constructor on purpose: that would list the real certificate store, and every
/// form with one is constructed by the tests and the self-test.
/// </remarks>
public sealed class CertificatePickerForm : Form
{
    private readonly List<X509Certificate2> _certificates;
    private readonly ListView _list;
    private readonly CheckBox _withPassword;
    private readonly Button _ok;

    /// <param name="source">Where the certificates come from.</param>
    /// <param name="passwordAvailable">
    /// Whether a certificate+password slot can be made: the file has a password, and it is known.
    /// </param>
    internal CertificatePickerForm(ICertificateSource source, bool passwordAvailable)
    {
        ArgumentNullException.ThrowIfNull(source);

        _certificates = Suitable(source);
        Text = Language.strCertificatePickerTitle;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        // The designer's pattern, so the 96-DPI sizes below scale with the font (ADR-0010).
        SuspendLayout();
        AutoScaleDimensions = new SizeF(6F, 13F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(640, 360);
        MinimumSize = new Size(480, 300);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(8)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var intro = new Label
        {
            Name = "labelIntro",
            AutoSize = true,
            Dock = DockStyle.Fill,
            Text = _certificates.Count == 0 ? Language.strCertificatePickerNone : Language.strCertificatePickerIntro
        };
        _list = new ListView
        {
            Name = "listCertificates",
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false
        };
        _list.Columns.Add(Language.strKeySlotsColumnCertificate, LogicalToDeviceUnits(200));
        _list.Columns.Add(Language.strCertificatePickerColumnIssuer, LogicalToDeviceUnits(160));
        _list.Columns.Add(Language.strKeySlotsColumnExpires, LogicalToDeviceUnits(90));
        _list.Columns.Add(Language.strCertificatePickerColumnKey, LogicalToDeviceUnits(110));
        foreach (X509Certificate2 certificate in _certificates)
        {
            // Not null: Suitable keeps only certificates with a method.
            CertificateKeyMethod method = CertificateKeySlots.MethodFor(certificate)!.Value;
            var item = new ListViewItem(certificate.GetNameInfo(X509NameType.SimpleName, false));
            item.SubItems.Add(certificate.GetNameInfo(X509NameType.SimpleName, true));
            item.SubItems.Add(certificate.NotAfter.ToString("d", CultureInfo.CurrentCulture));
            item.SubItems.Add(CertificateKeyMethods.IsRsa(method) ? "RSA" : CertificateKeyMethods.NameOf(method));
            item.ToolTipText = $"{certificate.Subject}\n{certificate.Thumbprint}";
            _list.Items.Add(item);
        }

        _list.ShowItemToolTips = true;
        _withPassword = new CheckBox
        {
            Name = "chkWithPassword",
            AutoSize = true,
            Text = Language.strCertificatePickerWithPassword,
            Enabled = passwordAvailable,
            Checked = passwordAvailable
        };
        _ok = new Button
        {
            Name = "buttonOk",
            Text = Language.strButtonOK,
            DialogResult = DialogResult.OK,
            AutoSize = true
        };
        var cancel = new Button
        {
            Name = "buttonCancel",
            Text = Language.strButtonCancel,
            DialogResult = DialogResult.Cancel,
            AutoSize = true
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_ok);

        layout.Controls.Add(intro, 0, 0);
        layout.Controls.Add(_list, 0, 1);
        layout.Controls.Add(_withPassword, 0, 2);
        layout.Controls.Add(buttons, 0, 3);
        Controls.Add(layout);
        ResumeLayout(false);
        PerformLayout();
        AcceptButton = _ok;
        CancelButton = cancel;

        _list.SelectedIndexChanged += (_, _) => UpdateOk();
        _list.DoubleClick += (_, _) =>
        {
            if (_ok.Enabled)
            {
                DialogResult = DialogResult.OK;
            }
        };
        UpdateOk();
    }

    /// <summary>The chosen certificate, or null; it stays this dialog's to dispose.</summary>
    internal X509Certificate2? Selected =>
        SelectedIndex() is { } index ? _certificates[index] : null;

    /// <summary>Whether the slot needs the file password as well.</summary>
    internal bool WithPassword => _withPassword.Checked;

    /// <summary>The subjects listed, in order.</summary>
    internal IReadOnlyList<string> ListedSubjects => _certificates.Select(certificate => certificate.Subject).ToList();

    /// <summary>Selects the certificate at <paramref name="index"/>, for a test.</summary>
    internal void Select(int index)
    {
        _list.Items[index].Selected = true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (X509Certificate2 certificate in _certificates)
            {
                certificate.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private void UpdateOk()
    {
        _ok.Enabled = SelectedIndex() != null;
    }

    /// <summary>The selected row, read from the items: a ListView without a window reports no selection.</summary>
    private int? SelectedIndex()
    {
        return _list.Items.Cast<ListViewItem>().FirstOrDefault(item => item.Selected)?.Index;
    }

    private static List<X509Certificate2> Suitable(ICertificateSource source)
    {
        var suitable = new List<X509Certificate2>();
        foreach (X509Certificate2 certificate in source.Certificates())
        {
            if (CertificateKeySlots.MethodFor(certificate) != null)
            {
                suitable.Add(certificate);
            }
            else
            {
                certificate.Dispose();
            }
        }

        return suitable.OrderBy(certificate => certificate.Subject, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
