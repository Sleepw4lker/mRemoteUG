using mRemoteUG.App;
using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

using NUnit.Framework;
// Aliased rather than imported: the product assembly has a Resources class in namespace
// mRemoteUG, and a member of an enclosing namespace is found before a file-level using, so
// inside mRemoteUG.Tests the bare name Resources binds to that one instead of this one.
using Fixtures = mRemoteUG.Tests.Properties.Resources;

namespace mRemoteUG.Tests.App;

public class ImportTests
{
    [Test]
    public void ErrorHandlerCalledWhenUnsupportedFileExtensionFound()
    {
        using (FileTestHelpers.DisposableTempFile(out string file, ".blah"))
        {
            var conService = new ConnectionsService();
            var container = new ContainerInfo();
            bool exceptionOccurred = false;

            Import.HeadlessFileImport(new[] { file }, container, conService, s => exceptionOccurred = true);

            Assert.That(exceptionOccurred);
        }
    }

    [Test]
    public void AnErrorInOneFileDoNotPreventOtherFilesFromProcessing()
    {
        using (FileTestHelpers.DisposableTempFile(out string badFile, ".blah"))
        using (FileTestHelpers.DisposableTempFile(out string xmlFile, ".xml"))
        {
            File.AppendAllText(xmlFile, Fixtures.confCons_v2_9);
            var conService = new ConnectionsService();
            var container = new ContainerInfo();
            int exceptionCount = 0;

            Import.HeadlessFileImport(new[] { badFile, xmlFile }, container, conService, s => exceptionCount++);

            Assert.That(exceptionCount, Is.EqualTo(1));
            Assert.That(container.Children, Has.One.Items);
        }
    }

    /// <summary>
    /// A file another program holds open is reported as a failed import, and the log names the
    /// reason it could not be read rather than an unsupported old format.
    /// </summary>
    [Test]
    public void ALockedFileIsReportedAsAFailedImportWithTheRealCause()
    {
        using (FileTestHelpers.DisposableTempFile(out string xmlFile, ".xml"))
        {
            File.AppendAllText(xmlFile, Fixtures.confCons_v2_9);
            var conService = new ConnectionsService();
            var container = new ContainerInfo();
            var failedFiles = new List<string>();
            using var refusals = new RefusalRecorder();
            using var recorder = new MessageRecorder();

            using (new FileStream(xmlFile, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                // Read from the system rather than written here: the text is localized.
                string expectedCause = Assert.Throws<IOException>(() => File.ReadAllText(xmlFile))!.Message;

                Import.HeadlessFileImport(new[] { xmlFile }, container, conService, failedFiles.Add);

                Assert.Multiple(() =>
                {
                    Assert.That(failedFiles, Is.EqualTo(new[] { xmlFile }));
                    Assert.That(container.Children, Is.Empty);
                    Assert.That(refusals.Headings, Is.Empty);
                    Assert.That(recorder.Matching(MessageClass.ErrorMsg, expectedCause), Has.Count.EqualTo(1));
                });
            }
        }
    }

    /// <summary>
    /// Outside the PuTTY Profiles node the import goes where it always did: into the selected
    /// folder, into the folder of the selected connection, or into the root with nothing selected.
    /// </summary>
    [Test]
    public void AnImportGoesIntoTheSelectedFolderOrTheFolderOfTheSelectedConnection()
    {
        var connectionsRoot = new RootNodeInfo(RootNodeType.Connection);
        var folder = new ContainerInfo { Name = "folder" };
        var connection = new ConnectionInfo { Name = "connection" };
        folder.AddChild(connection);
        connectionsRoot.AddChild(folder);
        var model = new ConnectionTreeModel();
        model.AddRootNode(connectionsRoot);
        model.RootNodes.Add(new RootPuttySessionsNodeInfo());

        Assert.Multiple(() =>
        {
            Assert.That(Import.DestinationFor(folder, model), Is.SameAs(folder));
            Assert.That(Import.DestinationFor(connection, model), Is.SameAs(folder));
            Assert.That(Import.DestinationFor(null, model), Is.SameAs(connectionsRoot));
        });
    }

    /// <summary>
    /// File &gt; Import with a PuTTY profile or the PuTTY Profiles node selected imports into the
    /// connections file. It used to import into the PuTTY Profiles node, which the model does not
    /// listen to and the connections file does not contain: the tree did not update, nothing
    /// was saved, and the connections were gone after a restart.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public void AnImportWithAPuttyNodeSelectedLandsInTheConnectionsFileAndIsSaved(bool profileSelected)
    {
        using (FileTestHelpers.DisposableTempFile(out string xmlFile, ".xml"))
        {
            File.AppendAllText(xmlFile, Fixtures.confCons_v2_9);
            string connectionsFile = FileTestHelpers.NewTempFilePath(".xml");
            try
            {
                var connectionsRoot = new RootNodeInfo(RootNodeType.Connection) { PasswordString = "" };
                var puttyRoot = new RootPuttySessionsNodeInfo();
                var profile = new PuttySessionInfo { Name = "a profile" };
                puttyRoot.AddChild(profile);
                var model = new ConnectionTreeModel();
                model.AddRootNode(connectionsRoot);
                // As ConnectionsService.LoadConnections adds it: not through AddRootNode.
                model.RootNodes.Add(puttyRoot);
                var service = new ConnectionsService
                {
                    ConnectionTreeModel = model,
                    ConnectionFileName = connectionsFile,
                    IsConnectionsFileLoaded = true,
                };
                int modelChanges = 0;
                model.CollectionChanged += (sender, args) => modelChanges++;
                ConnectionInfo selected = profileSelected ? profile : puttyRoot;

                ContainerInfo destination = Import.DestinationFor(selected, model);
                Import.HeadlessFileImport(new[] { xmlFile }, destination, service);
                service.SaveConnections();
                // Read back rather than searched for: a new file is format 3.0, encrypted as a whole.
                ConnectionTreeModel? saved =
                    new XmlConnectionsDeserializer().Deserialize(File.ReadAllText(connectionsFile));

                Assert.Multiple(() =>
                {
                    Assert.That(destination, Is.SameAs(connectionsRoot));
                    // The importer puts each file's connections in a folder named after the file.
                    Assert.That(connectionsRoot.Children.Select(child => child.Name),
                                Is.EqualTo(new[] { Path.GetFileNameWithoutExtension(xmlFile) }));
                    Assert.That(puttyRoot.Children, Is.EqualTo(new[] { profile }));
                    Assert.That(modelChanges, Is.GreaterThan(0), "Autosave listens for this, and never heard it.");
                    Assert.That(saved?.GetRecursiveChildList().Select(node => node.Name), Does.Contain("Folder1"));
                });
            }
            finally
            {
                FileTestHelpers.DeleteDirectory(Path.GetDirectoryName(connectionsFile)!);
            }
        }
    }
}
