using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using mRemoteUG.App.Info;
using mRemoteUG.Config.Connections;
using mRemoteUG.Config.DataProviders;
using mRemoteUG.Config.Serializers;
using mRemoteUG.Config.Serializers.Csv;
using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Tools;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.TaskDialog;


namespace mRemoteUG.App;

public static class Export
{
    /// <summary>
    /// Tells the user that an export could not be written: the heading names the file, the
    /// explanation is the reason. Replaced by tests: the real dialog is modal and owned by the
    /// main form.
    /// </summary>
    internal static Action<string, string> ShowExportFailed = (heading, explanation) =>
        CTaskDialog.ShowTaskDialogBox(
            FrmMain.Default,
            GeneralAppInfo.ProductName,
            heading,
            explanation,
            "",
            "",
            "",
            "",
            "",
            ETaskDialogButtons.Ok,
            ESysIcons.Error,
            ESysIcons.Error);

    /// <summary>
    /// Asks whether to write an export that opens with less than the open file needs, with the
    /// export file's name and how it is weaker; true goes ahead (ADR-0057). Replaced by tests: the
    /// real dialog is modal and owned by the main form.
    /// </summary>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal static Func<string, ExportWeakness, bool> ConfirmWeakerExport = (fileName, weakness) =>
        CTaskDialog.MessageBox(
            FrmMain.Default,
            GeneralAppInfo.ProductName,
            weakness == ExportWeakness.ReadableByAnyone
                ? Language.strExportWeakerThanFileMainInstruction
                : Language.strExportOpensWithLessMainInstruction,
            string.Format(
                CultureInfo.CurrentCulture,
                weakness == ExportWeakness.ReadableByAnyone
                    ? Language.strExportWeakerThanFileContent
                    : Language.strExportOpensWithLessContent,
                fileName),
            "",
            "",
            "",
            ETaskDialogButtons.OkCancel,
            ESysIcons.Warning,
            ESysIcons.Warning) == DialogResult.OK;

    /// <summary>
    /// Asks what to export and where, then writes the export.
    /// </summary>
    /// <returns>
    /// Whether the export file was written: false when the user cancelled or the export failed.
    /// A failure has already been logged, and a failed write shown to the user.
    /// </returns>
    public static bool ExportToFile(ConnectionInfo? selectedNode, ConnectionTreeModel? connectionTreeModel)
    {
        try
        {
            using (var exportForm = new ExportForm())
            {
                PrefillFrom(exportForm, selectedNode);

                if (exportForm.ShowDialog(FrmMain.Default) != DialogResult.OK)
                {
                    return false;
                }

                (ConnectionInfo exportTarget, SaveFilter saveFilter) = ExportRequest(exportForm, connectionTreeModel);

                // The export dialog has confirmed any overwrite; the startup file that could not be
                // read is refused all the same (#463), in SaveExportFile.
                return SaveExportFile(
                    exportForm.FileName,
                    exportForm.SaveFormat,
                    saveFilter,
                    exportTarget,
                    connectionTreeModel?.FileCryptography,
                    Runtime.ConnectionsService);
            }

        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage("App.Export.ExportToFile() failed.", ex);
            return false;
        }
    }

    /// <summary>
    /// Offers the tree selection in the Export dialog: a folder as the folder, a connection as the
    /// connection and its parent folder as the folder.
    /// </summary>
    internal static void PrefillFrom(ExportForm exportForm, ConnectionInfo? selectedNode)
    {
        if (selectedNode is ContainerInfo folder && folder.GetTreeNodeType() == TreeNodeType.Container)
        {
            exportForm.SelectedFolder = folder;
        }
        else if (selectedNode?.GetTreeNodeType() == TreeNodeType.Connection)
        {
            // A connection without a parent offers no folder to export, rather than
            // failing the export before the dialog opens.
            if (selectedNode.Parent?.GetTreeNodeType() == TreeNodeType.Container)
            {
                exportForm.SelectedFolder = selectedNode.Parent;
            }

            exportForm.SelectedConnection = selectedNode;
        }
    }

