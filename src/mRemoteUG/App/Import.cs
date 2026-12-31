using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using mRemoteUG.Config.Import;
using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Messages;
using mRemoteUG.Tools;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

namespace mRemoteUG.App;

public static class Import
{
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    public static void ImportFromFile(ContainerInfo importDestinationContainer)
    {
        try
        {
            using (var openFileDialog = new OpenFileDialog())
            {
                openFileDialog.CheckFileExists = true;
                openFileDialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
                openFileDialog.Multiselect = true;

                var fileTypes = new List<string>();
                fileTypes.AddRange(new[] { Language.strFiltermRemoteXML, "*.xml" });
                fileTypes.AddRange(new[] { Language.strFilterAll, "*.*" });

                openFileDialog.Filter = string.Join("|", fileTypes.ToArray());

                if (openFileDialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                HeadlessFileImport(
                    openFileDialog.FileNames,
                    importDestinationContainer,
                    Runtime.ConnectionsService,
                    fileName => MessageBox.Show(
                        string.Format(CultureInfo.CurrentCulture, Language.strImportFileFailedContent, fileName),
                        Language.strImportFileFailedMainInstruction,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Exclamation,
                        MessageBoxDefaultButton.Button1));
            }
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("Unable to import file.", ex, MessageBoxKind.UserAction);
        }
    }

    /// <summary>
    /// The folder File &gt; Import puts the imported connections in: the selected folder, or the
    /// folder the selected connection is in, or the connections root when nothing is selected.
    /// A PuTTY profile or the PuTTY Profiles node counts as nothing selected: that node is rebuilt
    /// from the registry, the model does not listen to it and the connections file does not
    /// contain it, so connections imported into it were never saved.
    /// </summary>
    public static ContainerInfo DestinationFor(ConnectionInfo? selectedNode, ConnectionTreeModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (selectedNode is null || IsInPuttyProfiles(selectedNode))
        {
            return model.RootNodes.First();
        }

        // Every node in the tree is either a container or sits in one, so this is not expected.
        return selectedNode as ContainerInfo
            ?? selectedNode.Parent
            ?? throw new InvalidOperationException("The selected node has no folder to import into.");
    }

    private static bool IsInPuttyProfiles(ConnectionInfo node)
    {
        for (ConnectionInfo? current = node; current != null; current = current.Parent)
        {
            if (current is RootPuttySessionsNodeInfo or PuttySessionInfo)
            {
                return true;
            }
        }

        return false;
    }

    public static void HeadlessFileImport(
        IEnumerable<string> filePaths,
        ContainerInfo importDestinationContainer,
        ConnectionsService connectionsService,
        Action<string>? exceptionAction = null)
    {
        // Held while the import's own dialogs are up, so that no box opens on top of one
        using (Runtime.MessageCollector.HoldMessageBoxes())
        using (connectionsService.BatchedSavingContext())
        {
            foreach (string fileName in filePaths)
            {
                try
                {
                    MRemoteNGXmlImporter importer = BuildConnectionImporterFromFileExtension(fileName);
                    importer.Import(fileName, importDestinationContainer);
                }
                catch (Exception ex)
                {
                    exceptionAction?.Invoke(fileName);
                    Runtime.MessageCollector.AddExceptionMessage(
                        $"Error occurred while importing file '{fileName}'.",
                        ex);
                }
            }
        }
    }

    private static MRemoteNGXmlImporter BuildConnectionImporterFromFileExtension(string fileName)
    {
        string extension = Path.GetExtension(fileName) ?? "";
        switch (extension.ToLowerInvariant())
        {
            case ".xml":
                return new MRemoteNGXmlImporter(
                    fileName => MiscTools.PasswordDialog(fileName, false));
            default:
                throw new InvalidDataException("Unrecognized file format.");
        }
    }
}
