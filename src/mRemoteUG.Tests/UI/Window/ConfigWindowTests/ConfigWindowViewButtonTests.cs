using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

using Buttons = mRemoteUG.UI.Window.ConfigToolbarButtons;

namespace mRemoteUG.Tests.UI.Window.ConfigWindowTests;

/// <summary>
/// The Config window's view buttons move the grid between a node, its inheritance and the
/// defaults, and back.
/// </summary>
/// <remarks>
/// The buttons are clicked on a window that is never shown; see <see cref="LoadedConfigWindow"/>.
/// </remarks>
[TestFixture]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ConfigWindowViewButtonTests
{
    private LoadedConfigWindow _window = null!;
    private RootNodeInfo _root = null!;
    private ContainerInfo _folder = null!;
    private ConnectionInfo _connection = null!;

    [SetUp]
    public void SetUp()
    {
        _window = new LoadedConfigWindow();
        _root = new RootNodeInfo(RootNodeType.Connection);
        _folder = new ContainerInfo { Name = "folder" };
        _connection = new ConnectionInfo { Name = "connection" };
        _root.AddChild(_folder);
        _folder.AddChild(_connection);
    }

    [TearDown]
    public void TearDown()
    {
        _window.Dispose();
    }

    [Test]
    public void InheritanceShowsTheConnectionsInheritanceAndPropertiesReturnsToIt()
    {
        _window.SelectedTreeNode = _connection;

        Click(Buttons.Inheritance);
        AssertShowing(_connection.Inheritance, Buttons.Inheritance);
        Click(Buttons.Properties);

        Assert.Multiple(() =>
        {
            Assert.That(GridObject(), Is.SameAs(_connection), "Properties did not return to the connection.");
            Assert.That(_window.CheckedViews, Is.EqualTo(Buttons.Properties));
        });
    }

    [Test]
    public void DefaultPropertiesFromTheRootShowsTheDefaultsAndPropertiesReturnsToTheRoot()
    {
        _window.SelectedTreeNode = _root;

        Click(Buttons.DefaultProperties);
        AssertShowing(DefaultConnectionInfo.Instance, Buttons.DefaultProperties);
        Click(Buttons.Properties);

        Assert.Multiple(() =>
        {
            Assert.That(GridObject(), Is.SameAs(_root), "Properties did not return to the root.");
            Assert.That(_window.CheckedViews, Is.EqualTo(Buttons.Properties));
        });
    }

    [Test]
    public void DefaultInheritanceFromTheRootShowsTheDefaultsAndPropertiesReturnsToTheRoot()
    {
        _window.SelectedTreeNode = _root;

        Click(Buttons.DefaultInheritance);
        AssertShowing(DefaultConnectionInheritance.Instance, Buttons.DefaultInheritance);
        Click(Buttons.Properties);

        Assert.Multiple(() =>
        {
            Assert.That(GridObject(), Is.SameAs(_root), "Properties did not return to the root.");
            Assert.That(_window.CheckedViews, Is.EqualTo(Buttons.Properties));
        });
    }

    /// <summary>
    /// The two defaults are a pair: from either one, the other is a click away.
    /// </summary>
    [Test]
    public void TheDefaultViewsSwitchBetweenEachOther()
    {
        _window.SelectedTreeNode = _root;

        Click(Buttons.DefaultProperties);
        Click(Buttons.DefaultInheritance);
        object? afterDefaultInheritance = GridObject();
        Click(Buttons.DefaultProperties);

        Assert.Multiple(() =>
        {
            Assert.That(afterDefaultInheritance, Is.SameAs(DefaultConnectionInheritance.Instance));
            Assert.That(GridObject(), Is.SameAs(DefaultConnectionInfo.Instance));
        });
    }

    /// <summary>
    /// Properties while a connection's own properties are showing leaves them showing.
    /// </summary>
    [Test]
    public void PropertiesOnAConnectionsPropertiesStaysOnIt()
    {
        _window.SelectedTreeNode = _connection;

        Click(Buttons.Properties);

        Assert.Multiple(() =>
        {
            Assert.That(GridObject(), Is.SameAs(_connection));
            Assert.That(_window.CheckedViews, Is.EqualTo(Buttons.Properties));
        });
    }

    private object? GridObject() => _window.GridObject;

    /// <summary>
    /// The grid shows <paramref name="expected"/> with only <paramref name="view"/> checked, and
    /// Properties is enabled: the way back. Asserted before the next click, which on a disabled
    /// button would only make the test inconclusive.
    /// </summary>
    private void AssertShowing(object expected, Buttons view)
    {
        Assert.Multiple(() =>
        {
            Assert.That(GridObject(), Is.SameAs(expected));
            Assert.That(_window.CheckedViews, Is.EqualTo(view));
            Assert.That(_window.EnabledButtons.HasFlag(Buttons.Properties), Is.True,
                        "Properties is disabled: there is no way back.");
        });
    }

    private void Click(Buttons button) => _window.ClickView(button);
}
