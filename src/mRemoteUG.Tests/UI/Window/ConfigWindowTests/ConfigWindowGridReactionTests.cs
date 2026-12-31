using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

using mRemoteUG.App;
using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Container;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Controls.FilteredPropertyGrid;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Window.ConfigWindowTests;

/// <summary>
/// How the Config window answers an edit in its grid beyond the edited value: the properties it
/// shows, the host status check, the file password; and its context menu's Reset and help text.
/// </summary>
/// <remarks>
/// Edits are raised as <see cref="ConfigWindowEditSideEffectTests"/> raises them: the test writes
/// the new value, as the grid would have, then calls the window's handler with an item of its own.
/// </remarks>
[TestFixture]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ConfigWindowGridReactionTests
{
    private sealed class EditedItem(string label, PropertyDescriptor? descriptor = null) : GridItem
    {
        public override GridItemCollection GridItems => GridItemCollection.Empty;

        public override GridItemType GridItemType => GridItemType.Property;

        public override string? Label { get; } = label;

        public override GridItem? Parent => null;

        public override PropertyDescriptor? PropertyDescriptor { get; } = descriptor;

        public override object? Value => null;

        public override bool Select() => false;
    }

    private LoadedConfigWindow _window = null!;
    private bool _originalShowConfigHelpText;

    [SetUp]
    public void SetUp()
    {
        _originalShowConfigHelpText = Settings.Default.ShowConfigHelpText;
        _window = new LoadedConfigWindow();
    }

    [TearDown]
    public void TearDown()
    {
        _window.Dispose();
        Settings.Default.ShowConfigHelpText = _originalShowConfigHelpText;
    }

    /// <summary>
    /// An RDP connection switched to SSH stops offering the RDP settings at once, not only after
    /// it is selected again.
    /// </summary>
    [Test]
    public void ChangingTheProtocolHidesTheSettingsTheNewOneDoesNotHave()
    {
        ConnectionInfo connection = Selected(new ConnectionInfo { Protocol = ProtocolType.RDP });
        Assume.That(_window.VisibleObjectProperties, Does.Contain(nameof(ConnectionInfo.RedirectDiskDrives)),
                    "The premise: an RDP connection shows its drive redirection.");
        connection.Protocol = ProtocolType.SSH2;

        Edit(Language.strPropertyNameProtocol);

        Assert.That(_window.VisibleObjectProperties,
                    Does.Not.Contain(nameof(ConnectionInfo.RedirectDiskDrives))
                        .And.Not.Contain(nameof(ConnectionInfo.RDGatewayUsageMethod)));
    }

    /// <summary>
    /// A connection switched to RDP offers the RDP settings at once.
    /// </summary>
    [Test]
    public void ChangingTheProtocolToRdpShowsItsSettings()
    {
        ConnectionInfo connection = Selected(new ConnectionInfo { Protocol = ProtocolType.SSH2 });
        Assume.That(_window.VisibleObjectProperties, Does.Not.Contain(nameof(ConnectionInfo.RedirectDiskDrives)),
                    "The premise: an SSH connection hides drive redirection.");
        connection.Protocol = ProtocolType.RDP;

        Edit(Language.strPropertyNameProtocol);

        Assert.That(_window.VisibleObjectProperties, Does.Contain(nameof(ConnectionInfo.RedirectDiskDrives)));
    }

    /// <summary>
    /// A new address gets its own status check; the mark of the old address is stale.
    /// </summary>
    [Test]
    public async Task EditingTheAddressStartsAHostStatusCheck()
    {
        ConnectionInfo connection = await SelectedWithNoCheckPending();
        Image? markBefore = _window.HostStatusImage;
        connection.Hostname = "server.example";

        Edit(Language.strPropertyNameAddress);

        Assert.Multiple(() =>
        {
            Assert.That(_window.IsHostStatusPending, Is.True, "No check was started for the new address.");
            Assert.That(_window.HostStatusImage, Is.Not.SameAs(markBefore),
                        "The mark of the old address still shows.");
        });
    }

    /// <summary>
    /// Only the address decides whether the host is up: no other edit starts a check.
    /// </summary>
    [TestCaseSource(nameof(LabelsOtherThanTheAddress))]
    public async Task EditingAnythingButTheAddressStartsNoHostStatusCheck(string label)
    {
        await SelectedWithNoCheckPending();
        Image? markBefore = _window.HostStatusImage;

        Edit(label);

        Assert.Multiple(() =>
        {
            Assert.That(_window.IsHostStatusPending, Is.False);
            Assert.That(_window.HostStatusImage, Is.SameAs(markBefore));
        });
    }

    /// <summary>
    /// A new icon shows on the toolbar at once.
    /// </summary>
    [Test]
    public void EditingTheIconShowsTheNewOneOnTheToolbar()
    {
        string[] icons = ConnectionIcon.Icons;
        Assume.That(icons, Has.Length.GreaterThan(1), "The premise: there are two icons to choose from.");
        ConnectionInfo connection = Selected(new ConnectionInfo { Icon = icons[0] });
        Image? iconBefore = _window.IconImage;
        Assume.That(iconBefore, Is.Not.Null, "The premise: the toolbar shows the connection's icon.");
        connection.Icon = icons[1];

        Edit(Language.strPropertyNameIcon);

        Assert.That(_window.IconImage, Is.Not.Null.And.Not.SameAs(iconBefore));
    }

    private static IEnumerable<TestCaseData> LabelsOtherThanTheAddress()
    {
        yield return new TestCaseData(Language.strPropertyNameName).SetName("A rename starts no host status check");
        yield return new TestCaseData(Language.strPropertyNameProtocol)
            .SetName("A protocol change starts no host status check");
        yield return new TestCaseData(Language.strPropertyNameIcon).SetName("A new icon starts no host status check");
        yield return new TestCaseData("Username").SetName("Another property starts no host status check");
    }

    /// <summary>
    /// Reset is offered only on a property that has a value to go back to: the root's name, once
    /// it differs from the default one.
    /// </summary>
    [Test]
    public void ResetIsEnabledOnAPropertyThatCanGoBackToItsDefault()
    {
        _window.SelectedTreeNode = new RootNodeInfo(RootNodeType.Connection) { Name = "Renamed" };
        SelectGridItem(nameof(RootNodeInfo.Name));

        OpenContextMenu();

        Assert.That(MenuItem("_propertyGridContextMenuReset").Enabled, Is.True);
    }

    [Test]
    public void ResetIsDisabledOnAPropertyAlreadyAtItsDefault()
    {
        var root = new RootNodeInfo(RootNodeType.Connection);
        _window.SelectedTreeNode = root;
        SelectGridItem(nameof(RootNodeInfo.Name));
        MenuItem("_propertyGridContextMenuReset").Enabled = true;

        OpenContextMenu();

        Assert.That(MenuItem("_propertyGridContextMenuReset").Enabled, Is.False);
    }

    /// <summary>
    /// A category row has no value at all, so there is nothing to reset.
    /// </summary>
    [Test]
    public void ResetIsDisabledOnACategory()
    {
        _window.SelectedTreeNode = new RootNodeInfo(RootNodeType.Connection) { Name = "Renamed" };
        GridItem name = SelectGridItem(nameof(RootNodeInfo.Name));
        GridItem category = name.Parent ?? throw new AssertionException("The name has no category row.");
        Assume.That(category.GridItemType, Is.EqualTo(GridItemType.Category));
        category.Select();
        Assume.That(Grid().SelectedGridItem, Is.SameAs(category), "The category row could not be selected.");
        MenuItem("_propertyGridContextMenuReset").Enabled = true;

        OpenContextMenu();

        Assert.That(MenuItem("_propertyGridContextMenuReset").Enabled, Is.False);
    }

    /// <summary>
    /// The menu shows the help text setting as it is saved, whatever the item said before.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public void TheMenuShowsTheSavedHelpTextSetting(bool saved)
    {
        // Checking the item saves the setting, so the setting is put back after it.
        MenuItem("_propertyGridContextMenuShowHelpText").Checked = !saved;
        Settings.Default.ShowConfigHelpText = saved;

        OpenContextMenu();

        Assert.That(MenuItem("_propertyGridContextMenuShowHelpText").Checked, Is.EqualTo(saved));
    }

    /// <summary>
    /// Show Help Text turns the description pane on and off, and the choice is kept for the next
    /// start.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public void ShowHelpTextTogglesThePaneAndSavesTheChoice(bool shownBefore)
    {
        Settings.Default.ShowConfigHelpText = shownBefore;
        OpenContextMenu();

        MenuItem("_propertyGridContextMenuShowHelpText").PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(Settings.Default.ShowConfigHelpText, Is.EqualTo(!shownBefore));
            Assert.That(Grid().HelpVisible, Is.EqualTo(!shownBefore));
            Assert.That(MenuItem("_propertyGridContextMenuShowHelpText").Checked, Is.EqualTo(!shownBefore));
        });
    }

    /// <returns>
    /// <paramref name="connection"/>, in a folder and shown in the grid. It inherits nothing, so
    /// what it shows depends on its own protocol only.
    /// </returns>
    private ConnectionInfo Selected(ConnectionInfo connection)
    {
        connection.Inheritance.TurnOffInheritanceCompletely();
        new ContainerInfo().AddChild(connection);
        _window.SelectedTreeNode = connection;
        Assume.That(_window.GridObject, Is.SameAs(connection), "The grid does not show the connection.");
        return connection;
    }

    /// <summary>
    /// A connection without an address, shown in the grid, whose status check has run: with no
    /// address it answers at once, without the network.
    /// </summary>
    private async Task<ConnectionInfo> SelectedWithNoCheckPending()
    {
        ConnectionInfo connection = Selected(new ConnectionInfo { Hostname = "" });
        await _window.CheckHostStatusAsync();
        Assume.That(_window.IsHostStatusPending, Is.False, "The premise: no check is pending.");
        return connection;
    }

    private void Edit(string label, PropertyDescriptor? descriptor = null) =>
        _window.PGrid_PropertyValueChanged(
            null, new PropertyValueChangedEventArgs(new EditedItem(label, descriptor), null));

    private FilteredPropertyGrid Grid() => _window.Controls.OfType<FilteredPropertyGrid>().Single();

    private ToolStripMenuItem MenuItem(string name) =>
        _window.PropertyGridContextMenu.Items.OfType<ToolStripMenuItem>().Single(i => i.Name == name);

    private void OpenContextMenu() => _window.PropertyGridContextMenu_Opening(null, new CancelEventArgs());

    /// <summary>Selects the grid's row for <paramref name="propertyName"/>, as a click on it would.</summary>
    private GridItem SelectGridItem(string propertyName)
    {
        FilteredPropertyGrid grid = Grid();
        GridItem? top = grid.SelectedGridItem;
        Assume.That(top, Is.Not.Null, "The grid has no rows to select.");
        while (top!.Parent != null)
        {
            top = top.Parent;
        }

        GridItem item = Descendants(top).FirstOrDefault(i => i.PropertyDescriptor?.Name == propertyName)
                        ?? throw new AssertionException($"The grid has no row for {propertyName}.");
        item.Select();
        Assume.That(grid.SelectedGridItem, Is.SameAs(item), $"The row for {propertyName} could not be selected.");
        return item;
    }

    private static IEnumerable<GridItem> Descendants(GridItem item) =>
        item.GridItems.Cast<GridItem>().SelectMany(child => Descendants(child).Prepend(child));
}

