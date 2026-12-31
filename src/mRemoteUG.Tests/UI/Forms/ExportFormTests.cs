using mRemoteUG.Config.Connections;
using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.UI.Forms;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Forms;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class ExportFormTests
{
    [Test]
    public void TheExportDialogStartsWithPasswordsLeftOut()
    {
        using var form = new ExportForm();

        Assert.Multiple(() =>
        {
            Assert.That(form.IncludePassword, Is.False);
            Assert.That(form.IncludeUsername, Is.True);
            Assert.That(form.IncludeDomain, Is.True);
            Assert.That(form.IncludeInheritance, Is.True);
        });
    }

    /// <summary>Exporting a folder or a connection is offered only once there is one to export.</summary>
    [Test]
    public void TheSelectedFolderAndConnectionAreOfferedOnlyOnceSet()
    {
        using var form = new ExportForm();
        bool folderBefore = Control<RadioButton>(form, "rdoExportSelectedFolder").Enabled;
        bool connectionBefore = Control<RadioButton>(form, "rdoExportSelectedConnection").Enabled;

        form.SelectedFolder = new ContainerInfo { Name = "A folder" };
        form.SelectedConnection = new ConnectionInfo { Name = "A connection" };

        Assert.Multiple(() =>
        {
            Assert.That(folderBefore, Is.False);
            Assert.That(connectionBefore, Is.False);
            Assert.That(Control<RadioButton>(form, "rdoExportSelectedFolder").Enabled, Is.True);
            Assert.That(Control<RadioButton>(form, "rdoExportSelectedConnection").Enabled, Is.True);
        });
    }

    /// <summary>OK needs a file name to export to.</summary>
    [Test]
    public void OkIsOfferedOnlyWithAFileName()
    {
        using var form = new ExportForm();
        Control fileName = Control<Control>(form, "txtFileName");
        Button ok = Control<Button>(form, "btnOK");
        bool atFirst = ok.Enabled;

        fileName.Text = "export.xml";
        bool withName = ok.Enabled;
        fileName.Text = "";

        Assert.Multiple(() =>
        {
            Assert.That(atFirst, Is.False);
            Assert.That(withName, Is.True);
            Assert.That(ok.Enabled, Is.False);
        });
    }

    /// <summary>
    /// The format list starts on the 3.0 XML format, and each entry exports in the format it names:
    /// a CSV export must not write XML.
    /// </summary>
    [Test]
    public void EachFormatInTheListExportsInThatFormat()
    {
        using var form = new ExportForm();
        form.Show();
        ComboBox formats = Control<ComboBox>(form, "cboFileFormat");
        SaveFormat atFirst = form.SaveFormat;
        string firstText = formats.Text;

        var chosen = new List<(string, SaveFormat)>();
        for (int index = 0; index < formats.Items.Count; index++)
        {
            formats.SelectedIndex = index;
            chosen.Add((formats.Text, form.SaveFormat));
        }

        Assert.Multiple(() =>
        {
            Assert.That(atFirst, Is.EqualTo(SaveFormat.mRXML));
            Assert.That(firstText, Is.EqualTo(Language.strMremoteUgXml));
            Assert.That(chosen, Is.EqualTo(new[]
            {
                (Language.strMremoteUgXml, SaveFormat.mRXML),
                (Language.strMremoteUgXml29, SaveFormat.mRXML29),
                (Language.strMremoteUgCsv, SaveFormat.mRCSV)
            }));
        });
    }

    private static T Control<T>(Form form, string name)
        where T : Control
    {
        Control[] matches = form.Controls.Find(name, true);
        Assert.That(matches, Is.Not.Empty, $"No control named '{name}' on {nameof(ExportForm)}.");
        return (T)matches[0];
    }

    /// <summary>
    /// Only a CSV export with passwords writes them in plain text; the XML export encrypts them.
    /// </summary>
    [TestCase(SaveFormat.mRCSV, true, ExpectedResult = true)]
    [TestCase(SaveFormat.mRCSV, false, ExpectedResult = false)]
    [TestCase(SaveFormat.mRXML, true, ExpectedResult = false)]
    [TestCase(SaveFormat.mRXML, false, ExpectedResult = false)]
    public bool APlainTextPasswordWarningIsNeededOnlyForACsvExportWithPasswords(
        SaveFormat format,
        bool includePassword)
    {
        return ExportForm.NeedsPlainTextPasswordWarning(format, includePassword);
    }
}
