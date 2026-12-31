using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

using mRemoteUG.App;
using mRemoteUG.Config.DataProviders;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Container;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Security.KeyDerivation;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Forms;
using mRemoteUG.UI.TaskDialog;

namespace mRemoteUG.Config.Serializers.Xml;

public class XmlConnectionsDeserializer
{
    private static readonly ConfVersion s_confVersion29 = ConfVersion.Parse(EncryptionProfile.ConfVersion29);
    private static readonly ConfVersion s_confVersion30 = ConfVersion.Parse(EncryptionProfile.ConfVersion30);

    /// <summary>
    /// The versions this build reads (ADR-0051). Every version it writes has to be among them,
    /// or every file it saves is unopenable on the next start. Anything else is refused here, by
    /// version, rather than left to fail later as an authentication failure and a password
    /// prompt that cannot succeed. The oldest, 2.9, is the AES-GCM envelope with a 96-bit nonce;
    /// 2.8 and below used a 128-bit nonce that the platform AesGcm cannot accept (ADR-0014).
    /// </summary>
    private static readonly ConfVersion[] s_readableConfVersions = [s_confVersion29, s_confVersion30];

    private static readonly ConfVersion s_oldestReadableConfVersion = s_readableConfVersions.Min();
    private static readonly ConfVersion s_newestReadableConfVersion = s_readableConfVersions.Max();

    /// <summary>The root's ConfVersion as the file writes it, or "none", for the refusals.</summary>
    private string _confVersionAsWritten = "none";
    private readonly string _connectionFileName;
    private readonly RootNodeInfo _rootNodeInfo = new RootNodeInfo(RootNodeType.Connection);
    private readonly List<string> _skippedConnections = new List<string>();

    /// <summary>
    /// Whether this load is an import, which draws a new Id for every connection and folder
    /// instead of reading the file's. Importing the same file twice, or the open file, used to
    /// give duplicate Ids, and the open sessions are tracked by Id.
    /// </summary>
    private bool _import;

    public Func<string?>? AuthenticationRequestor { get; set; }

    /// <summary>Whether a file with this root ConfVersion gets past the version check.</summary>
    internal static bool IsReadableConfVersion(string confVersion)
    {
        return ConfVersion.TryParse(confVersion, out ConfVersion version) && s_readableConfVersions.Contains(version);
    }

    /// <param name="authenticationRequestor">Asks for the file password when the file needs one.</param>
    /// <param name="connectionFileName">The path of the file the XML came from, named in the messages
    /// about it. Empty when the XML did not come from a file.</param>
    public XmlConnectionsDeserializer(
        Func<string?>? authenticationRequestor = null,
        string connectionFileName = "")
    {
        AuthenticationRequestor = authenticationRequestor;
        _connectionFileName = connectionFileName;
    }

    /// <returns>The connections, or null when the file's password was not given.</returns>
    public ConnectionTreeModel? Deserialize(string xml)
    {
        return Deserialize(xml, false);
    }

    /// <param name="xml">The connections file's content.</param>
    /// <param name="import">Whether the file is imported into the open one rather than opened.
    /// An import is a copy, so every connection and folder gets a new Id; an opened file keeps
    /// the Ids it was saved with.</param>
    /// <returns>The connections, or null when the file's password was not given.</returns>
    public ConnectionTreeModel? Deserialize(string xml, bool import)
    {
        _import = import;
        try
        {
            if (IsEmpty(xml))
            {
                RefuseEmptyFile();
            }

            XmlDocument xmlDocument = LoadXmlConnectionData(xml);
            ConfVersion confVersion = ValidateConnectionFileVersion(xmlDocument.DocumentElement);

            // Not null: LoadXml refuses a document without a root element.
            XmlElement rootXmlElement = xmlDocument.DocumentElement
                ?? throw new InvalidDataException("The connections file has no root element.");
            InitializeRootNode(rootXmlElement);

            // The root's ConfVersion alone chooses the decoder (ADR-0051): never the bytes of a
            // value, because about one 2.9 value in 256 starts with the byte a 3.0 envelope
            // starts with. Each opener leaves the root holding the connections in clear.
            IConnectionsFileCryptography? fileCryptography = confVersion == s_confVersion30
                ? OpenConfVersion30(rootXmlElement)
                : OpenConfVersion29(rootXmlElement);
            if (fileCryptography == null)
            {
                return null;
            }

            var connectionTreeModel = new ConnectionTreeModel { FileCryptography = fileCryptography };
            connectionTreeModel.AddRootNode(_rootNodeInfo);

            _skippedConnections.Clear();
            _reportedMissingAttributes.Clear();
            AddNodesFromXmlRecursive(rootXmlElement, _rootNodeInfo, fileCryptography);
            ShowSkippedConnectionsSummaryIfNeeded();

            return connectionTreeModel;
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(Language.strLoadFromXmlFailed, ex);
            throw;
        }
    }

    private static XmlDocument LoadXmlConnectionData(string connections)
    {
        var xmlDocument = new XmlDocument();
        xmlDocument.LoadXml(connections);
        return xmlDocument;
    }

    /// <summary>
    /// Nothing but whitespace and byte-order marks. No connection file can be that: it is one
    /// that was cut off or overwritten, not one in an old format.
    /// </summary>
    private static bool IsEmpty(string xml)
    {
        return xml.All(character => char.IsWhiteSpace(character) || character == '﻿');
    }

    [DoesNotReturn]
    private void RefuseEmptyFile()
    {
        string file = string.IsNullOrEmpty(_connectionFileName)
            ? "The connection file"
            : $"The connection file at {_connectionFileName}";
        ShowRefusal(
            "Connection file is empty",
            $"{file} is empty, probably because it was cut off while being saved. {DescribeBackups()}",
            _connectionFileName);
        throw new InvalidDataException($"The connection file {_connectionFileName} is empty.");
    }

