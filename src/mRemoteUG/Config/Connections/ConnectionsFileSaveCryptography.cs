using mRemoteUG.App;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Tree.Root;

namespace mRemoteUG.Config.Connections;

/// <summary>Which format and key a save of the connections file writes with (ADR-0051, "Migration").</summary>
internal static class ConnectionsFileSaveCryptography
{
    /// <summary>
    /// The file whose dropped certificate+password slots were shown last. While its saves fail it
    /// stays the open file, and every autosave drops them again. Weak: it holds the file's keys.
    /// </summary>
    private static WeakReference<ConfVersion30FileCryptography>? s_droppedSlotsShownFor;

    /// <remarks>
    /// <list type="bullet">
    /// <item>A file read as 3.0 stays 3.0, with the key it was read with while the password is
    /// unchanged (<see cref="ConfVersion30FileCryptography.ForSave"/>). It is never saved as 2.9.</item>
    /// <item>A file read as 2.9 stays 2.9, with the 2.9 settings as before, until the user upgrades
    /// it (<see cref="ConnectionsFileUpgrade"/>), which replaces its cryptography with a 3.0 one.</item>
    /// <item>A new file, one neither read nor saved yet, follows the format setting. Only "2.9"
    /// there is 2.9; anything else is the default, 3.0, so a hand-edited value cannot weaken a new
    /// file. "2.9 compatible" therefore never applies to an existing file.</item>
    /// </list>
    /// </remarks>
    /// <param name="current">The cryptography the file was read or last saved with, or null for a new file.</param>
    /// <param name="root">The root, which holds the file password.</param>
    /// <param name="settings">The settings.</param>
    public static IConnectionsFileCryptography Choose(
        IConnectionsFileCryptography? current,
        RootNodeInfo root,
        ConnectionsFileSaveSettings settings)
    {
        ArgumentNullException.ThrowIfNull(root);

        ArgumentNullException.ThrowIfNull(settings);

        string? password = root.Password ? root.PasswordString : null;
        int iterations30 = ConfVersion30Iterations.ForWriting(settings.Iterations30);
        EncryptionScope scope30 = settings.PerValue30 ? EncryptionScope.PerValue : EncryptionScope.FullFile;

        if (current is ConfVersion30FileCryptography read30)
        {
            ConfVersion30FileCryptography chosen = read30.ForSave(password, iterations30, scope30);
            if (CertificatePasswordSlots(chosen) < CertificatePasswordSlots(read30))
            {
                // A removed password takes the certificate+password slots with it (ADR-0056).
                bool shownBefore = s_droppedSlotsShownFor?.TryGetTarget(out ConfVersion30FileCryptography? last) == true
                                   && ReferenceEquals(last, read30);
                s_droppedSlotsShownFor = new WeakReference<ConfVersion30FileCryptography>(read30);
                Runtime.MessageCollector.AddMessage(
                    new Messages.Message(
                        MessageClass.WarningMsg,
                        Language.strConnectionFileCertificatePasswordSlotsDropped)
                    {
                        BoxKind = shownBefore ? MessageBoxKind.None : MessageBoxKind.UserAction,
                    });
            }

            return chosen;
        }

        if (current == null && settings.Format != EncryptionProfile.ConfVersion29)
        {
            return ConfVersion30FileCryptography.Create(password, iterations30, scope30);
        }

        var profile = EncryptionProfile.ForConfVersion29(
            settings.Iterations29,
            settings.FullFile29 ? EncryptionScope.FullFile : EncryptionScope.PerValue);
        return new ConfVersion29FileCryptography(profile, root.PasswordString);
    }

    private static int CertificatePasswordSlots(ConfVersion30FileCryptography file)
    {
        return file.Slots.Count(slot => slot.Type == KeySlotType.CertificatePassword);
    }

    /// <summary>
    /// What the "mRemoteUG XML" export of the open file writes with (ADR-0057): a new 3.0 file key
    /// of the export's own, at the 3.0 settings, in the slots a save of the open 3.0 file under the
    /// root's password would write: its certificate slots carried over, and a password slot only
    /// where the file would have one (<see cref="ConfVersion30FileCryptography.ForExport"/>, #415).
    /// A file that is not 3.0 exports under the root's password as before.
    /// </summary>
    /// <param name="openFile">The open file's cryptography, or null when no file has been read.</param>
    /// <param name="root">The root, which holds the file password.</param>
    /// <param name="settings">The settings.</param>
    /// <exception cref="ArgumentException">
    /// The password is not well-formed Unicode, so 3.0 cannot encode it.
    /// </exception>
    public static ConfVersion30FileCryptography ForExport(
        IConnectionsFileCryptography? openFile,
        RootNodeInfo root,
        ConnectionsFileSaveSettings settings)
    {
        ArgumentNullException.ThrowIfNull(root);

        ArgumentNullException.ThrowIfNull(settings);

        if (openFile is not ConfVersion30FileCryptography open30)
        {
            return NewConfVersion30(root, settings);
        }

        string? password = root.Password ? root.PasswordString : null;
        ConfVersion30FileCryptography export = open30.ForExport(
            password,
            ConfVersion30Iterations.ForWriting(settings.Iterations30),
            settings.PerValue30 ? EncryptionScope.PerValue : EncryptionScope.FullFile);
        int leftOut = CertificatePasswordSlots(open30) - CertificatePasswordSlots(export);
        Runtime.MessageCollector.AddMessage(
            MessageClass.InformationMsg,
            "XML export, format 3.0: key slots " +
            string.Join(", ", export.Slots.Select(slot => KeySlotTypes.NameOf(slot.Type))) +
            (leftOut > 0
                ? $"; {leftOut} certificate+password slot(s) left out, because the file password is not known."
                : "."));
        return export;
    }

    /// <summary>
    /// A new 3.0 file key under the root's password, or in an obfuscated slot for a file without
    /// one, at the 3.0 settings: what a 2.9 file is upgraded to, and what an XML export of a file
    /// that is not 3.0 writes (<see cref="ForExport"/>). The
    /// password is taken as it is; the password rules apply when a password is set, not to one a
    /// 2.9 file already has.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The password is not well-formed Unicode, so 3.0 cannot encode it.
    /// </exception>
    public static ConfVersion30FileCryptography NewConfVersion30(
        RootNodeInfo root,
        ConnectionsFileSaveSettings settings)
    {
        ArgumentNullException.ThrowIfNull(root);

        ArgumentNullException.ThrowIfNull(settings);

        return ConfVersion30FileCryptography.Create(
            root.Password ? root.PasswordString : null,
            ConfVersion30Iterations.ForWriting(settings.Iterations30),
            settings.PerValue30 ? EncryptionScope.PerValue : EncryptionScope.FullFile);
    }
}
