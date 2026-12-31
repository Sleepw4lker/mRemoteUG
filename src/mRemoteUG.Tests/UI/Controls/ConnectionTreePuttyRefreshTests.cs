using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Config.Putty;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;
using mRemoteUG.UI.Controls;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Controls;

/// <summary>
/// What the connection tree shows after a PuTTY profile is saved while the application runs,
/// that is after <see cref="PuttySessionsManager.AddSessions"/> refreshes a tree that is
/// already built.
/// </summary>
/// <remarks>
/// The tree gets a manager of its own, whose registry provider reads a scratch key
/// (<see cref="PuttyRegistryScratch"/>), never the real PuTTY key.
/// </remarks>
[TestFixture]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _scratch and _connectionTree after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class ConnectionTreePuttyRefreshTests
{
    private static readonly string[] s_alphaBetaZetaArguments = { "alpha", "beta", "zeta" };
    private static readonly string[] s_alphaArguments = { "alpha" };

    // Rebuilt for every test in Setup: each test gets a scratch key, a manager and a tree of its own.
    private PuttyRegistryScratch _scratch = null!;
    private PuttySessionsManager _manager = null!;
    private PuttySessionsRegistryProvider _provider = null!;
    private ConnectionTree _connectionTree = null!;

    [SetUp]
    public void Setup()
    {
        _scratch = new PuttyRegistryScratch();
        _scratch.CreateSessionsKey();
        _manager = new PuttySessionsManager();
        _provider = _manager.Providers.OfType<PuttySessionsRegistryProvider>().Single();
        _provider.SessionsKeyPath = _scratch.SessionsKeyPath;
        _connectionTree = new ConnectionTree(_manager);
    }

    [TearDown]
    public void TearDown()
    {
        _connectionTree.Dispose();
        _scratch.Dispose();
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void ProfilesSavedWhileTheTreeIsShownAppearInSortedPosition()
    {
        _scratch.AddSession("beta", ("HostName", "b"));
        LoadConnections();

        // "alpha" sorts before the profile already shown, so appending it cannot put it in place.
        _scratch.AddSession("zeta", ("HostName", "z"));
        _scratch.AddSession("alpha", ("HostName", "a"));
        _manager.AddSessions();

        Assert.That(ShownPuttyProfiles(), Is.EqualTo(s_alphaBetaZetaArguments));
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void TheFirstProfileSavedWhileTheTreeIsShownAppearsWithItsFolder()
    {
        LoadConnections();
        Assert.That(PuttyRootNode(), Is.Null, "With no profiles there should be no PuTTY Sessions folder.");

        _scratch.AddSession("alpha", ("HostName", "a"));
        _manager.AddSessions();

        Assert.Multiple(() =>
        {
            Assert.That(PuttyRootNode(), Is.Not.Null, "The PuTTY Sessions folder did not appear.");
            Assert.That(ShownPuttyProfiles(), Is.EqualTo(s_alphaArguments));
        });
    }

    /// <summary>What <c>ConnectionsService.LoadConnections</c> does with the PuTTY profiles.</summary>
    private void LoadConnections()
    {
        _manager.AddSessions();
        var model = new ConnectionTreeModel();
        model.AddRootNode(new RootNodeInfo(RootNodeType.Connection));
        model.RootNodes.AddRange(_manager.RootPuttySessionsNodes);
        _connectionTree.ConnectionTreeModel = model;
    }

    private TreeNode? PuttyRootNode()
    {
        return _connectionTree.Nodes.Cast<TreeNode>().SingleOrDefault(node => node.Tag == _provider.RootInfo);
    }

    private IEnumerable<string> ShownPuttyProfiles()
    {
        return PuttyRootNode()?.Nodes.Cast<TreeNode>().Select(node => node.Text) ?? Enumerable.Empty<string>();
    }
}