    /// <summary>Where the empty file's backups are and which is the newest, or why there is none.</summary>
    private string DescribeBackups()
    {
        string? folder = Path.GetDirectoryName(_connectionFileName);
        if (string.IsNullOrEmpty(folder))
        {
            // Not read from a file, so there is nothing to have a backup of.
            return "";
        }

        if (FileBackupLookup.AreSwitchedOff)
        {
            return "Backups are switched off in the options, so there is no backup of it.";
        }

        FileBackup? newest;
        try
        {
            newest = FileBackupLookup.Newest(_connectionFileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The refusal still goes out; it says why it cannot name a backup.
            return $"Its backups would be in {folder}, but that folder could not be searched: {ex.Message}";
        }

        if (newest == null)
        {
            return $"No backup of it was found in {folder}.";
        }

        string taken = newest.TakenUtc.ToLocalTime().ToString("G", CultureInfo.CurrentCulture);
        return $"Its backups are in {folder}; the newest is {Path.GetFileName(newest.Path)} from {taken}.";
    }

    /// <summary>
    /// The file's version, if this build reads it. A file without one is an old file; one that
    /// is not X.Y, or is newer than the versions read here, gets the incompatible-version dialog.
    /// </summary>
    private ConfVersion ValidateConnectionFileVersion(XmlElement? connectionsRootElement)
    {
        if (connectionsRootElement == null || !connectionsRootElement.HasAttribute("ConfVersion"))
        {
            // Log only: the refusal has a dialog of its own
            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.strOldConffile);
            RefuseLegacyVersion();
        }

        _confVersionAsWritten = connectionsRootElement.GetAttribute("ConfVersion");
        if (!ConfVersion.TryParse(_confVersionAsWritten, out ConfVersion version))
        {
            RefuseIncompatibleVersion();
        }

        if (version.CompareTo(s_oldestReadableConfVersion) < 0)
        {
            RefuseLegacyVersion();
        }

        if (!s_readableConfVersions.Contains(version))
        {
            RefuseIncompatibleVersion();
        }

        return version;
    }

    [DoesNotReturn]
    private void RefuseLegacyVersion()
    {
        ShowUnsupportedLegacyVersionDialogBox();
        throw new InvalidDataException(
            $"Connection file format {_confVersionAsWritten} is no longer supported " +
            $"(oldest supported is {s_oldestReadableConfVersion}).");
    }

    [DoesNotReturn]
    private void RefuseIncompatibleVersion()
    {
        ShowIncompatibleVersionDialogBox();
        throw new InvalidDataException(
            $"Incompatible connection file format (file format version {_confVersionAsWritten}).");
    }

    // Not null: ProductName reads [AssemblyProduct] first, and Properties/AssemblyInfo.cs sets it.
    private static string DialogTitle => Application.ProductName!;

    /// <summary>
    /// Tells the user why a connection file is not read: its heading, the explanation, and the
    /// details (the file and the versions involved). Every refusal goes through here.
    /// Replaced by tests: the real dialog is modal and owned by the main form.
    /// </summary>
    internal static Action<string, string, string> ShowRefusal = (heading, explanation, details) =>
        CTaskDialog.ShowTaskDialogBox(
            FrmMain.Default,
            DialogTitle,
            heading,
            explanation,
            details,
            "",
            "",
            "",
            "",
            ETaskDialogButtons.Ok,
            ESysIcons.Error,
            ESysIcons.Error);

    private void ShowUnsupportedLegacyVersionDialogBox()
    {
        ShowRefusal(
            "Connection file format no longer supported",
            "This connection file was written by an older build and cannot be read. The " +
            "encryption format changed and there is no conversion path, so passwords in " +
            "it cannot be recovered by this build.",
            string.Format(CultureInfo.CurrentCulture, "{1}{0}File Format Version: {2}{0}Oldest Supported Version: {3}",
                          Environment.NewLine, _connectionFileName, _confVersionAsWritten,
                          s_oldestReadableConfVersion));
    }

    private void ShowIncompatibleVersionDialogBox()
    {
        ShowRefusal(
            "Incompatible connection file format",
            $"The format of this connection file is not supported. "
            + $"Please upgrade to a newer version of {Application.ProductName}.",
            string.Format(
                CultureInfo.CurrentCulture,
                "{1}{0}File Format Version: {2}{0}Highest Supported Version: {3}",
                Environment.NewLine,
                _connectionFileName,
                _confVersionAsWritten,
                s_newestReadableConfVersion));
    }

    private void ShowSkippedConnectionsSummaryIfNeeded()
    {
        if (_skippedConnections.Count == 0)
        {
            return;
        }

        var message = new StringBuilder();
        message.AppendLine(
            CultureInfo.CurrentCulture,
            $"{_skippedConnections.Count} connection(s) using protocols not supported by this build were skipped:");
        message.AppendLine();
        foreach (string skipped in _skippedConnections)
        {
            message.AppendLine(CultureInfo.CurrentCulture, $"  - {skipped}");
        }

        // Reported rather than shown from here, so this stays safe to call from
        // headless import paths and doesn't require the main window to exist.
        Runtime.MessageCollector.AddMessage(
            MessageClass.WarningMsg, message.ToString(), MessageBoxKind.Background);
    }

    private void InitializeRootNode(XmlElement connectionsRootElement)
    {
        _rootNodeInfo.Name = ReadAttribute(connectionsRootElement, "Name", _rootNodeInfo.Name).Trim();
    }

