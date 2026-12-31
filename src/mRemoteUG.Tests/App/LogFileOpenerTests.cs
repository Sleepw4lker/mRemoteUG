using System.ComponentModel;

using mRemoteUG.App;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;

using NUnit.Framework;

namespace mRemoteUG.Tests.App;

/// <summary>
/// Open Log File, from the main menu and from Options (#517). No program is started and no box
/// shown: both go through the opener's seams.
/// </summary>
[NonParallelizable]
public class LogFileOpenerTests
{
    private string _path = null!;
    private List<string> _started = null!;
    private List<string> _shown = null!;

    [SetUp]
    public void SetUp()
    {
        _path = Path.Combine(Path.GetTempPath(), $"mRemoteUG-{Guid.NewGuid():N}.log");
        _started = [];
        _shown = [];

        // Closed, the logger only records where it would write, and creates nothing there.
        TestLog.CloseFile();
        Logger.Instance.SetLogPath(_path);
    }

    [TearDown]
    public void TearDown()
    {
        TestLog.Restore();
        File.Delete(_path);
    }

    [Test]
    public void TheCurrentLogFileIsOpened()
    {
        File.WriteAllText(_path, "a line");

        new LogFileOpener { StartFile = _started.Add, ShowMessage = _shown.Add }.Open();

        Assert.Multiple(() =>
        {
            Assert.That(_started, Is.EqualTo(new[] { _path }));
            Assert.That(_shown, Is.Empty);
        });
    }

    [Test]
    public void WithNoLogFileAMessageSaysSoAndNothingIsStarted()
    {
        new LogFileOpener { StartFile = _started.Add, ShowMessage = _shown.Add }.Open();

        Assert.Multiple(() =>
        {
            Assert.That(_started, Is.Empty);
            Assert.That(_shown.Single(), Does.Contain(_path));
        });
    }

    /// <summary>No program for .log files, for one. It would end the application if it got out.</summary>
    [Test]
    public void AFileThatCannotBeOpenedIsReportedInAMessageBox()
    {
        File.WriteAllText(_path, "a line");
        var opener = new LogFileOpener
        {
            StartFile = _ => throw new Win32Exception(1155),
            ShowMessage = _shown.Add
        };
        using var recorder = new MessageRecorder();

        opener.Open();

        // Reported to the collector alone: the log is on the path under test until TearDown.
        Assert.That(recorder.Messages.Where(message => message.Text.Contains(_path, StringComparison.Ordinal))
                                     .Select(message => message.BoxKind),
                    Is.EqualTo(new[] { MessageBoxKind.UserAction }));
    }
}
