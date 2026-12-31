namespace mRemoteUG.Config.Connections;

/// <summary>The settings a save of the connections file reads, in one value so a test can give them.</summary>
/// <param name="Format">The ConfVersion a new file is written in: "2.9" (the default until #326) or "3.0".</param>
/// <param name="Iterations29">2.9's PBKDF2-HMAC-SHA1 count.</param>
/// <param name="FullFile29">Whether a 2.9 file encrypts the document as well.</param>
/// <param name="Iterations30">The PBKDF2-HMAC-SHA512 count of a new 3.0 password slot.</param>
/// <param name="PerValue30">Whether a 3.0 file encrypts only the passwords; the default is the whole document.</param>
internal sealed record ConnectionsFileSaveSettings(
    string Format,
    int Iterations29,
    bool FullFile29,
    int Iterations30,
    bool PerValue30)
{
    public static ConnectionsFileSaveSettings FromSettings()
    {
        mRemoteUG.Settings settings = mRemoteUG.Settings.Default;
        return new ConnectionsFileSaveSettings(
            settings.ConnectionFileFormat,
            settings.EncryptionKeyDerivationIterations,
            settings.EncryptCompleteConnectionsFile,
            settings.ConnectionFileKdfIterations,
            settings.ConnectionFilePerValueEncryption);
    }
}