    /// <summary>
    /// Opens a 2.9 file: the trial decryption of the Protected marker with the default
    /// password, then a prompt if that fails, then the document if it is fully encrypted.
    /// </summary>
    /// <returns>The file's cryptography, or null when its password was not given.</returns>
    private IConnectionsFileCryptography? OpenConfVersion29(XmlElement rootXmlElement)
    {
        XmlConnectionsDecryptor decryptor = CreateDecryptor(_rootNodeInfo, rootXmlElement);
        string protectedString = ReadAttribute(rootXmlElement, "Protected", "");
        if (!decryptor.ConnectionsFileIsAuthentic(protectedString))
        {
            return null;
        }

        IConnectionsFileCryptography fileCryptography = decryptor.OpenFile(
            ReadBoolAttribute(rootXmlElement, "FullFileEncryption", false)
                ? EncryptionScope.FullFile
                : EncryptionScope.PerValue);
        if (fileCryptography.Profile.Scope == EncryptionScope.FullFile)
        {
            string decryptedContent = fileCryptography.DecryptDocument(rootXmlElement.InnerText);
            rootXmlElement.InnerXml = decryptedContent;
        }

        return fileCryptography;
    }

    /// <summary>How many times a 3.0 file's password is asked for before the load gives up, as for 2.9.</summary>
    private const int ConfVersion30PasswordPrompts = 3;

    /// <summary>NTE_BAD_KEY: CNG's answer when a private key is not allowed the operation asked of it.</summary>
    private const int NteBadKey = unchecked((int)0x80090003);

    /// <summary>
    /// Derives a 3.0 password slot's key. Replaced by a test that counts the derivations a load
    /// costs: one per file (ADR-0051).
    /// </summary>
    internal IPasswordKeyDerivation PasswordKeyDerivation { get; set; } = Pbkdf2HmacSha512KeyDerivation.Instance;

    /// <summary>
    /// Where a certificate slot finds its certificate and private key: <c>CurrentUser\My</c>, or a
    /// test's own certificates, so that no test touches the user's store.
    /// </summary>
    internal ICertificateSource CertificateSource { get; set; } = CurrentUserCertificateSource.Instance;

    /// <summary>
    /// Opens a 3.0 file through its key slot, then the document if it is fully encrypted.
    /// Everything that can be refused by reading the file - the cipher, the slot types, the KDF
    /// and its parameters - is refused before anyone is asked for a password.
    /// </summary>
    /// <returns>The file's cryptography, or null when its password was not given.</returns>
    private ConfVersion30FileCryptography? OpenConfVersion30(XmlElement rootXmlElement)
    {
        BlockCipherEngines engine = ReadEncryptionName(rootXmlElement, "EncryptionEngine", BlockCipherEngines.AES);
        BlockCipherModes mode = ReadEncryptionName(rootXmlElement, "BlockCipherMode", BlockCipherModes.GCM);
        if (engine != BlockCipherEngines.AES || mode != BlockCipherModes.GCM)
        {
            throw new InvalidDataException(
                $"The connections file declares '{engine}+{mode}'; format 3.0 is " +
                $"{ConfVersion30FileCryptography.CipherName} only.");
        }

        EncryptionScope scope = ReadBoolAttribute(rootXmlElement, "FullFileEncryption", false)
            ? EncryptionScope.FullFile
            : EncryptionScope.PerValue;
        var slotElements = rootXmlElement.ChildNodes.OfType<XmlElement>()
            .Where(element => element.Name == KeySlotXml.ElementName)
            .ToList();
        if (slotElements.Count == 0)
        {
            throw new InvalidDataException(
                "The connections file is in format 3.0 but has no key slot, so nothing can open it.");
        }

        var slots = slotElements.Select(KeySlotXml.Parse).ToList();
        ConfVersion30FileCryptography? fileCryptography = OpenKeySlot(slots, scope);
        if (fileCryptography == null)
        {
            return null;
        }

        // The first thing the file key is used for, before anything else in the file is trusted:
        // the root's attributes and the slot list are as they were saved (ADR-0053).
        if (!ConfVersion30HeaderXml.IsAuthentic(rootXmlElement, fileCryptography))
        {
            throw new InvalidDataException(
                "The connections file has been modified since it was saved: its root attributes or its key " +
                $"slots do not match its {ConfVersion30Header.MacAttributeName}. Nothing was loaded, and the " +
                "file was not changed.");
        }

        foreach (XmlElement slotElement in slotElements)
        {
            rootXmlElement.RemoveChild(slotElement);
        }

        XmlElement[] content = rootXmlElement.ChildNodes.OfType<XmlElement>()
            .Where(element => element.Name == ConfVersion30FileCryptography.DocumentName)
            .ToArray();
        if (scope == EncryptionScope.FullFile)
        {
            if (content.Length != 1 || rootXmlElement.ChildNodes.OfType<XmlElement>().Count() != 1)
            {
                throw new InvalidDataException(
                    "The connections file says it is fully encrypted but does not hold exactly one " +
                    $"{ConfVersion30FileCryptography.DocumentName} element.");
            }

            rootXmlElement.InnerXml = fileCryptography.DecryptDocument(content[0].InnerText);
        }
        else if (content.Length != 0)
        {
            throw new InvalidDataException(
                $"The connections file holds an {ConfVersion30FileCryptography.DocumentName} element " +
                "but says it is not fully encrypted.");
        }

        return fileCryptography;
    }

