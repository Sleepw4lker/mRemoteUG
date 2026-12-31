using mRemoteUG.Config.DataProviders;
using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Security;
using mRemoteUG.Tools;
using mRemoteUG.Tree;

namespace mRemoteUG.Config.Connections;

public class XmlConnectionsLoader
{
    private readonly string _connectionFilePath;

    public XmlConnectionsLoader(string connectionFilePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionFilePath);

        if (!File.Exists(connectionFilePath))
        {
            throw new FileNotFoundException($"{connectionFilePath} does not exist");
        }

        _connectionFilePath = connectionFilePath;
    }

    /// <summary>Where a certificate slot finds its certificate; a test gives its own (ADR-0056).</summary>
    internal ICertificateSource CertificateSource { get; set; } = CurrentUserCertificateSource.Instance;

    /// <summary>
    /// Asks for the file's password, given the file; null or empty when the user cancels. A test
    /// gives its own, as the real prompt is a modal form.
    /// </summary>
    internal Func<string, string?> AskForPassword { get; set; } =
        connectionFilePath => MiscTools.PasswordDialog(connectionFilePath, false);

    /// <returns>The loaded connections, or null when the file's password was not given.</returns>
    public ConnectionTreeModel? Load()
    {
        var dataProvider = new FileDataProvider(_connectionFilePath);
        string xmlString = dataProvider.Load();
        var deserializer = new XmlConnectionsDeserializer(PromptForPassword, _connectionFilePath)
        {
            CertificateSource = CertificateSource
        };
        return deserializer.Deserialize(xmlString);
    }

    private string? PromptForPassword()
    {
        return AskForPassword(_connectionFilePath);
    }
}