/// <summary>
/// Turning the file password off in the grid saves the file without one, at once. Turning it on
/// asks for the password in a dialog, so only this direction runs without a person.
/// </summary>
/// <remarks>
/// The window saves through the process-wide <see cref="Runtime.ConnectionsService"/>, so the test
/// gives it a model and a file of its own and puts back what it had afterwards.
/// </remarks>
[TestFixture]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ConfigWindowRootPasswordTests
{
    private sealed class EditedItem(PropertyDescriptor descriptor) : GridItem
    {
        public override GridItemCollection GridItems => GridItemCollection.Empty;

        public override GridItemType GridItemType => GridItemType.Property;

        public override string? Label => PropertyDescriptor.DisplayName;

        public override GridItem? Parent => null;

        public override PropertyDescriptor PropertyDescriptor { get; } = descriptor;

        public override object? Value => null;

        public override bool Select() => false;
    }

    private LoadedConfigWindow _window = null!;
    private ConnectionTreeModel? _originalModel;
    private string? _originalFileName;
    private bool _originalLoaded;
    private string _connectionsFile = null!;
    private RootNodeInfo _root = null!;

    [SetUp]
    public void SetUp()
    {
        ConnectionsService service = Runtime.ConnectionsService;
        _originalModel = service.ConnectionTreeModel;
        _originalFileName = service.ConnectionFileName;
        _originalLoaded = service.IsConnectionsFileLoaded;

        _connectionsFile = FileTestHelpers.NewTempFilePath(".xml");
        _root = new RootNodeInfo(RootNodeType.Connection) { PasswordString = "old" };
        var model = new ConnectionTreeModel();
        model.AddRootNode(_root);
        service.ConnectionTreeModel = model;
        service.ConnectionFileName = _connectionsFile;
        service.IsConnectionsFileLoaded = true;
        service.SaveConnections();

        _window = new LoadedConfigWindow();
    }

    [TearDown]
    public void TearDown()
    {
        _window.Dispose();
        ConnectionsService service = Runtime.ConnectionsService;
        lock (ConnectionsService.SaveLockForTests)
        {
            service.ConnectionTreeModel = _originalModel;
            service.ConnectionFileName = _originalFileName;
            service.IsConnectionsFileLoaded = _originalLoaded;
        }

        FileTestHelpers.DeleteDirectory(Path.GetDirectoryName(_connectionsFile));
    }

    [Test]
    public void TurningThePasswordOffInTheGridSavesTheFileWithoutOne()
    {
        Assume.That(AskedForAPassword(), Is.True, "The premise: the file is protected.");
        _window.SelectedTreeNode = _root;
        _root.Password = false;

        Edit(nameof(RootNodeInfo.Password));

        Assert.That(AskedForAPassword(), Is.False, "The file on disk still asks for a password.");
    }

    /// <summary>
    /// A connection's own password is not the file's: changing it neither touches the file
    /// password nor fails.
    /// </summary>
    [Test]
    public void EditingAConnectionsPasswordLeavesTheFilePasswordAlone()
    {
        var connection = new ConnectionInfo { Name = "connection" };
        _root.AddChild(connection);
        _window.SelectedTreeNode = connection;
        connection.Password = "connection secret";
        using var recorder = new MessageRecorder();

        Edit(connection, nameof(ConnectionInfo.Password));
        bool fileStillProtected = AskedForAPassword();

        Assert.Multiple(() =>
        {
            Assert.That(recorder.Messages.Where(m => m.Class == MessageClass.ErrorMsg), Is.Empty);
            Assert.That(fileStillProtected, Is.True, "The file lost its password.");
        });
    }

    /// <summary>
    /// Renaming the root leaves the file password as it is: only the Password row changes it.
    /// </summary>
    [Test]
    public void EditingAnotherRootPropertyLeavesThePasswordAlone()
    {
        _window.SelectedTreeNode = _root;
        _root.Password = false;

        Edit(nameof(RootNodeInfo.Name));

        Assert.That(AskedForAPassword(), Is.True, "The file lost its password.");
    }

    private void Edit(string propertyName) => Edit(_root, propertyName);

    private void Edit(object edited, string propertyName)
    {
        PropertyDescriptor descriptor = TypeDescriptor.GetProperties(edited)[propertyName]
                                        ?? throw new AssertionException($"{edited} has no {propertyName}.");
        _window.PGrid_PropertyValueChanged(null, new PropertyValueChangedEventArgs(new EditedItem(descriptor), null));
    }

    /// <summary>Whether opening the file on disk asks for a password.</summary>
    private bool AskedForAPassword()
    {
        bool asked = false;
        var deserializer = new XmlConnectionsDeserializer(() =>
        {
            asked = true;
            return "old";
        });

        string xml;
        lock (ConnectionsService.SaveLockForTests)
        {
            xml = File.ReadAllText(_connectionsFile);
        }

        Assume.That(deserializer.Deserialize(xml), Is.Not.Null, "The file did not load.");
        return asked;
    }
}
