using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using mRemoteUG.App;
using mRemoteUG.App.Info;
using mRemoteUG.Config.Connections;
using mRemoteUG.Config.Putty;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Tools;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

namespace mRemoteUG.Connection;

public class ConnectionsService
{
    private static readonly object s_saveLock = new object();

    private readonly PuttySessionsManager _puttySessionsManager;

    public ConnectionsService()
        : this(PuttySessionsManager.Instance)
    {
    }

    public ConnectionsService(PuttySessionsManager puttySessionsManager)
    {
        ArgumentNullException.ThrowIfNull(puttySessionsManager);
        _puttySessionsManager = puttySessionsManager;
    }

    /// <summary>
    /// 1 while the most recent save failed, 0 otherwise. An int for Interlocked: saves run on
    /// autosave threads and on the UI thread. Every save now writes under s_saveLock, so the
    /// Interlocked is belt and braces rather than the only thing keeping them apart.
    /// </summary>
    private int _lastSaveFailed;

    /// <summary>
    /// 1 once a save skipped because no file is loaded has been logged, 0 again when a file is
    /// loaded. An int for Interlocked, for the same reason as <see cref="_lastSaveFailed"/>.
    /// </summary>
    private int _skippedSaveLogged;

    /// <summary>How many files <c>ConnectionFileObfuscationShown</c> remembers.</summary>
    internal const int MostObfuscatedFilesRemembered = 10;

    /// <summary>
    /// The files this session has warned about as only obfuscated. Its lock also guards the
    /// setting: saves run on autosave threads as well.
    /// </summary>
    private readonly HashSet<string> _obfuscationWarned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The thumbprints of the expired or revoked slot certificates this session has warned about.</summary>
    private readonly HashSet<string> _certificatesWarned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private bool _batchingSaves;
    private bool _saveRequested;
    private bool _saveAsyncRequested;

    /// <summary>
    /// The model in use came from a file and may be saved. Only <see cref="LoadConnections"/>
    /// sets it, when a load succeeds; a load or import that fails leaves it as it was, because
    /// the model in use does not change.
    /// </summary>
    public bool IsConnectionsFileLoaded { get; set; }

    /// <summary>
    /// Where a 3.0 file's certificate slots find their certificates: <c>CurrentUserMy</c>, or a
    /// test's own, so that no test touches the user's certificate store (ADR-0056).
    /// </summary>
    internal ICertificateSource CertificateSource { get; set; } = CurrentUserCertificateSource.Instance;
    // The setter is internal only so a test that saves through Runtime.ConnectionsService can
    // put the process-wide value back afterwards.
    public string? ConnectionFileName { get; internal set; }

    // The setter is internal only so a test can give a service of its own a model to save
    // without loading a file.
    public ConnectionTreeModel? ConnectionTreeModel { get; internal set; }

    /// <summary>
    /// Tests only: the lock every save of the connections file is written under.
    /// </summary>
    internal static object SaveLockForTests => s_saveLock;

    /// <summary>
    /// Asks for the password of the connections file being opened; null or empty when the user
    /// cancels. Replaced by tests: the real prompt is a modal form.
    /// </summary>
    internal Func<string, string?> AskForFilePassword { get; set; } =
        connectionFileName => MiscTools.PasswordDialog(connectionFileName, false);

    /// <summary>
    /// The startup file that could not be read, while the application runs without a file after
    /// "Start without connections" (#463); null otherwise. Nothing may write it: every save
    /// skips, and one aimed at it by name is refused. Volatile: autosave threads read it.
    /// </summary>
    private volatile string? _unreadableFile;

    /// <summary>
    /// 1 once this run without a file has shown that nothing is being saved, 0 before. An int
    /// for Interlocked, for the same reason as <see cref="_lastSaveFailed"/>.
    /// </summary>
    private int _runningWithoutFileShown;

    /// <summary>
    /// 1 once the empty model has been edited while running without a file, 0 before. An int
    /// for Interlocked: edits can be raised from any thread that changes the tree.
    /// </summary>
    private int _editedWithoutFile;

    /// <summary>The empty model whose edits are being watched while running without a file.</summary>
    private ConnectionTreeModel? _watchedWithoutFile;

    /// <summary>
    /// Whether the connections have been changed since "Start without connections" (#463). Nothing
    /// has saved them, so Exit, File &gt; Open and File &gt; New ask first, as they would ask to save
    /// a loaded file. False once a file is loaded or saved as.
    /// </summary>
    public bool HasUnsavedEditsWithoutFile => IsRunningWithoutFile && Volatile.Read(ref _editedWithoutFile) == 1;

    /// <summary>
    /// Whether the application runs with an empty connection model that belongs to no file,
    /// after the startup file could not be read (#463). Ends when a file is loaded or saved as.
    /// </summary>
    public bool IsRunningWithoutFile => _unreadableFile != null;

