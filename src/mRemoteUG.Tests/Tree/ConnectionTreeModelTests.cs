using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Tree;

using NUnit.Framework;


namespace mRemoteUG.Tests.Tree;

public class ConnectionTreeModelTests
{
    private readonly ConnectionTreeModel _connectionTreeModel = new();

    [Test]
    public void GetChildListProvidesAllChildren()
    {
        var root = new ContainerInfo();
        var folder1 = new ContainerInfo();
        var folder2 = new ContainerInfo();
        var con1 = new ConnectionInfo();
        root.AddChild(folder1);
        folder1.AddChild(folder2);
        root.AddChild(con1);
        _connectionTreeModel.AddRootNode(root);
        IEnumerable<ConnectionInfo> connectionList = ConnectionTreeModel.GetRecursiveChildList(root);
        Assert.That(connectionList, Is.EquivalentTo(new[] { folder1, folder2, con1 }));
    }

    [TestCase("")]
    [TestCase(null)]
    public void RenamingToNothingKeepsTheOldName(string? newName)
    {
        var connection = new ConnectionInfo { Name = "old", Hostname = "host" };

        WithHostnameLikeDisplayName(true, () => ConnectionTreeModel.RenameNode(connection, newName));

        Assert.Multiple(() =>
        {
            Assert.That(connection.Name, Is.EqualTo("old"));
            Assert.That(connection.Hostname, Is.EqualTo("host"));
        });
    }

    [TestCase(true, "srv9")]
    [TestCase(false, "host")]
    public void RenamingCopiesTheNameToTheHostnameOnlyWhenTheSettingIsOn(bool setting, string expectedHostname)
    {
        var connection = new ConnectionInfo { Name = "old", Hostname = "host" };

        WithHostnameLikeDisplayName(setting, () => ConnectionTreeModel.RenameNode(connection, "srv9"));

        Assert.Multiple(() =>
        {
            Assert.That(connection.Name, Is.EqualTo("srv9"));
            Assert.That(connection.Hostname, Is.EqualTo(expectedHostname));
        });
    }

    private static void WithHostnameLikeDisplayName(bool value, Action action)
    {
        bool original = Settings.Default.SetHostnameLikeDisplayName;
        Settings.Default.SetHostnameLikeDisplayName = value;
        try
        {
            action();
        }
        finally
        {
            Settings.Default.SetHostnameLikeDisplayName = original;
        }
    }
}