    /// <summary>
    /// What the user chose in the confirmed Export dialog: the part of the tree to export, and
    /// what of it is written.
    /// </summary>
    internal static (ConnectionInfo Target, SaveFilter Filter) ExportRequest(
        ExportForm exportForm,
        ConnectionTreeModel? connectionTreeModel)
    {
        // Each throw replaces a NullReferenceException at the same point, and ExportToFile's
        // catch logs it the same way. The form enables each "selected" option only while
        // its node is set; the model is null only before a connection file has loaded.
        ConnectionInfo exportTarget;
        switch (exportForm.Scope)
        {
            case ExportForm.ExportScope.SelectedFolder:
                exportTarget = exportForm.SelectedFolder
                    ?? throw new InvalidOperationException("Export scope is a folder, but none is selected.");
                break;
            case ExportForm.ExportScope.SelectedConnection:
                exportTarget = exportForm.SelectedConnection
                    ?? throw new InvalidOperationException(
                        "Export scope is a connection, but none is selected.");
                break;
            default:
                exportTarget = (connectionTreeModel
                        ?? throw new InvalidOperationException("No connection file is loaded."))
                    .RootNodes.First(node => node is RootNodeInfo);
                break;
        }

        var saveFilter = SaveFilter.ForExport();
        saveFilter.SaveUsername = exportForm.IncludeUsername;
        saveFilter.SavePassword = exportForm.IncludePassword;
        saveFilter.SaveDomain = exportForm.IncludeDomain;
        saveFilter.SaveInheritance = exportForm.IncludeInheritance;

        return (exportTarget, saveFilter);
    }

