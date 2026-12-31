using System.Diagnostics;
using System.Text;

using mRemoteUG.App;

using NUnit.Framework;

namespace mRemoteUG.Tests.App;

[TestFixture]
public class HangDumpTests
{
    private string _directory = null!;

    [SetUp]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "mRemoteUG.Tests_" + Guid.NewGuid().ToString("N"));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    [Test]
    public void AnOrdinaryStartIsNotADumpRequest()
    {
        Assert.Multiple(() =>
        {
            Assert.That(HangDump.IsRequested([], out _), Is.False);
            Assert.That(HangDump.IsRequested(["--verbose"], out _), Is.False);
        });
    }

    [Test]
    public void TheProcessIdIsReadFromTheCommandLine()
    {
        Assert.That(HangDump.IsRequested([HangDump.Switch, "4711"], out int? processId), Is.True);
        Assert.That(processId, Is.EqualTo(4711));
    }

    /// <summary>Such a start must still end there, rather than open the application.</summary>
    [TestCase(HangDump.Switch)]
    [TestCase(HangDump.Switch, "abc")]
    [TestCase(HangDump.Switch, "-1")]
    [TestCase(HangDump.Switch, "1", "2")]
    public void AnUnusableRequestIsStillARequestAndFails(params string[] args)
    {
        Assert.That(HangDump.IsRequested(args, out int? processId), Is.True);
        Assert.That(processId, Is.Null);
        Assert.That(HangDump.RunWriter(processId), Is.Not.Zero);
    }

    [Test]
    public void AnotherProcessIsDumpedToAMinidumpFile()
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        };
        // Waits on its redirected input until the test ends it.
        using Process target = Process.Start(start)!;
        try
        {
            // Its banner: before that the process may not have been initialized yet.
            target.StandardOutput.ReadLine();

            string path = HangDump.Write(target.Id, _directory);

            byte[] content = File.ReadAllBytes(path);
            Assert.Multiple(() =>
            {
                Assert.That(path, Is.EqualTo(HangDump.PathFor(target.Id, _directory)));
                Assert.That(Encoding.ASCII.GetString(content, 0, 4), Is.EqualTo("MDMP"));
                Assert.That(target.HasExited, Is.False, "Dumping the process ended it.");
            });
        }
        finally
        {
            target.Kill();
            target.WaitForExit();
        }
    }

    [Test]
    public void OnlyTheNewestDumpsAreKeptAndNothingElseIsTouched()
    {
        Directory.CreateDirectory(_directory);
        string log = Path.Combine(_directory, "mRemoteUG.log");
        File.WriteAllText(log, "");
        for (int id = 1; id <= HangDump.DumpsToKeep + 2; id++)
        {
            string path = HangDump.PathFor(id, _directory);
            File.WriteAllText(path, "");
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, id, 0, 0, 0, DateTimeKind.Utc));
        }

        HangDump.DeleteOldDumps(_directory);

        Assert.That(Directory.GetFiles(_directory), Is.EquivalentTo(new[]
        {
            log,
            HangDump.PathFor(3, _directory),
            HangDump.PathFor(4, _directory),
            HangDump.PathFor(5, _directory)
        }));
    }
}
