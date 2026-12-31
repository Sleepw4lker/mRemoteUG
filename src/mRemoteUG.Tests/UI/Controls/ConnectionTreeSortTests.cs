using System.ComponentModel;

using mRemoteUG.App;
using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Security;
using mRemoteUG.Tests.Config.Connections;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tools;
using mRemoteUG.UI.Controls;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Controls;

public class ConnectionTreeSortTests
{
    /// <summary>
    /// Sorting batches the saves it causes into one. An exception while sorting used to leave
    /// batching switched on, which deferred every later save for the rest of the session, the
    /// save at exit included.
    /// </summary>
    [Test]
    [Apartment(ApartmentState.STA)]
    public void AnExceptionWhileSortingLeavesSavesUnbatched()
    {
        var folder = new ContainerInfo { Name = "folder" };
        folder.AddChildRange([new ConnectionInfo { Name = "b" }, new ConnectionInfo { Name = "a" }]);
        // Sorting a folder raises its CollectionChanged, so a handler that throws makes the sort throw.
        folder.CollectionChanged += (sender, args) => throw new InvalidOperationException("The sort failed.");
        using var tree = new ConnectionTree();
        // SortRecursive batches on the process-wide service, so this test saves through it too.
        ConnectionsService service = Runtime.ConnectionsService;
        string? connectionFileNameBefore = service.ConnectionFileName;
        using DisposableAction tempFile = FileTestHelpers.DisposableTempFile(out string connectionsFile, ".xml");

        try
        {
            Assert.That(() => tree.SortRecursive(folder, ListSortDirection.Ascending),
                        Throws.InvalidOperationException);

            service.SaveConnections(
                XmlConnectionsSaverTests.ModelWithRootPassword(""),
                new SaveFilter(),
                connectionsFile,
                forceSave: true);

            Assert.That(new FileInfo(connectionsFile).Length, Is.GreaterThan(0),
                        "The save was deferred: batching is still switched on.");
        }
        finally
        {
            // Without the fix batching is still on here, and would defer saves in later tests.
            service.EndBatchingSaves();
            service.ConnectionFileName = connectionFileNameBefore;
        }
    }
}