    /// <summary>
    /// Writes the export, and returns whether the file was written. A failure - a target another
    /// program holds open or the user may not write to, a full disk, a name Windows refuses - is
    /// logged and shown to the user with its reason (#211), so the Export dialog no longer closes
    /// as if the file had been written.
    /// </summary>
    /// <remarks>
    /// An XML export that opens with less than the open file needs, readable by anyone or opening
    /// with the password alone where the file also needs a certificate, is written only
    /// when the user confirms it (<see cref="ConfirmWeakerExport"/>, ADR-0057); declined, nothing
    /// is written and false is returned, with nothing shown as a failure.
    /// </remarks>
    /// <param name="fileName">The export file.</param>
    /// <param name="saveFormat">The format.</param>
    /// <param name="saveFilter">What is written.</param>
    /// <param name="exportTarget">The part of the tree that is exported.</param>
    /// <param name="openFile">The open file's cryptography, or null when no file has been read.</param>
    /// <param name="connectionsService">
    /// The service whose unreadable startup file, if any, may not be written (#463): an export to
    /// it is refused like a save, under any spelling of its path. Null is
    /// <see cref="Runtime.ConnectionsService"/>; a test passes its own.
    /// </param>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal static bool SaveExportFile(
        string fileName,
        SaveFormat saveFormat,
        SaveFilter saveFilter,
        ConnectionInfo exportTarget,
        IConnectionsFileCryptography? openFile,
        ConnectionsService? connectionsService = null)
    {
        // First, before anything is asked or serialized: the refusal is shown and logged by the
        // service, and is not an export failure.
        if ((connectionsService ?? Runtime.ConnectionsService).RefusesToWrite(fileName, "Export"))
        {
            return false;
        }

        try
        {
            ISerializer<ConnectionInfo, string> serializer;
            switch (saveFormat)
            {
                case SaveFormat.mRXML:
                case SaveFormat.mRXML29:
                    var rootNode = exportTarget.GetRootParent() as RootNodeInfo;
                    IConnectionsFileCryptography fileCryptography =
                        CreateXmlExportCryptography(rootNode, saveFormat, openFile);
                    ExportWeakness weakness = WeaknessAgainstTheOpenFile(fileCryptography, rootNode, openFile);
                    if (weakness != ExportWeakness.None)
                    {
                        bool confirmed = ConfirmWeakerExport(fileName, weakness);
                        Runtime.MessageCollector.AddMessage(
                            MessageClass.InformationMsg,
                            (weakness == ExportWeakness.ReadableByAnyone
                                ? "XML export only obfuscated although the open file is protected: "
                                : "XML export opens without a certificate the open file needs: ") +
                            $"{(confirmed ? "confirmed" : "declined, nothing written")}.");
                        if (!confirmed)
                        {
                            return false;
                        }
                    }

                    serializer = new XmlConnectionsSerializer(
                        fileCryptography, new XmlConnectionNodeSerializer(fileCryptography, saveFilter));
                    break;
                case SaveFormat.mRCSV:
                    serializer = new CsvConnectionsSerializerMremotengFormat(saveFilter);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(saveFormat), saveFormat, null);
            }
            string serializedData = serializer.Serialize(exportTarget);
            var fileDataProvider = new FileDataProvider(fileName);
            fileDataProvider.Save(serializedData);
            return true;
        }
        catch (Exception ex)
        {
            string heading = string.Format(
                CultureInfo.CurrentCulture,
                Language.strExportFileCouldNotBeWritten,
                fileName);
            Runtime.MessageCollector.AddExceptionMessage(heading, ex);
            ShowExportFailed(heading, MiscTools.GetExceptionMessageRecursive(ex));
            return false;
        }
    }

    /// <summary>
    /// The XML serializer for exporting <paramref name="exportTarget"/> under the password of the
    /// file it belongs to.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><see cref="SaveFormat.mRXML"/> is format 3.0: a new file key, of the export's own, in a
    /// password slot at the 3.0 strength setting when the root has a password and a save of the open
    /// file would write one (#415), and in a slot for each certificate slot of the open 3.0 file
    /// that can be wrapped again without a secret the program does not have (ADR-0057); an
    /// obfuscated slot when there is none of these. It is
    /// encrypted as a whole or per value as the 3.0 setting says.</item>
    /// <item><see cref="SaveFormat.mRXML29"/>, "2.9 compatible", is what a 2.9-only build reads, and
    /// the way back for an existing 3.0 file (ADR-0051): the passwords and the Protected marker at
    /// the 2.9 iteration count, never encrypted as a whole, whatever the 2.9 setting says. It has
    /// no key slots. It goes with the rest of the 2.9 writer (#328).</item>
    /// </list>
    /// </remarks>
    /// <param name="exportTarget">The part of the tree that is exported.</param>
    /// <param name="saveFilter">What is written.</param>
    /// <param name="saveFormat">The XML format.</param>
    /// <param name="openFile">The open file's cryptography, or null when no file has been read.</param>
    internal static XmlConnectionsSerializer CreateXmlExportSerializer(
        ConnectionInfo exportTarget,
        SaveFilter saveFilter,
        SaveFormat saveFormat,
        IConnectionsFileCryptography? openFile)
    {
        IConnectionsFileCryptography fileCryptography = CreateXmlExportCryptography(
            exportTarget.GetRootParent() as RootNodeInfo, saveFormat, openFile);
        var connectionNodeSerializer = new XmlConnectionNodeSerializer(fileCryptography, saveFilter);
        return new XmlConnectionsSerializer(fileCryptography, connectionNodeSerializer);
    }

    private static IConnectionsFileCryptography CreateXmlExportCryptography(
        RootNodeInfo? rootNode,
        SaveFormat saveFormat,
        IConnectionsFileCryptography? openFile)
    {
        return saveFormat switch
        {
            SaveFormat.mRXML => ConnectionsFileSaveCryptography.ForExport(
                openFile,
                rootNode ?? new RootNodeInfo(RootNodeType.Connection),
                ConnectionsFileSaveSettings.FromSettings()),
            SaveFormat.mRXML29 => Export29Cryptography(rootNode),
            _ => throw new ArgumentOutOfRangeException(nameof(saveFormat), saveFormat, "Not an XML format."),
        };
    }

    /// <summary>
    /// Whether the export opens with less than the open file needs (ADR-0057): whether one of its
    /// ways in needs less than every way into the open file. A way in is a key slot, needing the
    /// password, a certificate, both or nothing; a 2.9 export has one, the root's password, or
    /// nothing without one, since 2.9 writes that under the public default key.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The open file's ways in are its slots as read, and those a save would now write
    /// (<see cref="ConfVersion30FileCryptography.WaysIn"/>), so a password the user has set since
    /// opening a certificate-only file counts as a way in.
    /// </para>
    /// <para>
    /// Only a 3.0 open file is compared: its slots say how it is protected. A 2.9 file's protection
    /// is the root's password, which a 2.9 or 3.0 export takes as it is.
    /// </para>
    /// </remarks>
    private static ExportWeakness WeaknessAgainstTheOpenFile(
        IConnectionsFileCryptography export,
        RootNodeInfo? rootNode,
        IConnectionsFileCryptography? openFile)
    {
        if (openFile is not ConfVersion30FileCryptography open30)
        {
            return ExportWeakness.None;
        }

        string? password = rootNode?.Password == true ? rootNode.PasswordString : null;
        IReadOnlyList<KeySlotNeeds> fileWays = open30.WaysIn(password);
        IEnumerable<KeySlotNeeds> exportWays = export is ConfVersion30FileCryptography export30
            ? export30.Slots.Select(KeySlotNeeds.Of)
            : [password != null ? KeySlotNeeds.PasswordAlone : KeySlotNeeds.Nothing];
        var weaker = exportWays
            .Where(exportWay => !fileWays.Any(fileWay => fileWay.IsMetBy(exportWay)))
            .ToList();
        if (weaker.Count == 0)
        {
            return ExportWeakness.None;
        }

        return weaker.Contains(KeySlotNeeds.Nothing)
            ? ExportWeakness.ReadableByAnyone
            : ExportWeakness.OpensWithLess;
    }

    private static ConfVersion29FileCryptography Export29Cryptography(RootNodeInfo? rootNode)
    {
        var profile = EncryptionProfile.ForConfVersion29(
            Settings.Default.EncryptionKeyDerivationIterations,
            EncryptionScope.PerValue);
        return new ConfVersion29FileCryptography(
            profile,
            rootNode?.PasswordString ?? new RootNodeInfo(RootNodeType.Connection).PasswordString);
    }
}
