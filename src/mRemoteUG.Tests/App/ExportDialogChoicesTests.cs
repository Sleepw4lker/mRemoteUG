using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.Config.Connections;
using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Security;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Forms;

using NUnit.Framework;

namespace mRemoteUG.Tests.App;

/// <summary>
/// What the Export dialog's choices make of an export: which part of the tree is written, and
/// whether user names, passwords, domains and inheritance go with it. A swapped mapping would
/// write passwords the user left unticked.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes the controls after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ExportDialogChoicesTests
{
    private const string Password = "s3cret-pw";

    private RootNodeInfo _root = null!;
    private ContainerInfo _folder = null!;
    private ConnectionInfo _inFolder = null!;
    private ConnectionInfo _underRoot = null!;
    private ConnectionTreeModel _model = null!;
    private ExportForm _form = null!;

    [SetUp]
    public void SetUp()
    {
        _root = new RootNodeInfo(RootNodeType.Connection);
        _folder = new ContainerInfo { Name = "folder" };
        _inFolder = new ConnectionInfo { Name = "in folder", Hostname = "in-folder.example", Password = Password };
        _underRoot = new ConnectionInfo { Name = "under root", Hostname = "under-root.example" };
        _inFolder.Inheritance.TurnOffInheritanceCompletely();
        _root.AddChild(_folder);
        _root.AddChild(_underRoot);
        _folder.AddChild(_inFolder);
        _model = new ConnectionTreeModel();
        _model.AddRootNode(_root);
        _form = new ExportForm();
    }

    [TearDown]
    public void TearDown()
    {
        _form.Dispose();
    }

    [Test]
    public void TheDefaultsExportEverythingWithoutPasswords()
    {
        (ConnectionInfo target, SaveFilter filter) = Export.ExportRequest(_form, _model);

        Assert.Multiple(() =>
        {
            Assert.That(target, Is.SameAs(_root));
            Assert.That(filter.SavePassword, Is.False);
            Assert.That(filter.SaveUsername, Is.True);
            Assert.That(filter.SaveDomain, Is.True);
            Assert.That(filter.SaveInheritance, Is.True);
        });
    }

    /// <summary>
    /// Toggling one box changes its own flag and no other.
    /// </summary>
    [TestCase("chkUsername")]
    [TestCase("chkPassword")]
    [TestCase("chkDomain")]
    [TestCase("chkInheritance")]
    public void EachBoxDecidesItsOwnPartOfTheExport(string checkBox)
    {
        SaveFilter before = Export.ExportRequest(_form, _model).Filter;
        CheckBox box = Find<CheckBox>(checkBox);

        box.Checked = !box.Checked;
        SaveFilter after = Export.ExportRequest(_form, _model).Filter;

        Assert.Multiple(() =>
        {
            Assert.That(after.SaveUsername != before.SaveUsername, Is.EqualTo(checkBox == "chkUsername"), "user name");
            Assert.That(after.SavePassword != before.SavePassword, Is.EqualTo(checkBox == "chkPassword"), "password");
            Assert.That(after.SaveDomain != before.SaveDomain, Is.EqualTo(checkBox == "chkDomain"), "domain");
            Assert.That(after.SaveInheritance != before.SaveInheritance, Is.EqualTo(checkBox == "chkInheritance"),
                        "inheritance");
        });
    }

    [Test]
    public void TheSelectedConnectionScopeExportsTheConnection()
    {
        Export.PrefillFrom(_form, _inFolder);

        Find<RadioButton>("rdoExportSelectedConnection").Checked = true;

        Assert.That(Export.ExportRequest(_form, _model).Target, Is.SameAs(_inFolder));
    }

    [Test]
    public void TheSelectedFolderScopeExportsTheFolder()
    {
        Export.PrefillFrom(_form, _inFolder);

        Find<RadioButton>("rdoExportSelectedFolder").Checked = true;

        Assert.That(Export.ExportRequest(_form, _model).Target, Is.SameAs(_folder));
    }

    [Test]
    public void ExportingEverythingWithoutAConnectionFileIsRefused()
    {
        Assert.Throws<InvalidOperationException>(() => Export.ExportRequest(_form, null));
    }

    /// <summary>
    /// A selected connection is offered as the connection, and its folder as the folder.
    /// </summary>
    [Test]
    public void AConnectionInAFolderOffersBoth()
    {
        Export.PrefillFrom(_form, _inFolder);

        Assert.Multiple(() =>
        {
            Assert.That(_form.SelectedConnection, Is.SameAs(_inFolder));
            Assert.That(_form.SelectedFolder, Is.SameAs(_folder));
        });
    }

    /// <summary>
    /// A connection directly under the root has no folder to offer: the root is not one.
    /// </summary>
    [Test]
    public void AConnectionUnderTheRootOffersNoFolder()
    {
        Export.PrefillFrom(_form, _underRoot);

        Assert.Multiple(() =>
        {
            Assert.That(_form.SelectedConnection, Is.SameAs(_underRoot));
            Assert.That(_form.SelectedFolder, Is.Null);
        });
    }

    [Test]
    public void AFolderOffersOnlyTheFolder()
    {
        Export.PrefillFrom(_form, _folder);

        Assert.Multiple(() =>
        {
            Assert.That(_form.SelectedFolder, Is.SameAs(_folder));
            Assert.That(_form.SelectedConnection, Is.Null);
        });
    }

    [Test]
    public void TheRootOffersNeitherFolderNorConnection()
    {
        Export.PrefillFrom(_form, _root);

        Assert.Multiple(() =>
        {
            Assert.That(_form.SelectedFolder, Is.Null);
            Assert.That(_form.SelectedConnection, Is.Null);
        });
    }

    /// <summary>
    /// From the dialog's choices to the file: the password is written only when its box is
    /// ticked. CSV is checked because it writes a password as it is, so its absence means
    /// something.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void ThePasswordIsWrittenOnlyWhenItsBoxIsTicked(bool ticked)
    {
        string file = FileTestHelpers.NewTempFilePath(".csv");
        try
        {
            Find<CheckBox>("chkPassword").Checked = ticked;
            (ConnectionInfo target, SaveFilter filter) = Export.ExportRequest(_form, _model);

            bool written = Export.SaveExportFile(file, SaveFormat.mRCSV, filter, target, null);

            string export = File.ReadAllText(file);
            Assert.Multiple(() =>
            {
                Assert.That(written, Is.True);
                Assert.That(export, Does.Contain("in-folder.example"));
                Assert.That(export.Contains(Password, StringComparison.Ordinal), Is.EqualTo(ticked));
            });
        }
        finally
        {
            FileTestHelpers.DeleteDirectory(Path.GetDirectoryName(file)!);
        }
    }

    private T Find<T>(string name) where T : Control
    {
        return _form.Controls.Find(name, true).OfType<T>().Single();
    }
}
