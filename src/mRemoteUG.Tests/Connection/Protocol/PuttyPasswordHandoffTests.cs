using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

using mRemoteUG.Connection.Protocol;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tools;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// The SSH password reaches PuTTY only in a file named by <c>-pwfile</c>, never on its command
/// line (#291). Builds that cannot read such a file are refused before anything starts; that is
/// <c>PuttyPathProviderTests</c>.
/// </summary>
/// <remarks>
/// No PuTTY runs here: the arguments are asserted as a list, and the process start is a delegate.
/// That PuTTY 0.85 reads the file while it processes its command line, before it creates a
/// window, was probed against the real binary; docs/platform-findings.md has the probe.
/// </remarks>
[TestFixture]
public class PuttyPasswordHandoffTests
{
    private const string Password = "s3cret passé";

    /// <summary>In the order NTFS enumerates them.</summary>
    private static readonly string[] s_sweptNames = { "a", "b", "c" };

    private string _directory = null!;
    private PuttyPasswordHandoff _handoff = null!;

    [SetUp]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "mRemoteUG.Tests", Guid.NewGuid().ToString("N"));
        _handoff = new PuttyPasswordHandoff(_directory);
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
    public void TheArgumentsNameTheFileAndNothingElse()
    {
        var arguments = new List<string>();

        using PuttyPasswordFile file = _handoff.AddPassword(arguments, Password);

        Assert.That(arguments, Is.EqualTo(new[] { "-pwfile", file.Path }));
        Assert.That(string.Join(" ", arguments), Does.Not.Contain("s3cret"));
        Assert.That(file.Path, Does.StartWith(_directory));
    }

    [Test]
    public void TheFileHoldsThePasswordAsItsFirstLineInUtf8WithoutAByteOrderMark()
    {
        using var file = PuttyPasswordFile.Create(_directory, Password);

        byte[] content = File.ReadAllBytes(file.Path);

        Assert.That(content, Is.EqualTo(new UTF8Encoding(false).GetBytes(Password + "\n")));
    }

    [Test]
    public void TheFileGrantsAccessToTheCurrentUserOnlyAndInheritsNothing()
    {
        using var file = PuttyPasswordFile.Create(_directory, Password);

        FileSecurity security = new FileInfo(file.Path).GetAccessControl();
        AuthorizationRuleCollection rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier));

        Assert.That(security.AreAccessRulesProtected, Is.True);
        Assert.That(rules.Count, Is.EqualTo(1));
        FileSystemAccessRule rule = rules.OfType<FileSystemAccessRule>().Single();
        Assert.That(rule.IdentityReference, Is.EqualTo(WindowsIdentity.GetCurrent().User));
        Assert.That(rule.AccessControlType, Is.EqualTo(AccessControlType.Allow));
        Assert.That(rule.IsInherited, Is.False);
    }

    [Test]
    public void TheFileIsDeletedAsSoonAsTheWindowHandleIsBack()
    {
        var file = PuttyPasswordFile.Create(_directory, Password);
        bool existedWhilePuttyStarted = false;

        IntPtr handle = PuttyPasswordHandoff.DeleteAfter(file, () =>
        {
            existedWhilePuttyStarted = File.Exists(file.Path);
            return new IntPtr(42);
        });

        Assert.That(handle, Is.EqualTo(new IntPtr(42)));
        Assert.That(existedWhilePuttyStarted, Is.True);
        Assert.That(File.Exists(file.Path), Is.False);
    }

    [Test]
    public void TheFileIsDeletedWhenTheStartFails()
    {
        var file = PuttyPasswordFile.Create(_directory, Password);

        Assert.Throws<InvalidOperationException>(() =>
            PuttyPasswordHandoff.DeleteAfter(file, () => throw new InvalidOperationException("no PuTTY")));

        Assert.That(File.Exists(file.Path), Is.False);
    }

    [Test]
    public void TheFileIsDeletedWhenNoWindowAppears()
    {
        var file = PuttyPasswordFile.Create(_directory, Password);

        IntPtr handle = PuttyPasswordHandoff.DeleteAfter(file, () => IntPtr.Zero);

        Assert.That(handle, Is.EqualTo(IntPtr.Zero));
        Assert.That(File.Exists(file.Path), Is.False);
    }

    [Test]
    public void DisposingTwiceIsHarmless()
    {
        var file = PuttyPasswordFile.Create(_directory, Password);

        file.Dispose();

        Assert.DoesNotThrow(file.Dispose);
    }

    /// <summary>
    /// The file is deleted once. The path names a random file, but a second Dispose must not
    /// delete whatever has been written there since.
    /// </summary>
    [Test]
    public void ASecondDisposeLeavesAFileWrittenAtThePathSinceAlone()
    {
        var file = PuttyPasswordFile.Create(_directory, Password);
        file.Dispose();
        File.WriteAllText(file.Path, "written later");

        file.Dispose();

        Assert.That(File.Exists(file.Path), Is.True);
    }

    [Test]
    public void TheSweepRemovesFilesOlderThanTheCutOffAndKeepsNewerOnes()
    {
        var left = PuttyPasswordFile.Create(_directory, Password);
        var live = PuttyPasswordFile.Create(_directory, Password);
        File.SetLastWriteTimeUtc(left.Path, DateTime.UtcNow - TimeSpan.FromHours(1));

        int removed = _handoff.Sweep(TimeSpan.FromMinutes(5));

        Assert.That(removed, Is.EqualTo(1));
        Assert.That(File.Exists(left.Path), Is.False);
        Assert.That(File.Exists(live.Path), Is.True);
        live.Dispose();
    }

    /// <summary>
    /// A file last written exactly at the cut-off is old enough to go; one written a tick later
    /// is not.
    /// </summary>
    [Test]
    public void TheSweepRemovesAFileWrittenExactlyAtTheCutOff()
    {
        var atCutOff = PuttyPasswordFile.Create(_directory, Password);
        var justAfter = PuttyPasswordFile.Create(_directory, Password);
        var written = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(atCutOff.Path, written);
        File.SetLastWriteTimeUtc(justAfter.Path, written.AddTicks(1));

        int removed = _handoff.Sweep(TimeSpan.FromMinutes(5), written + TimeSpan.FromMinutes(5));

        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.EqualTo(1));
            Assert.That(File.Exists(atCutOff.Path), Is.False);
            Assert.That(File.Exists(justAfter.Path), Is.True);
        });
        justAfter.Dispose();
    }

    [Test]
    public void TheSweepLeavesFilesItDidNotWriteAlone()
    {
        Directory.CreateDirectory(_directory);
        string other = Path.Combine(_directory, "notes.txt");
        File.WriteAllText(other, "x");
        File.SetLastWriteTimeUtc(other, DateTime.UtcNow - TimeSpan.FromHours(1));

        int removed = _handoff.Sweep(TimeSpan.FromMinutes(5));

        Assert.That(removed, Is.EqualTo(0));
        Assert.That(File.Exists(other), Is.True);
    }

    /// <summary>
    /// A file the sweep cannot delete is skipped, and the stale files after it, each a plaintext
    /// password, still go (#445).
    /// </summary>
    /// <remarks>
    /// The locked file is "a", so it is the first enumerated (NTFS enumerates in name order) and a
    /// sweep that stops at the first failure leaves the other two behind.
    /// </remarks>
    [Test]
    public void TheSweepGoesOnPastAFileItCannotDelete()
    {
        Directory.CreateDirectory(_directory);
        string[] paths = s_sweptNames
            .Select(name => Path.Combine(_directory, name + PuttyPasswordFile.Extension))
            .ToArray();
        foreach (string path in paths)
        {
            File.WriteAllText(path, Password);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow - TimeSpan.FromHours(1));
        }

        int removed;
        using var recorder = new MessageRecorder();
        using (new FileStream(paths[0], FileMode.Open, FileAccess.Read, FileShare.None))
        {
            removed = _handoff.Sweep(TimeSpan.FromMinutes(1));
        }

        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.EqualTo(2), "The count is not of the files actually removed.");
            Assert.That(File.Exists(paths[0]), Is.True);
            Assert.That(File.Exists(paths[1]), Is.False, "The sweep stopped at the file it could not delete.");
            Assert.That(File.Exists(paths[2]), Is.False, "The sweep stopped at the file it could not delete.");
            Assert.That(recorder.Matching(MessageClass.WarningMsg, paths[0]), Has.Count.EqualTo(1),
                        "The file left behind was not reported.");
        });
    }

    /// <summary>
    /// Deleting the password file runs in a <c>finally</c> after PuTTY has started, so a file that
    /// cannot be deleted is reported, not thrown: a throw there would turn a Session that started
    /// into a failed one. The startup sweep gets it later (#445).
    /// </summary>
    [Test]
    public void ADisposeThatCannotDeleteReportsItAndLeavesTheFileForTheSweep()
    {
        PuttyPasswordFile file = _handoff.AddPassword(new List<string>(), Password);
        using var recorder = new MessageRecorder();

        using (new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.That(file.Dispose, Throws.Nothing);
        }

        Assert.Multiple(() =>
        {
            Assert.That(File.Exists(file.Path), Is.True);
            Assert.That(recorder.Matching(MessageClass.WarningMsg, file.Path), Has.Count.EqualTo(1),
                        "The file left behind was not reported.");
            Assert.That(recorder.Messages.Where(m => m.Text.Contains("s3cret", StringComparison.Ordinal)), Is.Empty,
                        "The password reached the log.");
        });
        Assert.That(_handoff.Sweep(TimeSpan.Zero), Is.EqualTo(1));
        Assert.That(File.Exists(file.Path), Is.False);
    }

    [Test]
    public void TheSweepOfAFolderThatDoesNotExistRemovesNothing()
    {
        Assert.That(_handoff.Sweep(TimeSpan.Zero), Is.EqualTo(0));
    }

    [Test]
    public void TheVersionOfAMissingFileIsUnknown()
    {
        Assert.That(PuttyTypeDetector.GetPuttyVersion(Path.Combine(_directory, "putty.exe")), Is.Null);
    }
}
