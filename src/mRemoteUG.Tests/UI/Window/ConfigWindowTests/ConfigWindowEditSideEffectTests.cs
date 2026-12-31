using System.ComponentModel;
using System.Configuration;
using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Container;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Window.ConfigWindowTests;

/// <summary>
/// What an edit in the Config window's grid changes besides the property edited: the port after
/// a protocol change, the host name after a rename, and the saved defaults.
/// </summary>
/// <remarks>
/// A grid raises <c>PropertyValueChanged</c> only for an edit made through its own editors, so
/// the tests raise the window's handler with an item of their own, labelled as the grid labels
/// the property. The grid has already written the new value by then; the tests set it first.
/// </remarks>
[TestFixture]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ConfigWindowEditSideEffectTests
{
    private sealed class EditedItem(string label) : GridItem
    {
        public override GridItemCollection GridItems => GridItemCollection.Empty;

        public override GridItemType GridItemType => GridItemType.Property;

        public override string? Label { get; } = label;

        public override GridItem? Parent => null;

        public override PropertyDescriptor? PropertyDescriptor => null;

        public override object? Value => null;

        public override bool Select() => false;
    }

    private LoadedConfigWindow _window = null!;
    private bool _originalSetHostnameLikeDisplayName;
    private string _originalDefaultUsername = "";
    private bool _originalDefaultInheritsUsername;

    /// <summary>
    /// Every saved default, connection and inheritance: saving the defaults writes them all, and
    /// a new connection takes its values from them, so one left changed breaks later tests.
    /// </summary>
    private Dictionary<string, object?> _originalSavedDefaults = [];

    [SetUp]
    public void SetUp()
    {
        _originalSetHostnameLikeDisplayName = Settings.Default.SetHostnameLikeDisplayName;
        _originalDefaultUsername = DefaultConnectionInfo.Instance.Username;
        _originalDefaultInheritsUsername = DefaultConnectionInheritance.Instance.Username;
        _originalSavedDefaults = Settings.Default.Properties.Cast<SettingsProperty>()
                                         .Select(p => p.Name)
                                         .Where(n => n.StartsWith("ConDefault", StringComparison.Ordinal)
                                                     || n.StartsWith("InhDefault", StringComparison.Ordinal))
                                         .ToDictionary(n => n, n => (object?)Settings.Default[n]);
        _window = new LoadedConfigWindow();
    }

    [TearDown]
    public void TearDown()
    {
        _window.Dispose();
        Settings.Default.SetHostnameLikeDisplayName = _originalSetHostnameLikeDisplayName;
        DefaultConnectionInfo.Instance.Username = _originalDefaultUsername;
        DefaultConnectionInheritance.Instance.Username = _originalDefaultInheritsUsername;
        foreach ((string name, object? value) in _originalSavedDefaults)
        {
            Settings.Default[name] = value;
        }
    }

    /// <summary>
    /// An RDP connection switched to SSH must not keep trying port 3389.
    /// </summary>
    [TestCase(ProtocolType.SSH2, 22)]
    [TestCase(ProtocolType.RDP, 3389)]
    public void ChangingTheProtocolSetsItsDefaultPort(ProtocolType protocol, int expectedPort)
    {
        ConnectionInfo connection = Selected(new ConnectionInfo { Port = 4711 });
        connection.Protocol = protocol;

        Edit(Language.strPropertyNameProtocol);

        Assert.That(connection.Port, Is.EqualTo(expectedPort));
    }

    [Test]
    public void EditingAnotherPropertyKeepsThePort()
    {
        ConnectionInfo connection = Selected(new ConnectionInfo { Protocol = ProtocolType.SSH2, Port = 4711 });

        Edit(Language.strPropertyNameName);

        Assert.That(connection.Port, Is.EqualTo(4711));
    }

    [TestCase(true, "srv01", TestName = "A rename copies the name to the host name when the setting is on")]
    [TestCase(false, "old-host", TestName = "A rename leaves the host name alone when the setting is off")]
    public void RenamingFollowsTheHostnameSetting(bool setHostnameLikeDisplayName, string expectedHostname)
    {
        Settings.Default.SetHostnameLikeDisplayName = setHostnameLikeDisplayName;
        ConnectionInfo connection = Selected(new ConnectionInfo { Hostname = "old-host" });
        connection.Name = "srv01";

        Edit(Language.strPropertyNameName);

        Assert.That(connection.Hostname, Is.EqualTo(expectedHostname));
    }

    /// <summary>
    /// Clearing the name does not clear the host name with it.
    /// </summary>
    [Test]
    public void AnEmptyNameIsNotCopiedToTheHostName()
    {
        Settings.Default.SetHostnameLikeDisplayName = true;
        ConnectionInfo connection = Selected(new ConnectionInfo { Hostname = "old-host" });
        connection.Name = "";

        Edit(Language.strPropertyNameName);

        Assert.That(connection.Hostname, Is.EqualTo("old-host"));
    }

    [Test]
    public void EditingTheDefaultConnectionSavesItToTheSettings()
    {
        _window.SelectedTreeNode = new RootNodeInfo(RootNodeType.Connection);
        _window.ClickView(ConfigToolbarButtons.DefaultProperties);
        Assume.That(_window.GridObject, Is.SameAs(DefaultConnectionInfo.Instance),
                    "The grid does not show the default connection.");
        DefaultConnectionInfo.Instance.Username = "edited-default-user";

        Edit("Username");

        Assert.That(Settings.Default.ConDefaultUsername, Is.EqualTo("edited-default-user"));
    }

    [Test]
    public void EditingAConnectionDoesNotTouchTheSavedDefaults()
    {
        Settings.Default.ConDefaultUsername = "saved-default-user";
        DefaultConnectionInfo.Instance.Username = "unsaved-default-user";
        ConnectionInfo connection = Selected(new ConnectionInfo());
        connection.Username = "someone";

        Edit("Username");

        Assert.That(Settings.Default.ConDefaultUsername, Is.EqualTo("saved-default-user"));
    }

    [Test]
    public void EditingTheDefaultInheritanceSavesItToTheSettings()
    {
        bool edited = !Settings.Default.InhDefaultUsername;
        _window.SelectedTreeNode = new RootNodeInfo(RootNodeType.Connection);
        _window.ClickView(ConfigToolbarButtons.DefaultInheritance);
        Assume.That(_window.GridObject, Is.SameAs(DefaultConnectionInheritance.Instance),
                    "The grid does not show the default inheritance.");
        DefaultConnectionInheritance.Instance.Username = edited;

        Edit("Username");

        Assert.That(Settings.Default.InhDefaultUsername, Is.EqualTo(edited));
    }

    /// <summary>
    /// An edit to a connection's own inheritance is the connection's, not the defaults'.
    /// </summary>
    [Test]
    public void EditingAConnectionsInheritanceDoesNotTouchTheSavedDefaults()
    {
        bool saved = Settings.Default.InhDefaultUsername;
        DefaultConnectionInheritance.Instance.Username = !saved;
        ConnectionInfo connection = Selected(new ConnectionInfo());
        _window.ClickView(ConfigToolbarButtons.Inheritance);
        Assume.That(_window.GridObject, Is.SameAs(connection.Inheritance),
                    "The grid does not show the connection's inheritance.");

        Edit("Username");

        Assert.That(Settings.Default.InhDefaultUsername, Is.EqualTo(saved));
    }

    /// <returns>
    /// <paramref name="connection"/>, in a folder and shown in the grid. It inherits nothing, so
    /// its port and host name are its own, whatever the default inheritance is.
    /// </returns>
    private ConnectionInfo Selected(ConnectionInfo connection)
    {
        connection.Inheritance.TurnOffInheritanceCompletely();
        new ContainerInfo().AddChild(connection);
        _window.SelectedTreeNode = connection;
        Assume.That(_window.GridObject, Is.SameAs(connection), "The grid does not show the connection.");
        return connection;
    }

    private void Edit(string label) =>
        _window.PGrid_PropertyValueChanged(null, new PropertyValueChangedEventArgs(new EditedItem(label), null));
}