    /// <summary>
    /// The file key, from the first slot that opens (ADR-0051, ADR-0056): an obfuscated slot
    /// without a prompt; else a certificate slot whose certificate is present, which needs no
    /// prompt from this program (Windows asks for a smartcard's PIN itself); else a password or a
    /// certificate+password slot, with the password asked for up to three times.
    /// </summary>
    /// <returns>The file's cryptography, or null when its password was not given.</returns>
    /// <exception cref="InvalidDataException">
    /// No slot can be tried: every slot needs a certificate that is not here, or whose private key
    /// refused. Nothing is loaded, so nothing can overwrite the file.
    /// </exception>
    private ConfVersion30FileCryptography? OpenKeySlot(List<KeySlot> slots, EncryptionScope scope)
    {
        KeySlot? obfuscatedSlot = slots.FirstOrDefault(slot => slot.Type == KeySlotType.Obfuscated);
        if (obfuscatedSlot != null)
        {
            try
            {
                var opened = ConfVersion30FileCryptography.Open(
                    slots, obfuscatedSlot, null, null, scope, PasswordKeyDerivation);
                Runtime.MessageCollector.AddMessage(
                    MessageClass.InformationMsg,
                    $"Connections file format 3.0, {scope}: opened with its obfuscated key slot. The file has no " +
                    "password, so its contents are only obfuscated.");
                return opened;
            }
            catch (EncryptionException ex)
            {
                // Nothing a user could type would change this: the slot was damaged or edited.
                throw new InvalidDataException(
                    "The connections file's obfuscated key slot does not open, so the file is damaged.", ex);
            }
        }

        var certificateSecrets = new Dictionary<int, byte[]>();
        var unavailable = new List<string>();
        int signOnlyKeys = 0;
        try
        {
            for (int index = 0; index < slots.Count; index++)
            {
                KeySlot slot = slots[index];
                if (!slot.NeedsCertificate)
                {
                    continue;
                }

                byte[]? secret = RecoverCertificateSecret(slot, unavailable, ref signOnlyKeys);
                if (secret == null)
                {
                    continue;
                }

                if (slot.Type == KeySlotType.CertificatePassword)
                {
                    certificateSecrets[index] = secret;
                    continue;
                }

                try
                {
                    var opened = ConfVersion30FileCryptography.Open(
                        slots, slot, null, secret, scope, PasswordKeyDerivation);
                    Runtime.MessageCollector.AddMessage(
                        MessageClass.InformationMsg,
                        $"Connections file format 3.0, {scope}: opened with its certificate key slot, " +
                        $"{CertificateKeyMethods.NameOf(slot.Certificate!.Method)}, certificate " +
                        $"{slot.Certificate.Subject} ({slot.Certificate.Thumbprint}).");
                    return opened;
                }
                catch (EncryptionException)
                {
                    unavailable.Add($"{slot.Certificate!.Subject} ({slot.Certificate.Thumbprint}): " +
                                    "the slot does not open with its certificate's key");
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(secret);
                }
            }

            var passwordSlots = slots
                .Select((slot, index) => (Slot: slot, Index: index))
                .Where(entry => entry.Slot.Type == KeySlotType.Password || certificateSecrets.ContainsKey(entry.Index))
                .ToList();
            if (passwordSlots.Count == 0)
            {
                // The card is already inserted when its key only refused to decrypt (#493).
                string insertAdvice = unavailable.Count > signOnlyKeys
                    ? " If the certificate is on a smart card or token, insert it and open the file again."
                    : "";
                throw new InvalidDataException(
                    "The connections file can only be opened with a certificate, and none of its certificates " +
                    "could be used here: " + string.Join("; ", unavailable) + "." + insertAdvice +
                    " Nothing was loaded, and the file was not changed.");
            }

            return OpenWithPassword(slots, passwordSlots, certificateSecrets, scope);
        }
        finally
        {
            foreach (byte[] secret in certificateSecrets.Values)
            {
                CryptographicOperations.ZeroMemory(secret);
            }
        }
    }

    /// <summary>
    /// The certificate's secret for <paramref name="slot"/>, or null with the reason added to
    /// <paramref name="unavailable"/>: the certificate is not in the store, or its key refused
    /// (a removed card, a cancelled PIN prompt). A key that refused because it may only sign is
    /// counted in <paramref name="signOnlyKeys"/>.
    /// </summary>
    private byte[]? RecoverCertificateSecret(KeySlot slot, List<string> unavailable, ref int signOnlyKeys)
    {
        // Not null: KeySlotXml.Parse gives every certificate slot its certificate.
        CertificateSlotData certificate = slot.Certificate!;
        try
        {
            return CertificateKeySlots.RecoverSecret(certificate, CertificateSource);
        }
        catch (CertificateNotFoundException)
        {
            unavailable.Add($"{certificate.Subject} ({certificate.Thumbprint}): not in the certificate store");
        }
        catch (CryptographicException ex) when (ex.HResult == NteBadKey)
        {
            // The Smart Card Key Storage Provider answers so, before any PIN prompt, for a key the
            // card keeps for signing only, such as one in a YubiKey's PIV slot 9c (#493).
            signOnlyKeys++;
            unavailable.Add($"{certificate.Subject} ({certificate.Thumbprint}): its private key is not allowed " +
                            "to decrypt, which a key slot needs. A key kept for signing only cannot open the file; " +
                            "on a YubiKey or another PIV card, put the key in slot 9d (Key Management), not 9c " +
                            "(Digital Signature)");
        }
        catch (CryptographicException ex)
        {
            unavailable.Add($"{certificate.Subject} ({certificate.Thumbprint}): its private key refused " +
                            $"({ex.Message.Trim()})");
        }

        Runtime.MessageCollector.AddMessage(
            MessageClass.InformationMsg,
            $"Connections file format 3.0: the {KeySlotTypes.NameOf(slot.Type)} key slot is not usable here: " +
            unavailable[^1]);
        return null;
    }

