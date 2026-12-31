using mRemoteUG.App;
using mRemoteUG.Config.Connections;
using mRemoteUG.Config.DataProviders;
using mRemoteUG.Config.Serializers.Xml;
using mRemoteUG.Connection;
using mRemoteUG.Messages;
using mRemoteUG.Security;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tree;
using mRemoteUG.Tree.Root;

using NUnit.Framework;

namespace mRemoteUG.Tests.App;

/// <summary>
/// #211: an export that cannot be written says so, in an error dialog naming the file, and the
/// export flow learns that it failed. It used to go to the log only, and the Export dialog
/// closed as if the file had been written.
/// </summary>
[NonParallelizable]
public class ExportFailureTests
{
    private Action<string, string> _showExportFailed = null!;
    private string _exportFile = null!;
    private string _directory = null!;

    private readonly List<(string Heading, string Explanation)> _shownFailures =
        new List<(string Heading, string Explanation)>();

    [SetUp]
    public void Setup()
    {
        // The seam is process-wide: snapshot it here, put it back in Teardown.
        _showExportFailed = Export.ShowExportFailed;
        _exportFile = FileTestHelpers.NewTempFilePath(".xml");
        // NewTempFilePath returns a file inside a directory it has just created.
        _directory = Path.GetDirectoryName(_exportFile)!;
        _shownFailures.Clear();
        Export.ShowExportFailed = (heading, explanation) => _shownFailures.Add((heading, explanation));
    }

    [TearDown]
    public void Teardown()
    {
        Export.ShowExportFailed = _showExportFailed;
        if (File.Exists(_exportFile))
        {
            // A read-only file would stop the recursive delete below.
            File.SetAttributes(_exportFile, FileAttributes.Normal);
        }

        FileTestHelpers.DeleteDirectory(_directory);
    }

    [TestCase(SaveFormat.mRXML)]
    [TestCase(SaveFormat.mRCSV)]
    public void AnExportToAReadOnlyFileSaysWhyAndReportsFailure(SaveFormat format)
    {
        File.WriteAllText(_exportFile, "unchanged");
        File.SetAttributes(_exportFile, FileAttributes.ReadOnly);
        string reason = ReasonItCannotBeWritten(_exportFile);

        using var recorder = new MessageRecorder();
        bool written = Export.SaveExportFile(_exportFile, format, new SaveFilter(), NewTree(), null);

        Assert.Multiple(() =>
        {
            Assert.That(written, Is.False, "the export flow must learn that the export failed");
            Assert.That(_shownFailures, Has.Count.EqualTo(1), "one error dialog");
            Assert.That(_shownFailures.Select(failure => failure.Heading),
                        Has.All.Contains(_exportFile), "the dialog names the file");
            Assert.That(_shownFailures.Select(failure => failure.Explanation),
                        Has.All.Contains(reason), "the dialog gives the reason");
            Assert.That(recorder.Matching(MessageClass.ErrorMsg, _exportFile), Has.Count.EqualTo(1),
                        "still logged");
            Assert.That(File.ReadAllText(_exportFile), Is.EqualTo("unchanged"));
        });
    }

    [Test]
    public void AnExportUnderANameWindowsRefusesSaysWhyAndReportsFailure()
    {
        string badName = Path.Combine(_directory, "a|b.xml");

        bool written = Export.SaveExportFile(badName, SaveFormat.mRXML, new SaveFilter(), NewTree(), null);

        Assert.Multiple(() =>
        {
            Assert.That(written, Is.False);
            Assert.That(_shownFailures.Select(failure => failure.Heading), Has.Exactly(1).Contains(badName));
        });
    }

    [TestCase(SaveFormat.mRXML)]
    [TestCase(SaveFormat.mRXML29)]
    public void ASuccessfulExportShowsNothing(SaveFormat format)
    {
        bool written = Export.SaveExportFile(_exportFile, format, new SaveFilter(), NewTree(), null);

        // Read back rather than searched for: the 3.0 export encrypts the whole document.
        ConnectionTreeModel? read = new XmlConnectionsDeserializer().Deserialize(File.ReadAllText(_exportFile));
        Assert.Multiple(() =>
        {
            Assert.That(written, Is.True);
            Assert.That(_shownFailures, Is.Empty);
            Assert.That(read?.GetRecursiveChildList().Select(node => node.Name), Does.Contain("con"));
        });
    }

    private static RootNodeInfo NewTree()
    {
        var root = new RootNodeInfo(RootNodeType.Connection);
        root.AddChild(new ConnectionInfo { Name = "con" });
        return root;
    }

    /// <summary>The message Windows gives for writing the file, as the dialog should show it.</summary>
    private static string ReasonItCannotBeWritten(string path)
    {
        try
        {
            new FileDataProvider(path).Save("probe");
        }
        catch (UnauthorizedAccessException ex)
        {
            return ex.Message;
        }

        Assert.Fail("The read-only file was writable; the test cannot show anything.");
        return "";
    }
}