    /// <summary>
    /// "Start without connections" (#463): an empty connection model that belongs to no file, so
    /// the application never runs without a model (the main menu relies on one) and nothing is
    /// written anywhere. <see cref="IsConnectionsFileLoaded"/> stays false and
    /// <see cref="ConnectionFileName"/> null, so every save skips; the startup file setting is not
    /// touched, so the next start tries the same file again. File &gt; Open and Save As end it.
    /// </summary>
    /// <param name="unreadableFile">The startup file that could not be read.</param>
    public void StartWithoutConnectionsFile(string unreadableFile)
    {
        ArgumentException.ThrowIfNullOrEmpty(unreadableFile);

        ConnectionTreeModel? oldConnectionTreeModel = ConnectionTreeModel;
        var model = new ConnectionTreeModel();
        model.AddRootNode(new RootNodeInfo(RootNodeType.Connection));

        _unreadableFile = unreadableFile;
        Interlocked.Exchange(ref _runningWithoutFileShown, 0);
        Interlocked.Exchange(ref _editedWithoutFile, 0);
        IsConnectionsFileLoaded = false;
        ConnectionFileName = null;

        // As a load does: the PuTTY sessions are not in any file.
        _puttySessionsManager.AddSessions();
        model.RootNodes.AddRange(_puttySessionsManager.RootPuttySessionsNodes);

        WatchEditsWithoutFile(model);
        ConnectionTreeModel = model;
        RaiseConnectionsLoadedEvent(oldConnectionTreeModel, model, "");
        Runtime.MessageCollector.AddMessage(
            MessageClass.InformationMsg,
            $"Started without connections: '{unreadableFile}' could not be read, and nothing is saved "
            + "until Save Connection File As. The startup file setting is unchanged.");
    }

    /// <summary>
    /// Watches <paramref name="model"/> for edits while running without a file; null stops
    /// watching. The same changes count as an edit as the autosave answers
    /// (<see cref="SaveConnectionsOnEdit"/>): opening or closing a session does not.
    /// </summary>
    private void WatchEditsWithoutFile(ConnectionTreeModel? model)
    {
        ConnectionTreeModel? previous = _watchedWithoutFile;
        if (previous != null)
        {
            previous.CollectionChanged -= OnCollectionEditedWithoutFile;
            previous.PropertyChanged -= OnPropertyEditedWithoutFile;
        }

        _watchedWithoutFile = model;
        if (model != null)
        {
            model.CollectionChanged += OnCollectionEditedWithoutFile;
            model.PropertyChanged += OnPropertyEditedWithoutFile;
        }
    }

    private void OnCollectionEditedWithoutFile(object? sender, NotifyCollectionChangedEventArgs args)
    {
        MarkEditedWithoutFile();
    }