    /// <summary>
    /// The password slots, and the certificate+password slots whose secret is in hand, with up to
    /// three prompts.
    /// </summary>
    private ConfVersion30FileCryptography? OpenWithPassword(
        List<KeySlot> slots,
        List<(KeySlot Slot, int Index)> passwordSlots,
        Dictionary<int, byte[]> certificateSecrets,
        EncryptionScope scope)
    {
        Func<string?> authenticationRequestor = AuthenticationRequestor
            ?? throw new InvalidOperationException(
                "The connections file is protected with a password and there is no way to ask for it.");
        for (int prompt = 0; prompt < ConfVersion30PasswordPrompts; prompt++)
        {
            string? password = authenticationRequestor();
            if (string.IsNullOrEmpty(password))
            {
                return null;
            }

            foreach ((KeySlot slot, int index) in passwordSlots)
            {
                var stopwatch = Stopwatch.StartNew();
                try
                {
                    var opened = ConfVersion30FileCryptography.Open(
                        slots, slot, password, certificateSecrets.GetValueOrDefault(index), scope,
                        PasswordKeyDerivation);
                    _rootNodeInfo.PasswordString = password;
                    Runtime.MessageCollector.AddMessage(
                        MessageClass.InformationMsg,
                        $"Connections file format 3.0, {scope}: opened with its {KeySlotTypes.NameOf(slot.Type)} key " +
                        $"slot, {slot.Kdf} at {slot.Iterations} iterations, derived in " +
                        $"{stopwatch.ElapsedMilliseconds} ms.");
                    return opened;
                }
                catch (EncryptionException)
                {
                    // A wrong password, or a slot whose parameters were changed: either way the
                    // answer is to try the next slot and then to ask again, as 2.9 does.
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Builds the 2.9 decoder for this file. There is no fallback: an unreadable file is a load
    /// failure rather than a file that silently loses its passwords.
    /// </summary>
    private XmlConnectionsDecryptor CreateDecryptor(
        RootNodeInfo rootNodeInfo,
        XmlElement connectionsRootElement)
    {
        // An absent name is 2.9's AES or GCM, which this build has always written. A name that
        // is present and unknown is refused by name, never read as AES or GCM (ADR-0051).
        BlockCipherEngines engine = ReadEncryptionName(
            connectionsRootElement, "EncryptionEngine", BlockCipherEngines.AES);
        BlockCipherModes mode = ReadEncryptionName(connectionsRootElement, "BlockCipherMode", BlockCipherModes.GCM);

        if (engine != BlockCipherEngines.AES || mode != BlockCipherModes.GCM)
        {
            // Log only: the load fails on it next, and whoever asked for the load shows that
            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                $"This connections file declares '{engine}+{mode}'. Only AES+GCM is supported.");
        }

        // Absent means the default; present but out of range or not a number fails the load
        // here, with a message, rather than inside the key derivation.
        string? declaredIterations = connectionsRootElement.Attributes["KdfIterations"]?.Value;
        int keyDerivationIterations = KeyDerivationIterationLimits.ParseFromFile(declaredIterations);

        return new XmlConnectionsDecryptor(engine, mode, rootNodeInfo)
        {
            AuthenticationRequestor = AuthenticationRequestor,
            KeyDerivationIterations = keyDerivationIterations
        };
    }

    private void AddNodesFromXmlRecursive(
        XmlElement parentXmlNode,
        ContainerInfo parentContainer,
        IConnectionsFileCryptography fileCryptography)
    {
        try
        {
            if (!parentXmlNode.HasChildNodes)
            {
                return;
            }

            foreach (XmlNode childNode in parentXmlNode.ChildNodes)
            {
                // A comment (or any other node that is not an element) is not a connection.
                // It used to be read as one with no attributes, which came back null and
                // failed the whole load inside AddChild.
                var xmlNode = childNode as XmlElement;
                if (xmlNode is null)
                {
                    continue;
                }

                string treeNodeTypeString = ReadAttribute(xmlNode, "Type", "connection");
                TreeNodeType nodeType = Enum.Parse<TreeNodeType>(treeNodeTypeString, true);

                // ReSharper disable once SwitchStatementMissingSomeCases
                switch (nodeType)
                {
                    case TreeNodeType.Connection:
                        ConnectionInfo connectionInfo = GetConnectionInfoFromXml(xmlNode, fileCryptography);
                        if (!ProtocolTypes.IsSupported(connectionInfo.Protocol))
                        {
                            _skippedConnections.Add($"{connectionInfo.Name} ({connectionInfo.Protocol})");
                            break;
                        }
                        parentContainer.AddChild(connectionInfo);
                        break;
                    case TreeNodeType.Container:
                        // Built with the Id read from the file: CopyFrom copies only settable
                        // properties and ConstantID has no setter, so a parameterless folder kept
                        // the fresh Id its constructor drew and every save rewrote it. An import
                        // draws a new Id there instead, as it does for a connection.
                        ConnectionInfo folderFromXml = GetConnectionInfoFromXml(xmlNode, fileCryptography);
                        var containerInfo = new ContainerInfo(folderFromXml.ConstantID);

                        containerInfo.CopyFrom(folderFromXml);
                        containerInfo.IsExpanded = ReadBoolAttribute(xmlNode, "Expanded", containerInfo.IsExpanded);

                        parentContainer.AddChild(containerInfo);
                        AddNodesFromXmlRecursive(xmlNode, containerInfo, fileCryptography);
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(Language.strAddNodeFromXmlFailed, ex);
            throw;
        }
    }

    /// <summary>Attribute names already reported absent during this load.</summary>
    private readonly HashSet<string> _reportedMissingAttributes = new HashSet<string>();

    /// <summary>
    /// Reads an attribute that a file written by another version may not carry.
    /// </summary>
    /// <remarks>
    /// XmlAttributeCollection's string indexer returns null for an attribute that is not
    /// present, so the <c>xmlnode.Attributes["X"].Value</c> shape this file was written in
    /// throws on any file whose attribute set differs, and a failure while reading a connection
    /// fails the whole load (see <see cref="GetConnectionInfoFromXml"/>).
    /// <para>
    /// A connections file is the user's own data, so an absent attribute keeps the value the
    /// record already holds and says so in the log, rather than costing the whole file.
    /// Reported once per attribute name per load, because a file that is missing
    /// an attribute is missing it on every node; info-level file logging is on by default, so
    /// a tester sees this without configuring anything (ADR-0013).
    /// </para>
    /// </remarks>
    private bool TryReadAttribute(XmlNode? node, string name, [NotNullWhen(true)] out string? value)
    {
        value = node?.Attributes?[name]?.Value;
        if (value != null)
        {
            return true;
        }

        if (_reportedMissingAttributes.Add(name))
        {
            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg,
                $"Connections file has no '{name}' attribute. Keeping the existing value.");
        }

        return false;
    }

    /// <summary>The attribute's value, or <paramref name="fallback"/> if it is absent.</summary>
    private string ReadAttribute(XmlNode? node, string name, string fallback)
    {
        return TryReadAttribute(node, name, out string? value) ? value : fallback;
    }

    /// <summary>
    /// The attribute parsed as a bool, or <paramref name="fallback"/> if absent or malformed.
    /// </summary>
    /// <remarks>
    /// A present-but-unparseable value falls back rather than throwing, for the same reason as
    /// an absent one: failing the whole load is not a proportionate response to
    /// one bad value, and either way the log carries it. This also removes a second latent
    /// failure -- the few attributes that were already guarded did it as
    /// <c>bool.Parse(... ?? "")</c>, and <c>bool.Parse("")</c> throws FormatException.
    /// </remarks>
    private bool ReadBoolAttribute(XmlNode? node, string name, bool fallback)
    {
        return TryReadAttribute(node, name, out string? value) && bool.TryParse(value, out bool parsed)
            ? parsed
            : fallback;
    }

    private int ReadIntAttribute(XmlNode? node, string name, int fallback)
    {
        return TryReadAttribute(node, name, out string? value)
               && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
            ? parsed
            : fallback;
    }

    private TEnum ReadEnumAttribute<TEnum>(XmlNode? node, string name, TEnum fallback) where TEnum : struct
    {
        return TryReadAttribute(node, name, out string? value) && Enum.TryParse(value, true, out TEnum parsed)
            ? parsed
            : fallback;
    }

    /// <summary>
    /// A cipher, mode or key derivation name on the root, or <paramref name="absent"/> when the
    /// attribute is not there.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="ReadEnumAttribute{TEnum}"/>, which keeps a connection's value when one
    /// of its settings is malformed, an unknown name fails the load: reading a file with the
    /// wrong cipher is not a proportionate fallback, and in 2.9 it presented as a password
    /// prompt that could never succeed.
    /// </remarks>
    /// <exception cref="UnknownEncryptionNameException">The name is present and unknown.</exception>
    private TEnum ReadEncryptionName<TEnum>(XmlNode node, string name, TEnum absent) where TEnum : struct, Enum
    {
        return TryReadAttribute(node, name, out string? declared)
            ? EncryptionNames.Parse<TEnum>(name, declared)
            : absent;
    }

    private ConnectionInfo GetConnectionInfoFromXml(
        XmlElement xmlnode,
        IConnectionsFileCryptography fileCryptography)
    {
        string? connectionId = _import ? null : xmlnode.Attributes["Id"]?.Value;
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            connectionId = Guid.NewGuid().ToString();
        }

        var connectionInfo = new ConnectionInfo(connectionId);

        try
        {
            connectionInfo.Name = ReadAttribute(xmlnode, "Name", connectionInfo.Name);
            connectionInfo.Description = ReadAttribute(xmlnode, "Descr", connectionInfo.Description);
            connectionInfo.Hostname = ReadAttribute(xmlnode, "Hostname", connectionInfo.Hostname);
            connectionInfo.DisplayWallpaper = ReadBoolAttribute(
                xmlnode, "DisplayWallpaper", connectionInfo.DisplayWallpaper);
            connectionInfo.DisplayThemes = ReadBoolAttribute(xmlnode, "DisplayThemes", connectionInfo.DisplayThemes);
            connectionInfo.CacheBitmaps = ReadBoolAttribute(xmlnode, "CacheBitmaps", connectionInfo.CacheBitmaps);

            // Credentials live on the connection in this fork; the credential vault that
            // moved them out at 2.7 upstream was removed, so they are always read here.
            connectionInfo.Username = ReadAttribute(xmlnode, "Username", connectionInfo.Username);
            // Decrypted only when the attribute is present: decrypting a fallback would
            // either fail authentication or overwrite a real password with an empty one.
            if (TryReadAttribute(xmlnode, "Password", out string? encryptedPassword))
            {
                connectionInfo.Password = fileCryptography.DecryptValue("Password", encryptedPassword);
            }

            connectionInfo.Domain = ReadAttribute(xmlnode, "Domain", connectionInfo.Domain);

            connectionInfo.UseConsoleSession = ReadBoolAttribute(
                xmlnode, "ConnectToConsole", connectionInfo.UseConsoleSession);

            connectionInfo.RedirectDiskDrives = ReadBoolAttribute(
                xmlnode, "RedirectDiskDrives", connectionInfo.RedirectDiskDrives);
            connectionInfo.RedirectPrinters = ReadBoolAttribute(
                xmlnode, "RedirectPrinters", connectionInfo.RedirectPrinters);
            connectionInfo.RedirectPorts = ReadBoolAttribute(xmlnode, "RedirectPorts", connectionInfo.RedirectPorts);
            connectionInfo.RedirectSmartCards = ReadBoolAttribute(
                xmlnode, "RedirectSmartCards", connectionInfo.RedirectSmartCards);
            connectionInfo.RedirectClipboard = ReadBoolAttribute(
                xmlnode, "RedirectClipboard", connectionInfo.RedirectClipboard);

            // Protocol is read before Port because its setter resets Port to the default for
            // the new protocol, so the saved port has to be read back afterwards or it is lost.
            connectionInfo.Protocol = ReadEnumAttribute(xmlnode, "Protocol", connectionInfo.Protocol);
            connectionInfo.Port = ReadIntAttribute(xmlnode, "Port", connectionInfo.Port);

            connectionInfo.RedirectKeys = ReadBoolAttribute(xmlnode, "RedirectKeys", connectionInfo.RedirectKeys);

            // The one attribute that does not fall back to the constructed default. Files
            // written while PuTTY support was absent carry no PuttySession, and the settings
            // default is the literal "Default Settings", so falling back would invent a saved
            // session the file never named. See LoadsAFileWrittenWhilePuttySupportWasAbsent.
            connectionInfo.PuttySession = ReadAttribute(xmlnode, "PuttySession", string.Empty);

            connectionInfo.Colors = ReadEnumAttribute(xmlnode, "Colors", connectionInfo.Colors);
            connectionInfo.Resolution = ReadEnumAttribute(xmlnode, "Resolution", connectionInfo.Resolution);
            connectionInfo.RedirectSound = ReadEnumAttribute(xmlnode, "RedirectSound", connectionInfo.RedirectSound);

            // Built up on the instance rather than in an object initializer so that each flag
            // can fall back to the value that instance was constructed with.
            var inheritance = new ConnectionInfoInheritance(connectionInfo);
            inheritance.CacheBitmaps = ReadBoolAttribute(xmlnode, "InheritCacheBitmaps", inheritance.CacheBitmaps);
            inheritance.Colors = ReadBoolAttribute(xmlnode, "InheritColors", inheritance.Colors);
            inheritance.Description = ReadBoolAttribute(xmlnode, "InheritDescription", inheritance.Description);
            inheritance.DisplayThemes = ReadBoolAttribute(xmlnode, "InheritDisplayThemes", inheritance.DisplayThemes);
            inheritance.DisplayWallpaper = ReadBoolAttribute(
                xmlnode, "InheritDisplayWallpaper", inheritance.DisplayWallpaper);
            inheritance.Icon = ReadBoolAttribute(xmlnode, "InheritIcon", inheritance.Icon);
            inheritance.Port = ReadBoolAttribute(xmlnode, "InheritPort", inheritance.Port);
            inheritance.Protocol = ReadBoolAttribute(xmlnode, "InheritProtocol", inheritance.Protocol);
            inheritance.PuttySession = ReadBoolAttribute(xmlnode, "InheritPuttySession", inheritance.PuttySession);
            inheritance.RedirectDiskDrives = ReadBoolAttribute(
                xmlnode, "InheritRedirectDiskDrives", inheritance.RedirectDiskDrives);
            inheritance.RedirectKeys = ReadBoolAttribute(xmlnode, "InheritRedirectKeys", inheritance.RedirectKeys);
            inheritance.RedirectPorts = ReadBoolAttribute(xmlnode, "InheritRedirectPorts", inheritance.RedirectPorts);
            inheritance.RedirectPrinters = ReadBoolAttribute(
                xmlnode, "InheritRedirectPrinters", inheritance.RedirectPrinters);
            inheritance.RedirectSmartCards = ReadBoolAttribute(
                xmlnode, "InheritRedirectSmartCards", inheritance.RedirectSmartCards);
            inheritance.RedirectClipboard = ReadBoolAttribute(
                xmlnode, "InheritRedirectClipboard", inheritance.RedirectClipboard);
            inheritance.RedirectSound = ReadBoolAttribute(xmlnode, "InheritRedirectSound", inheritance.RedirectSound);
            inheritance.Resolution = ReadBoolAttribute(xmlnode, "InheritResolution", inheritance.Resolution);
            inheritance.UseConsoleSession = ReadBoolAttribute(
                xmlnode, "InheritUseConsoleSession", inheritance.UseConsoleSession);
            connectionInfo.Inheritance = inheritance;

            // Same reason as the credentials above: these three inheritance flags are
            // written by this build, so they are always read.
            connectionInfo.Inheritance.Domain = ReadBoolAttribute(
                xmlnode, "InheritDomain", connectionInfo.Inheritance.Domain);
            connectionInfo.Inheritance.Password = ReadBoolAttribute(
                xmlnode, "InheritPassword", connectionInfo.Inheritance.Password);
            connectionInfo.Inheritance.Username = ReadBoolAttribute(
                xmlnode, "InheritUsername", connectionInfo.Inheritance.Username);
            connectionInfo.Icon = ReadAttribute(xmlnode, "Icon", connectionInfo.Icon);

            connectionInfo.PleaseConnect = ReadBoolAttribute(xmlnode, "Connected", connectionInfo.PleaseConnect);

            connectionInfo.RDPAuthenticationLevel = ReadEnumAttribute(
                xmlnode, "RDPAuthenticationLevel", connectionInfo.RDPAuthenticationLevel);
            connectionInfo.Inheritance.RDPAuthenticationLevel = ReadBoolAttribute(
                xmlnode, "InheritRDPAuthenticationLevel", connectionInfo.Inheritance.RDPAuthenticationLevel);

            connectionInfo.UserField = ReadAttribute(xmlnode, "UserField", connectionInfo.UserField);
            connectionInfo.Inheritance.UserField = ReadBoolAttribute(
                xmlnode, "InheritUserField", connectionInfo.Inheritance.UserField);

            // Get settings
            connectionInfo.RDGatewayUsageMethod = ReadEnumAttribute(
                xmlnode, "RDGatewayUsageMethod", connectionInfo.RDGatewayUsageMethod);
            connectionInfo.RDGatewayHostname = ReadAttribute(
                xmlnode, "RDGatewayHostname", connectionInfo.RDGatewayHostname);
            connectionInfo.RDGatewayUseConnectionCredentials = ReadEnumAttribute(
                xmlnode, "RDGatewayUseConnectionCredentials", connectionInfo.RDGatewayUseConnectionCredentials);
            connectionInfo.RDGatewayUsername = ReadAttribute(
                xmlnode, "RDGatewayUsername", connectionInfo.RDGatewayUsername);
            if (TryReadAttribute(xmlnode, "RDGatewayPassword", out string? encryptedGatewayPassword))
            {
                connectionInfo.RDGatewayPassword =
                    fileCryptography.DecryptValue("RDGatewayPassword", encryptedGatewayPassword);
            }

            connectionInfo.RDGatewayDomain = ReadAttribute(xmlnode, "RDGatewayDomain", connectionInfo.RDGatewayDomain);

            // Get inheritance settings
            connectionInfo.Inheritance.RDGatewayUsageMethod = ReadBoolAttribute(
                xmlnode, "InheritRDGatewayUsageMethod", connectionInfo.Inheritance.RDGatewayUsageMethod);
            connectionInfo.Inheritance.RDGatewayHostname = ReadBoolAttribute(
                xmlnode, "InheritRDGatewayHostname", connectionInfo.Inheritance.RDGatewayHostname);
            connectionInfo.Inheritance.RDGatewayUseConnectionCredentials = ReadBoolAttribute(
                xmlnode,
                "InheritRDGatewayUseConnectionCredentials",
                connectionInfo.Inheritance.RDGatewayUseConnectionCredentials);
            connectionInfo.Inheritance.RDGatewayUsername = ReadBoolAttribute(
                xmlnode, "InheritRDGatewayUsername", connectionInfo.Inheritance.RDGatewayUsername);
            connectionInfo.Inheritance.RDGatewayPassword = ReadBoolAttribute(
                xmlnode, "InheritRDGatewayPassword", connectionInfo.Inheritance.RDGatewayPassword);
            connectionInfo.Inheritance.RDGatewayDomain = ReadBoolAttribute(
                xmlnode, "InheritRDGatewayDomain", connectionInfo.Inheritance.RDGatewayDomain);

            // Get settings
            connectionInfo.EnableFontSmoothing = ReadBoolAttribute(
                xmlnode, "EnableFontSmoothing", connectionInfo.EnableFontSmoothing);
            connectionInfo.EnableDesktopComposition = ReadBoolAttribute(
                xmlnode, "EnableDesktopComposition", connectionInfo.EnableDesktopComposition);

            // Get inheritance settings
            connectionInfo.Inheritance.EnableFontSmoothing = ReadBoolAttribute(
                xmlnode, "InheritEnableFontSmoothing", connectionInfo.Inheritance.EnableFontSmoothing);
            connectionInfo.Inheritance.EnableDesktopComposition = ReadBoolAttribute(
                xmlnode, "InheritEnableDesktopComposition", connectionInfo.Inheritance.EnableDesktopComposition);

            connectionInfo.UseCredSsp = ReadBoolAttribute(xmlnode, "UseCredSsp", connectionInfo.UseCredSsp);
            connectionInfo.Inheritance.UseCredSsp = ReadBoolAttribute(
                xmlnode, "InheritUseCredSsp", connectionInfo.Inheritance.UseCredSsp);

            connectionInfo.LoadBalanceInfo = ReadAttribute(xmlnode, "LoadBalanceInfo", connectionInfo.LoadBalanceInfo);
            connectionInfo.AutomaticResize = ReadBoolAttribute(
                xmlnode, "AutomaticResize", connectionInfo.AutomaticResize);
            connectionInfo.Inheritance.LoadBalanceInfo = ReadBoolAttribute(
                xmlnode, "InheritLoadBalanceInfo", connectionInfo.Inheritance.LoadBalanceInfo);
            connectionInfo.Inheritance.AutomaticResize = ReadBoolAttribute(
                xmlnode, "InheritAutomaticResize", connectionInfo.Inheritance.AutomaticResize);

            connectionInfo.SoundQuality = ReadEnumAttribute(xmlnode, "SoundQuality", connectionInfo.SoundQuality);
            connectionInfo.Inheritance.SoundQuality = ReadBoolAttribute(
                xmlnode, "InheritSoundQuality", connectionInfo.Inheritance.SoundQuality);
            connectionInfo.RDPMinutesToIdleTimeout = ReadIntAttribute(
                xmlnode, "RDPMinutesToIdleTimeout", connectionInfo.RDPMinutesToIdleTimeout);
            connectionInfo.Inheritance.RDPMinutesToIdleTimeout = ReadBoolAttribute(
                xmlnode, "InheritRDPMinutesToIdleTimeout", connectionInfo.Inheritance.RDPMinutesToIdleTimeout);
            connectionInfo.RDPAlertIdleTimeout = ReadBoolAttribute(
                xmlnode, "RDPAlertIdleTimeout", connectionInfo.RDPAlertIdleTimeout);
            connectionInfo.Inheritance.RDPAlertIdleTimeout = ReadBoolAttribute(
                xmlnode, "InheritRDPAlertIdleTimeout", connectionInfo.Inheritance.RDPAlertIdleTimeout);
        }
        catch (Exception ex)
        {
            // Never keep a half-read connection. Every setting after the failure would load at
            // its default, a decryption failure leaving even the password empty, and the next
            // save would write it that way over the original (#204). Failing the load saves
            // nothing, so the file and its backups stay as they are.
            string file = string.IsNullOrEmpty(_connectionFileName)
                ? "the connections file"
                : $"\"{_connectionFileName}\"";
            throw new InvalidDataException(
                $"The connection {DescribeNode(xmlnode)} in {file} could not be read, so nothing was loaded "
                + "from the file. The file was not changed.",
                ex);
        }
        return connectionInfo;
    }

    /// <summary>
    /// The node's name in quotes, or, when it has none, its position among its parent's nodes:
    /// a name read back as the constructor default would point at the wrong connection.
    /// </summary>
    private static string DescribeNode(XmlElement node)
    {
        string? name = node.Attributes["Name"]?.Value;
        if (!string.IsNullOrWhiteSpace(name))
        {
            return $"\"{name}\"";
        }

        int position = 1;
        for (XmlNode? sibling = node.PreviousSibling; sibling != null; sibling = sibling.PreviousSibling)
        {
            if (sibling is XmlElement)
            {
                position++;
            }
        }

        string parent = node.ParentNode is XmlElement parentElement
                        && parentElement != node.OwnerDocument.DocumentElement
            ? $"in {DescribeNode(parentElement)}"
            : "at the top level";
        return $"number {position} {parent}";
    }
}