    private void OnPropertyEditedWithoutFile(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ConnectionInfo.OpenConnections))
        {
            return;
        }

        MarkEditedWithoutFile();
    }

    private void MarkEditedWithoutFile()
    {
        if (Interlocked.Exchange(ref _editedWithoutFile, 1) == 0)
        {
            Runtime.MessageCollector.AddMessage(
                MessageClass.InformationMsg,
                "Running without a connections file: the connections have unsaved edits");
        }
    }

    /// <summary>
    /// A save skipped while running without a file: every one is logged, and the first is shown,
    /// with the way out, so edits are not lost without the user knowing (#463). A save by hand
    /// says it every time: the user is waiting for that one.
    /// </summary>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    private void ReportSaveSkippedWithoutFile(string unreadableFile, string propertyNameTrigger, bool byHand)
    {
        Runtime.MessageCollector.AddMessage(
            MessageClass.InformationMsg,
            $"Save skipped: running without a connections file since '{unreadableFile}' could not be read; "
            + $"nothing is written until Save Connection File As (trigger: '{propertyNameTrigger}')");
        bool firstTime = Interlocked.Exchange(ref _runningWithoutFileShown, 1) == 0;
        if (byHand || firstTime)
        {
            Runtime.MessageCollector.AddMessage(
                MessageClass.WarningMsg,
                string.Format(CultureInfo.CurrentCulture, Language.strRunningWithoutConnectionsFile, unreadableFile),
                SaveBox(byHand));
        }
    }

    /// <summary>
    /// Whether a save to <paramref name="connectionFileName"/> would write the startup file that
    /// could not be read, under any spelling of its path. Such a save is refused, whatever
    /// asked for it: Save As, New, a forced save.
    /// </summary>
    private bool WouldWriteUnreadableFile(string connectionFileName, [NotNullWhen(true)] out string? unreadableFile)
    {
        unreadableFile = _unreadableFile;
        if (unreadableFile == null)
        {
            return false;
        }

        try
        {
            return string.Equals(
                Path.GetFullPath(connectionFileName),
                Path.GetFullPath(unreadableFile),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // A path that cannot be resolved cannot be written either; the save reports it.
            return false;
        }
    }

    /// <summary>
    /// Refuses a write of <paramref name="targetFile"/> when it is the startup file that could not
    /// be read (#463), under any spelling of its path: shown as a warning, and logged with what
    /// asked for the write. Every save goes through here, and so does Export, which writes a file
    /// of its own choosing.
    /// </summary>
    /// <param name="targetFile">The file about to be written.</param>
    /// <param name="trigger">What asked for the write, for the log.</param>
    /// <returns>Whether the write is refused; then nothing may be written.</returns>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal bool RefusesToWrite(string targetFile, string trigger)
    {
        if (!WouldWriteUnreadableFile(targetFile, out string? unreadable))
        {
            return false;
        }

        Runtime.MessageCollector.AddMessage(
            MessageClass.WarningMsg,
            string.Format(CultureInfo.CurrentCulture, Language.strSaveRefusedUnreadableStartupFile, unreadable),
            MessageBoxKind.UserAction);
        Runtime.MessageCollector.AddMessage(
            MessageClass.InformationMsg,
            $"Save refused: '{targetFile}' is the startup file that could not be read (trigger: '{trigger}')");
        return true;
    }

    /// <summary>What the box about a save that did not write the file is about.</summary>
    private static MessageBoxKind SaveBox(bool byHand) =>
        byHand ? MessageBoxKind.UserAction : MessageBoxKind.Background;

    public void NewConnectionsFile(string filename)
    {
        using IDisposable oneBox = Runtime.MessageCollector.HoldMessageBoxes();
        ConnectionsSaveResult? saved = null;
        try
        {
            ArgumentException.ThrowIfNullOrEmpty(filename);
            var newConnectionsModel = new ConnectionTreeModel();
            newConnectionsModel.AddRootNode(new RootNodeInfo(RootNodeType.Connection));
            saved = SaveConnections(newConnectionsModel, new SaveFilter(), filename, true, byHand: true);
            // A file just created in the format the user chose for new files is not offered an
            // upgrade on the spot; the policy applies the next time it is opened.
            LoadConnectionsFile(false, filename, offerUpgrade: false);
        }
        catch (Exception ex)
        {
            // A save that failed has said why; that the file cannot be loaded then follows from it
            Runtime.MessageCollector.AddExceptionMessage(
                Language.strCouldNotCreateNewConnectionsFile,
                ex,
                saved == ConnectionsSaveResult.Failed ? MessageBoxKind.None : MessageBoxKind.UserAction);
        }
    }

    /// <summary>
    /// Load connections from a file.
    /// </summary>
    /// <param name="import"></param>
    /// <param name="connectionFileName"></param>
    public void LoadConnections(bool import, string connectionFileName)
    {
        LoadConnectionsFile(import, connectionFileName, offerUpgrade: !import);
    }

    /// <param name="import">Whether the file is imported rather than opened.</param>
    /// <param name="connectionFileName">The file.</param>
    /// <param name="offerUpgrade">
    /// Whether a 2.9 file is offered the upgrade to 3.0 once it has loaded
    /// (<see cref="OfferUpgrade"/>).
    /// </param>
    private void LoadConnectionsFile(bool import, string connectionFileName, bool offerUpgrade)
    {
        // Until the upgrade offer has been answered: a box would open on top of that dialog
        using IDisposable oneBox = Runtime.MessageCollector.HoldMessageBoxes();
        ConnectionTreeModel? oldConnectionTreeModel = ConnectionTreeModel;

        var connectionLoader = new XmlConnectionsLoader(connectionFileName)
        {
            CertificateSource = CertificateSource,
            AskForPassword = AskForFilePassword
        };

        ConnectionTreeModel? newConnectionTreeModel = connectionLoader.Load();

        if (newConnectionTreeModel == null)
        {
            // A failed load like any other (#463): the caller says why and asks what to do, as
            // for a damaged file. This used to put up a dialog of its own from in here, offering to
            // create a new file - at startup, with the file that could not be opened as one place
            // to put it.
            throw new OperationCanceledException(
                $"No password that opens the connections file {connectionFileName} was given. Nothing was " +
                "loaded, and the file was not changed.");
        }

        IsConnectionsFileLoaded = true;
        Interlocked.Exchange(ref _skippedSaveLogged, 0);
        ConnectionFileName = connectionFileName;
        _unreadableFile = null;
        WatchEditsWithoutFile(null);

        if (!import)
        {
            _puttySessionsManager.AddSessions();
            newConnectionTreeModel.RootNodes.AddRange(_puttySessionsManager.RootPuttySessionsNodes);
        }

        ConnectionTreeModel = newConnectionTreeModel;
        UpdateCustomConsPathSetting(connectionFileName);
        RaiseConnectionsLoadedEvent(oldConnectionTreeModel, newConnectionTreeModel, connectionFileName);
        Runtime.MessageCollector.AddMessage(
            MessageClass.DebugMsg,
            $"Connections loaded using {connectionLoader.GetType().Name} (format " +
            $"{newConnectionTreeModel.FileCryptography?.Profile.FormatVersion ?? "unknown"})");
        WarnIfOnlyObfuscated(newConnectionTreeModel, connectionFileName);

        if (offerUpgrade)
        {
            OfferUpgrade(connectionFileName, newConnectionTreeModel);
        }
    }

    /// <summary>
    /// Offers a 2.9 file that has just been opened the upgrade to 3.0, as the "Never for this
    /// file" setting and the policy in Options decide (ADR-0051, "Migration"). A file read as 3.0
    /// is never offered anything.
    /// </summary>
    /// <remarks>
    /// A failure here is reported and leaves the file at 2.9: the file has loaded, and failing
    /// the load over the upgrade would lose the connections the user just opened.
    /// </remarks>
    private void OfferUpgrade(string connectionFileName, ConnectionTreeModel model)
    {
        if (model.FileCryptography is not ConfVersion29FileCryptography)
        {
            return;
        }

        try
        {
            ConnectionsFileUpgradeDecision decision = ConnectionsFileUpgrade.Decide(
                connectionFileName,
                ConnectionsFileUpgrade.ParsePolicy(Settings.Default.ConnectionFileUpgradePolicy),
                Settings.Default.ConnectionFileNeverUpgrade);
            Runtime.MessageCollector.AddMessage(
                MessageClass.DebugMsg,
                $"Connections file '{connectionFileName}' is format 2.9; upgrade policy " +
                $"'{Settings.Default.ConnectionFileUpgradePolicy}', decision {decision}");

            if (decision == ConnectionsFileUpgradeDecision.Ask)
            {
                ConnectionsFileUpgradeAnswer answer = ConnectionsFileUpgrade.AskToUpgrade(connectionFileName);
                Runtime.MessageCollector.AddMessage(
                    MessageClass.InformationMsg,
                    $"Upgrade of the connections file '{connectionFileName}' to format 3.0: {answer}");
                if (answer == ConnectionsFileUpgradeAnswer.Never)
                {
                    Settings.Default.ConnectionFileNeverUpgrade = ConnectionsFileUpgrade.RememberNever(
                        connectionFileName,
                        Settings.Default.ConnectionFileNeverUpgrade);
                    return;
                }

                decision = answer == ConnectionsFileUpgradeAnswer.UpgradeNow
                    ? ConnectionsFileUpgradeDecision.Upgrade
                    : ConnectionsFileUpgradeDecision.Keep;
            }

            if (decision == ConnectionsFileUpgradeDecision.Upgrade)
            {
                UpgradeConnectionsFile(connectionFileName, model);
            }
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(
                Language.strConnectionsFileUpgradeFailed, ex, MessageBoxKind.UserAction);
        }
    }

    /// <summary>
    /// Upgrades the open 2.9 file to 3.0: a 3.0 file key under the file's password at the 3.0
    /// settings, then a copy of the 2.9 file in the <see cref="ConnectionsFileUpgrade.CopyFolderName"/>
    /// folder, then a save at once. Nothing is upgraded unless the copy has been written, and a save
    /// that fails puts the 2.9 cryptography back, so the next save writes 2.9 as the file on disk is.
    /// </summary>
    /// <returns>Whether the file was saved as 3.0.</returns>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal bool UpgradeConnectionsFile(string connectionFileName, ConnectionTreeModel model)
    {
        lock (s_saveLock)
        {
            IConnectionsFileCryptography? previous = model.FileCryptography;
            if (previous is not ConfVersion29FileCryptography)
            {
                return false;
            }

            // First, as it can refuse the password (broken Unicode no 2.9 password could be checked
            // for); then nothing has been copied.
            ConfVersion30FileCryptography upgraded = ConnectionsFileSaveCryptography.NewConfVersion30(
                model.RootNodes.OfType<RootNodeInfo>().First(),
                ConnectionsFileSaveSettings.FromSettings());
            string copy = ConnectionsFileUpgrade.CopyBeforeUpgrade(connectionFileName);

            model.FileCryptography = upgraded;
            ConnectionsSaveResult result = SaveConnections(
                model, new SaveFilter(), connectionFileName, forceSave: true,
                propertyNameTrigger: "upgrade to format 3.0", byHand: true);
            if (result != ConnectionsSaveResult.Saved)
            {
                model.FileCryptography = previous;
                Runtime.MessageCollector.AddMessage(
                    MessageClass.WarningMsg, Language.strConnectionsFileUpgradeFailed, MessageBoxKind.UserAction);
                return false;
            }

            Runtime.MessageCollector.AddMessage(
                MessageClass.InformationMsg,
                string.Format(CultureInfo.CurrentCulture, Language.strConnectionsFileUpgraded, copy),
                MessageBoxKind.UserAction);
            return true;
        }
    }

    /// <summary>
    /// Applies a change to the 3.0 settings in Options to the open file, if it is 3.0, and saves it:
    /// a new strength re-wraps its key at the new count
    /// (<see cref="ConfVersion30FileCryptography.WithIterations"/>), and a new choice between
    /// full-file and per-value encryption is what the save writes anyway. A file that already
    /// matches is not saved.
    /// </summary>
    /// <param name="newIterations">
    /// The strength, when the user changed it; null otherwise, and then the file keeps its own,
    /// as on every save.
    /// </param>
    public void ApplyConfVersion30Settings(int? newIterations)
    {
        lock (s_saveLock)
        {
            ConnectionTreeModel? model = ConnectionTreeModel;
            string? fileName = ConnectionFileName;
            if (model?.FileCryptography is not ConfVersion30FileCryptography current
                || fileName == null
                || !IsConnectionsFileLoaded)
            {
                return;
            }

            ConfVersion30FileCryptography rewrapped = newIterations == null
                ? current
                : current.WithIterations(ConfVersion30Iterations.ForWriting(newIterations.Value));
            EncryptionScope scope = Settings.Default.ConnectionFilePerValueEncryption
                ? EncryptionScope.PerValue
                : EncryptionScope.FullFile;
            if (ReferenceEquals(rewrapped, current) && current.Profile.Scope == scope)
            {
                return;
            }

            Runtime.MessageCollector.AddMessage(
                MessageClass.InformationMsg,
                $"Saving the connections file at {rewrapped.Profile.KeyDerivationIterations} iterations " +
                $"(was {current.Profile.KeyDerivationIterations}), {scope}");
            model.FileCryptography = rewrapped;
            SaveConnections(
                model, new SaveFilter(), fileName, propertyNameTrigger: "Options > Security", byHand: true);
        }
    }

    /// <summary>
    /// Warns once per session and file that a connections file without a password is only
    /// obfuscated: its key can be computed from the public source (ADR-0051). A box shows it once
    /// per file, remembered across sessions; after that it is only logged (ADR-0065).
    /// </summary>
    /// <remarks>
    /// A file seen encrypted is forgotten, so losing its password is shown again. The file is
    /// remembered by the box, not here: a warning that no box showed, at shutdown or under
    /// <c>--selftest</c>, has not been seen.
    /// </remarks>
    private void WarnIfOnlyObfuscated(ConnectionTreeModel model, string connectionFileName)
    {
        string path = Path.GetFullPath(connectionFileName);
        bool obfuscated = IsOnlyObfuscated(model);
        bool shownBefore;
        lock (_obfuscationWarned)
        {
            shownBefore = RememberedFiles.Contains(Settings.Default.ConnectionFileObfuscationShown, path);
            if (!obfuscated)
            {
                _obfuscationWarned.Remove(path);
                if (shownBefore)
                {
                    Settings.Default.ConnectionFileObfuscationShown =
                        RememberedFiles.Remove(Settings.Default.ConnectionFileObfuscationShown, path);
                }

                return;
            }

            if (!_obfuscationWarned.Add(path))
            {
                return;
            }
        }

        Runtime.MessageCollector.AddMessage(
            new Messages.Message(
                MessageClass.WarningMsg, Language.strConnectionFileObfuscatedWarning)
            {
                BoxKind = shownBefore ? MessageBoxKind.None : MessageBoxKind.Background,
                BoxShown = shownBefore ? null : () => RememberObfuscationShown(path),
            });
    }

    private void RememberObfuscationShown(string path)
    {
        lock (_obfuscationWarned)
        {
            Settings.Default.ConnectionFileObfuscationShown = RememberedFiles.Add(
                Settings.Default.ConnectionFileObfuscationShown, path, MostObfuscatedFilesRemembered);
        }
    }

    /// <summary>
    /// Whether anyone can open the file: a 3.0 file whose only slot is obfuscated, or a 2.9 file
    /// without a password. A 3.0 file opened with a certificate has no password on its root and is
    /// not obfuscated.
    /// </summary>
    internal static bool IsOnlyObfuscated(ConnectionTreeModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (model.FileCryptography is ConfVersion30FileCryptography confVersion30)
        {
            return confVersion30.IsOnlyObfuscated;
        }

        RootNodeInfo? root = model.RootNodes.OfType<RootNodeInfo>()
                                  .FirstOrDefault(node => node.Type == RootNodeType.Connection);
        return root is { Password: false };
    }

    /// <summary>
    /// Warns once per session and certificate, after a save, that a certificate slot's certificate
    /// has expired or been revoked (ADR-0056). The slot still opens the file; the warning asks for
    /// a current certificate to be added.
    /// </summary>
    private void WarnAboutCertificates(ConnectionTreeModel model)
    {
        if (model.FileCryptography is not ConfVersion30FileCryptography confVersion30)
        {
            return;
        }

        foreach (KeySlot slot in confVersion30.Slots.Where(slot => slot.Certificate != null))
        {
            // Not null: filtered above.
            CertificateSlotData certificate = slot.Certificate!;
            lock (_certificatesWarned)
            {
                if (_certificatesWarned.Contains(certificate.Thumbprint))
                {
                    continue;
                }
            }

            CertificateSlotStatus status = CertificateKeySlots.StatusOf(certificate, DateTime.Now);
            if (status == CertificateSlotStatus.Current)
            {
                continue;
            }

            lock (_certificatesWarned)
            {
                if (!_certificatesWarned.Add(certificate.Thumbprint))
                {
                    continue;
                }
            }

            string format = status == CertificateSlotStatus.Expired
                ? Language.strConnectionFileCertificateExpired
                : Language.strConnectionFileCertificateRevoked;
            Runtime.MessageCollector.AddMessage(
                MessageClass.WarningMsg,
                string.Format(CultureInfo.CurrentCulture, format, certificate.Subject, certificate.Thumbprint,
                              certificate.NotAfter),
                MessageBoxKind.Background);
        }
    }

    /// <summary>
    /// Sets, changes or removes the connections file password on <paramref name="root"/> and saves
    /// at once: the one implementation behind the root's property in the config grid and the Key
    /// slots dialog (#466). What the save does with the slots is
    /// <see cref="ConfVersion30FileCryptography.ForSave"/>'s: a new file key (ADR-0052), the
    /// certificate slots wrapped again and a certificate+password slot given the new password or
    /// dropped with it (ADR-0056).
    /// </summary>
    /// <remarks>
    /// Saved now, whether or not "save after every edit" is on: until this save the file on disk
    /// keeps its old protection, or none (#212). The autosave leaves the root's Password flag to
    /// this save (<see cref="SaveConnectionsOnEdit"/>), so it is the only one. Synchronous, so the
    /// file is protected when the change returns; inside a batch it is deferred like any other
    /// save. A failed save leaves the new password on the root, as it always has: the next save
    /// that succeeds writes it.
    /// </remarks>
    /// <param name="root">The connections root, which holds the file password.</param>
    /// <param name="password">The new password; null or empty removes it.</param>
    public ConnectionsSaveResult ChangeFilePassword(RootNodeInfo root, string? password)
    {
        ArgumentNullException.ThrowIfNull(root);

        root.PasswordString = password ?? "";
        return SaveConnections(byHand: true);
    }

    /// <summary>
    /// Changes the open 3.0 file's key slots (ADR-0056) and saves it at once. A failed save puts
    /// the slots back, so what is in memory is what is on disk.
    /// </summary>
    /// <remarks>
    /// A change that leaves no slot needing the password, such as removing the password slot
    /// beside certificate slots, leaves the file without a password, and the root follows: it
    /// shows none, and the save, which takes the password from the root, does not bring the
    /// password slot back (#470). A failed save puts the root's password back with the slots.
    /// Removing the password as such, with the certificate+password slots it takes along, is
    /// <see cref="ChangeFilePassword"/>.
    /// </remarks>
    /// <param name="change">The change; its exceptions reach the caller and change nothing.</param>
    /// <returns>Whether the file was saved; Skipped when no 3.0 file is open.</returns>
    public ConnectionsSaveResult ChangeKeySlots(
        Func<ConfVersion30FileCryptography, ConfVersion30FileCryptography> change)
    {
        ArgumentNullException.ThrowIfNull(change);

        lock (s_saveLock)
        {
            ConnectionTreeModel? model = ConnectionTreeModel;
            string? fileName = ConnectionFileName;
            if (model?.FileCryptography is not ConfVersion30FileCryptography current
                || fileName == null
                || !IsConnectionsFileLoaded)
            {
                return ConnectionsSaveResult.Skipped;
            }

            ConfVersion30FileCryptography changed = change(current);
            RootNodeInfo? root = model.RootNodes.OfType<RootNodeInfo>()
                                      .FirstOrDefault(node => node.Type == RootNodeType.Connection);
            string? forgottenPassword = null;
            // Only when this change took the password away: a password set on the root and not
            // saved yet (see ChangeFilePassword) is not the change's to drop.
            if (root is { Password: true }
                && current.PasswordAvailable
                && changed.PasswordKnown
                && !changed.PasswordAvailable)
            {
                forgottenPassword = root.PasswordString;
                root.PasswordString = "";
            }

            Runtime.MessageCollector.AddMessage(
                MessageClass.InformationMsg,
                $"Saving the connections file with {changed.Slots.Count} key slot(s): " +
                string.Join(", ", changed.Slots.Select(slot => slot.Certificate == null
                    ? KeySlotTypes.NameOf(slot.Type)
                    : $"{KeySlotTypes.NameOf(slot.Type)} {CertificateKeyMethods.NameOf(slot.Certificate.Method)} " +
                      $"{slot.Certificate.Subject} ({slot.Certificate.Thumbprint})")));
            model.FileCryptography = changed;
            ConnectionsSaveResult result = SaveConnections(
                model, new SaveFilter(), fileName, propertyNameTrigger: "key slots", byHand: true);
            if (result != ConnectionsSaveResult.Saved)
            {
                model.FileCryptography = current;
                if (root != null && forgottenPassword != null)
                {
                    root.PasswordString = forgottenPassword;
                }
            }

            return result;
        }
    }

    /// <summary>
    /// When turned on, calls to <see cref="SaveConnections(bool)"/> or
    /// <see cref="SaveConnectionsAsync"/> will not immediately execute.
    /// Instead, they will be deferred until <see cref="EndBatchingSaves"/>
    /// is called.
    /// </summary>
    public void BeginBatchingSaves()
    {
        _batchingSaves = true;
    }

    /// <summary>
    /// Immediately executes a single <see cref="SaveConnections(bool)"/> or
    /// <see cref="SaveConnectionsAsync"/> if one has been requested
    /// since calling <see cref="BeginBatchingSaves"/>.
    /// </summary>
    public void EndBatchingSaves()
    {
        _batchingSaves = false;

        // Reset before saving: a request used to outlive its batch, so every later batch saved
        // again with nothing to save.
        bool saveAsyncRequested = _saveAsyncRequested;
        bool saveRequested = _saveRequested;
        _saveAsyncRequested = false;
        _saveRequested = false;

        if (saveAsyncRequested)
        {
            SaveConnectionsAsync();
        }
        else if (saveRequested)
        {
            SaveConnections();
        }
    }

    /// <summary>
    /// All calls to <see cref="SaveConnections(bool)"/> or <see cref="SaveConnectionsAsync"/>
    /// will be deferred until the returned <see cref="DisposableAction"/> is disposed.
    /// Once disposed, this will immediately executes a single <see cref="SaveConnections(bool)"/>
    /// or <see cref="SaveConnectionsAsync"/> if one has been requested.
    /// Place this call in a 'using' block to represent a batched saving context.
    /// </summary>
    /// <returns></returns>
    public DisposableAction BatchedSavingContext()
    {
        return new DisposableAction(BeginBatchingSaves, EndBatchingSaves);
    }

    /// <summary>
    /// Saves the currently loaded <see cref="ConnectionTreeModel"/> with
    /// no <see cref="SaveFilter"/>.
    /// </summary>
    /// <param name="byHand">Whether the user asked for this save, so that a failure is always shown.</param>
    /// <returns>Whether the file was written; see <see cref="ConnectionsSaveResult"/>.</returns>
    public ConnectionsSaveResult SaveConnections(bool byHand = false)
    {
        // Both are set together by the first load, so there is nothing to save before it.
        if (ConnectionFileName == null)
        {
            string? unreadableFile = _unreadableFile;
            if (unreadableFile != null)
            {
                ReportSaveSkippedWithoutFile(unreadableFile, "save", byHand);
            }

            return ConnectionsSaveResult.Skipped;
        }

        return SaveConnections(ConnectionTreeModel, new SaveFilter(), ConnectionFileName, byHand: byHand);
    }

    /// <summary>
    /// File &gt; Save As: saves the loaded connections to <paramref name="connectionFileName"/>
    /// and makes that file the one the application starts with.
    /// </summary>
    /// <remarks>
    /// The startup file switches only when the save wrote the file. It used to switch whatever
    /// the outcome, so a Save As that failed - a read-only file, a folder the user may not write
    /// to, a full disk - left later saves going to the old file while the next start opened the
    /// new one: a file that was not there, or a different one that loaded silently.
    /// </remarks>
    /// <returns>What the save did.</returns>
    public ConnectionsSaveResult SaveConnectionsAs(string connectionFileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionFileName);

        // Running without a file, Save As is the way to a file of one's own (#463): the model
        // belongs to no file, so it is written although none is loaded - but never over the file
        // that could not be read, which the save below refuses.
        bool runningWithoutFile = IsRunningWithoutFile;
        ConnectionsSaveResult result = SaveConnections(
            ConnectionTreeModel, new SaveFilter(), connectionFileName, forceSave: runningWithoutFile,
            propertyNameTrigger: "Save As", byHand: true);
        if (result == ConnectionsSaveResult.Saved)
        {
            if (runningWithoutFile)
            {
                IsConnectionsFileLoaded = true;
                Interlocked.Exchange(ref _skippedSaveLogged, 0);
                _unreadableFile = null;
                WatchEditsWithoutFile(null);
                Runtime.MessageCollector.AddMessage(
                    MessageClass.InformationMsg,
                    $"No longer running without a connections file: saved as '{connectionFileName}'");
            }

            UpdateCustomConsPathSetting(connectionFileName);
        }

        return result;
    }

    /// <summary>
    /// Saves the given <see cref="ConnectionTreeModel"/>.
    /// </summary>
    /// <param name="connectionTreeModel"></param>
    /// <param name="saveFilter"></param>
    /// <param name="connectionFileName"></param>
    /// <param name="forceSave">Bypasses safety checks that prevent saving if a connection file isn't loaded.</param>
    /// <param name="propertyNameTrigger">
    /// Optional. The name of the property that triggered
    /// this save.
    /// </param>
    /// <param name="byHand">Whether the user asked for this save, so that a failure is always shown.</param>
    /// <returns>
    /// Whether the file was written. A caller that goes on to something that depends on the
    /// save - Save As switching the startup file, "save first", the exit - stops on
    /// <see cref="ConnectionsSaveResult.Failed"/>. The failure has already been reported here.
    /// </returns>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    public ConnectionsSaveResult SaveConnections(
        ConnectionTreeModel? connectionTreeModel,
        SaveFilter saveFilter,
        string connectionFileName,
        bool forceSave = false,
        string propertyNameTrigger = "",
        bool byHand = false)
    {
        if (connectionTreeModel == null)
        {
            return ConnectionsSaveResult.Skipped;
        }

        // Before forceSave is looked at: nothing may write the file that could not be read (#463).
        if (RefusesToWrite(connectionFileName, propertyNameTrigger))
        {
            return ConnectionsSaveResult.Failed;
        }

        if (!forceSave && !IsConnectionsFileLoaded)
        {
            // Logged, not shown: autosave runs after every edit, so this says it once until a
            // file is loaded. Without it, a cleared mark lost every later edit without a trace.
            if (Interlocked.Exchange(ref _skippedSaveLogged, 1) == 0)
            {
                Runtime.MessageCollector.AddMessage(
                    MessageClass.WarningMsg,
                    $"Save skipped: no connections file is loaded (target: '{connectionFileName}', "
                    + $"trigger: '{propertyNameTrigger}')");
            }

            return ConnectionsSaveResult.Skipped;
        }

        if (_batchingSaves)
        {
            _saveRequested = true;
            return ConnectionsSaveResult.Deferred;
        }

        // Every save writes under the lock, not only the autosave threads. A save on the UI thread
        // - at exit, Open Connection File's "save first", Save As - used to write the same file at the same
        // time as an autosave, and an autosave that started before the last edit could finish
        // after the exit save and leave the file without that edit. The autosave thread already
        // holds the lock when it gets here; Monitor is re-entrant.
        // The UI thread can wait here, so nothing below may wait for the UI thread: the saver
        // only serialises and writes files, the ConnectionsSaved handler prunes backup files,
        // and the message box writer posts to the UI thread rather than sends (MessageBoxWriter).
        lock (s_saveLock)
        {
            try
            {
                // Debug: this fires on every save, and the result line below is the one that says
                // anything a reader did not already know.
                Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg, "Saving connections...");
                var stopwatch = Stopwatch.StartNew();

                var saver = new XmlConnectionsSaver(connectionFileName, saveFilter);
                saver.Save(connectionTreeModel, propertyNameTrigger);

                Interlocked.Exchange(ref _lastSaveFailed, 0);
                ConnectionFileName = connectionFileName;
                RaiseConnectionsSavedEvent(connectionTreeModel, connectionFileName);
                WarnIfOnlyObfuscated(connectionTreeModel, connectionFileName);
                WarnAboutCertificates(connectionTreeModel);
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg,
                    $"Successfully saved connections in {stopwatch.ElapsedMilliseconds} ms (trigger: '"
                    + $"{propertyNameTrigger}')");
                return ConnectionsSaveResult.Saved;
            }
            catch (Exception ex)
            {
                // Autosave runs after every edit, so a failure that persists - a read-only or
                // locked file, a full disk - would otherwise put the same box up after every edit.
                // The first failure in a row is shown; the rest are logged only, until a save
                // succeeds again. A save by hand always answers the user who asked for it.
                bool alreadyFailing = Interlocked.Exchange(ref _lastSaveFailed, 1) == 1;
                Runtime.MessageCollector?.AddExceptionMessage(
                    string.Format(
                        CultureInfo.CurrentCulture,
                        Language.strConnectionsFileCouldNotSaveAs,
                        connectionFileName),
                    ex,
                    alreadyFailing && !byHand ? MessageBoxKind.None : SaveBox(byHand));
                return ConnectionsSaveResult.Failed;
            }
        }
    }

    /// <summary>
    /// Save the currently loaded connections asynchronously
    /// </summary>
    /// <param name="propertyNameTrigger">
    /// Optional. The name of the property that triggered
    /// this save.
    /// </param>
    /// <param name="byHand">Whether the user asked for this save, so that a failure is always shown.</param>
    public void SaveConnectionsAsync(string propertyNameTrigger = "", bool byHand = false)
    {
        if (_batchingSaves)
        {
            _saveAsyncRequested = true;
            return;
        }

        var t = new Thread(() =>
        {
            lock (s_saveLock)
            {
                if (ConnectionFileName == null)
                {
                    string? unreadableFile = _unreadableFile;
                    if (unreadableFile != null)
                    {
                        ReportSaveSkippedWithoutFile(unreadableFile, propertyNameTrigger, byHand);
                    }

                    return;
                }

                SaveConnections(
                    ConnectionTreeModel,
                    new SaveFilter(),
                    ConnectionFileName,
                    propertyNameTrigger: propertyNameTrigger,
                    byHand: byHand);
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    public static string GetStartupConnectionFileName()
    {
        return Settings.Default.LoadConsFromCustomLocation == false
            ? GetDefaultStartupConnectionFileName()
            : Settings.Default.CustomConsPath;
    }

    public static string GetDefaultStartupConnectionFileName()
    {
        string appDataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            // Not null: ProductName reads [AssemblyProduct] first, and Properties/AssemblyInfo.cs sets it.
            Application.ProductName!,
            ConnectionsFileInfo.DefaultConnectionsFile);
        return File.Exists(appDataPath) ? appDataPath : GetConnectionFileNameNextToExecutable();
    }

    private static void UpdateCustomConsPathSetting(string filename)
    {
        if (filename == GetDefaultStartupConnectionFileName())
        {
            Settings.Default.LoadConsFromCustomLocation = false;
        }
        else
        {
            Settings.Default.LoadConsFromCustomLocation = true;
            Settings.Default.CustomConsPath = filename;
        }
    }

    private static string GetConnectionFileNameNextToExecutable()
    {
        return Path.Combine(ConnectionsFileInfo.DefaultConnectionsPath, ConnectionsFileInfo.DefaultConnectionsFile);
    }

    #region Events
    public event EventHandler<ConnectionsLoadedEventArgs>? ConnectionsLoaded;
    public event EventHandler<ConnectionsSavedEventArgs>? ConnectionsSaved;

    private void RaiseConnectionsLoadedEvent(ConnectionTreeModel? previousTreeModel, ConnectionTreeModel newTreeModel,
        string newSourcePath)
    {
        ConnectionsLoaded?.Invoke(this, new ConnectionsLoadedEventArgs(
            previousTreeModel,
            newTreeModel,
            newSourcePath));
    }

    private void RaiseConnectionsSavedEvent(ConnectionTreeModel modelThatWasSaved, string connectionFileName)
    {
        ConnectionsSaved?.Invoke(this, new ConnectionsSavedEventArgs(modelThatWasSaved, connectionFileName));
    }
    #endregion
}
