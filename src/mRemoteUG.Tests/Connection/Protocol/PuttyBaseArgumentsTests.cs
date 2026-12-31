using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Connection.Protocol.SSH;
using mRemoteUG.Security;
using mRemoteUG.Tests.TestHelpers;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// The values of a Connection reach PuTTY as one <c>argv</c> item each, whatever they contain
/// (#313).
/// </summary>
/// <remarks>
/// What is asserted is the <c>argv</c> a started process receives: the arguments go through
/// <see cref="System.Diagnostics.ProcessStartInfo.ArgumentList"/> into a real process, its command
/// line is read back and split with <c>CommandLineToArgvW</c>. The command line as text is the
/// runtime's business, the items are this application's. No PuTTY runs: cmd.exe stands in, so
/// these run on the CI runner. Against real PuTTY 0.85 the same values were probed by hand; the
/// PR for #313 has the result.
/// <para>
/// Every case but <c>Tabs</c> passed unchanged against the hand-written quoting this replaced;
/// that one quoted only values with a space, so a tab split the value in two.
/// </para>
/// </remarks>
[TestFixture]
public class PuttyBaseArgumentsTests
{
    private const string Password = "s3cret \"passé\" \\";
    private const string SavedSession = "saved session \"x\"\\";

    private static readonly string[] s_hwndParent4242 = { "-hwndparent", "4242" };
    private static readonly string[] s_loadSavedSession = { "-load", SavedSession };
    private static readonly string[] s_noCredentials = { "-load", "s", "-ssh", "-2", "-P", "22", "h" };

    private string _directory = null!;
    private PuttyPasswordHandoff _handoff = null!;
    private string _originalEmptyCredentials = null!;
    private string _originalDefaultUsername = null!;
    private string _originalDefaultPassword = null!;

    [SetUp]
    public void Setup()
    {
        _originalEmptyCredentials = Settings.Default.EmptyCredentials;
        _originalDefaultUsername = Settings.Default.DefaultUsername;
        _originalDefaultPassword = Settings.Default.DefaultPassword;
        // A space, a non-ASCII letter: the -pwfile path is quoted, and survives it.
        _directory = Path.Combine(
            Path.GetTempPath(), "mRemoteUG.Tests", "pwfile 313 é " + Guid.NewGuid().ToString("N"));
        _handoff = new PuttyPasswordHandoff(_directory);
    }

    [TearDown]
    public void TearDown()
    {
        Settings.Default.EmptyCredentials = _originalEmptyCredentials;
        Settings.Default.DefaultUsername = _originalDefaultUsername;
        Settings.Default.DefaultPassword = _originalDefaultPassword;
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    private static IEnumerable<TestCaseData> TrickyValues()
    {
        yield return new TestCaseData("my saved session", "first last", "host name").SetName("Spaces");
        yield return new TestCaseData("say \"hi\"", "a\"b", "\"quoted\"").SetName("DoubleQuotes");
        yield return new TestCaseData("dir\\", "DOMAIN\\user\\\\", "a b\\").SetName("TrailingBackslashes");
        yield return new TestCaseData("a \\\"b", "\\\"", "x\\\\\"y z").SetName("BackslashesBeforeAQuote");
        yield return new TestCaseData("Büro", "jürgen", "hôte.example").SetName("NonAscii");
        yield return new TestCaseData("", "user", "").SetName("EmptyValues");
        yield return new TestCaseData("tab\tsession", "first\tlast", "host\tname").SetName("Tabs");
    }

    [TestCaseSource(nameof(TrickyValues))]
    public void EachValueArrivesAsOneArgument(string session, string username, string hostname)
    {
        var info = new ConnectionInfo
        {
            PuttySession = session,
            Username = username,
            Password = Password,
            Hostname = hostname,
            Port = 2222,
        };

        string[] received = Received(new ProtocolSSH2(), info, null, out string? passwordFilePath);

        Assert.That(passwordFilePath, Is.Not.Null);
        Assert.That(received, Is.EqualTo(new[]
        {
            "-load", session, "-ssh", "-2", "-l", username, "-pwfile", passwordFilePath, "-P", "2222", hostname,
        }));
    }

    [Test]
    public void ThePasswordFilePathArrivesWholeAndThePasswordNowhere()
    {
        var info = new ConnectionInfo { Username = "user", Password = Password, Hostname = "host", Port = 22 };

        string[] received = Received(new ProtocolSSH2(), info, null, out string? passwordFilePath);

        Assert.That(passwordFilePath, Does.StartWith(_directory));
        Assert.That(received, Has.Exactly(1).EqualTo(passwordFilePath));
        Assert.That(string.Join(" ", received), Does.Not.Contain("s3cret"));
    }

    [Test]
    public void PuttyNgIsGivenItsParentWindowLast()
    {
        var info = new ConnectionInfo { PuttySession = "s", Hostname = "host", Port = 22 };

        string[] received = Received(new ProtocolSSH2(), info, (IntPtr)4242, out _);

        Assert.That(received[^2..], Is.EqualTo(s_hwndParent4242));
    }

    [Test]
    public void ASavedPuttySessionIsOnlyLoaded()
    {
        var info = new PuttySessionInfo { PuttySession = SavedSession };

        string[] received = Received(new ProtocolSSH2(), info, null, out string? passwordFilePath);

        Assert.That(passwordFilePath, Is.Null);
        Assert.That(received, Is.EqualTo(s_loadSavedSession));
    }

    /// <summary>
    /// A Connection without a user name or a password takes the defaults from the Options when
    /// "custom" is chosen there, as an RDP Session does, and the default password goes through
    /// the password file like any other (#445).
    /// </summary>
    [Test]
    public void TheDefaultsAreUsedWhenTheConnectionHasNoCredentials()
    {
        Settings.Default.EmptyCredentials = "custom";
        Settings.Default.DefaultUsername = "defuser";
        DefaultCredentials.Password = "def pw";
        var info = new ConnectionInfo { PuttySession = "s", Hostname = "h", Port = 22, Username = "", Password = "" };
        var arguments = new List<string>();

        using PuttyPasswordFile? file = new ProtocolSSH2().AddArguments(arguments, info, null, _handoff);

        Assert.That(file, Is.Not.Null, "The default password was not handed over.");
        Assert.Multiple(() =>
        {
            Assert.That(ProcessArgv.ReceivedBy(arguments), Is.EqualTo(new[]
            {
                "-load", "s", "-ssh", "-2", "-l", "defuser", "-pwfile", file!.Path, "-P", "22", "h",
            }));
            Assert.That(File.ReadAllText(file!.Path), Is.EqualTo("def pw\n"));
        });
    }

    /// <summary>
    /// "windows" stands in the Windows user name for a missing one, and nothing for a missing
    /// password, however a default password is set (#445).
    /// </summary>
    [Test]
    public void TheWindowsUserNameButNoPasswordIsUsedWhenSetToWindows()
    {
        Settings.Default.EmptyCredentials = "windows";
        Settings.Default.DefaultUsername = "defuser";
        DefaultCredentials.Password = "def pw";
        var info = new ConnectionInfo { PuttySession = "s", Hostname = "h", Port = 22, Username = "", Password = "" };

        string[] received = Received(new ProtocolSSH2(), info, null, out string? passwordFilePath);

        Assert.Multiple(() =>
        {
            Assert.That(received, Is.EqualTo(new[]
            {
                "-load", "s", "-ssh", "-2", "-l", Environment.UserName, "-P", "22", "h",
            }));
            Assert.That(passwordFilePath, Is.Null, "The default password was handed over although not asked for.");
        });
    }

    /// <summary>
    /// "noinfo" stands in nothing: a Connection without a user name or a password sends PuTTY
    /// neither, and PuTTY asks for them itself (#445).
    /// </summary>
    [Test]
    public void NothingStandsInForMissingCredentialsWhenSetToNoInfo()
    {
        Settings.Default.EmptyCredentials = "noinfo";
        Settings.Default.DefaultUsername = "defuser";
        DefaultCredentials.Password = "def pw";
        var info = new ConnectionInfo { PuttySession = "s", Hostname = "h", Port = 22, Username = "", Password = "" };

        string[] received = Received(new ProtocolSSH2(), info, null, out string? passwordFilePath);

        Assert.Multiple(() =>
        {
            Assert.That(received, Is.EqualTo(s_noCredentials));
            Assert.That(passwordFilePath, Is.Null);
        });
    }

    /// <summary>
    /// A Session opened without credentials sends PuTTY neither the user name nor the password
    /// the Connection holds, and writes no password file (#445).
    /// </summary>
    [Test]
    public void NoCredentialsSendsNoUserAndWritesNoPasswordFile()
    {
        var info = new ConnectionInfo
        {
            PuttySession = "s",
            Hostname = "h",
            Port = 22,
            Username = "u",
            Password = Password,
        };
        var protocol = new ProtocolSSH2 { Force = ConnectionInfo.Force.NoCredentials | ConnectionInfo.Force.DoNotJump };

        string[] received = Received(protocol, info, null, out string? passwordFilePath);

        Assert.Multiple(() =>
        {
            Assert.That(received, Is.EqualTo(s_noCredentials));
            Assert.That(passwordFilePath, Is.Null);
            string[] written = Directory.Exists(_directory) ? Directory.GetFiles(_directory) : Array.Empty<string>();
            Assert.That(written, Is.Empty,
                        "A password file was written for a Session opened without credentials.");
        });
    }

    /// <summary>
    /// The <c>argv</c> PuTTY would receive for <paramref name="info"/>, without the program name.
    /// </summary>
    private string[] Received(PuttyBase protocol, ConnectionInfo info, IntPtr? hwndParent, out string? passwordFilePath)
    {
        var arguments = new List<string>();
        using PuttyPasswordFile? file = protocol.AddArguments(arguments, info, hwndParent, _handoff);
        passwordFilePath = file?.Path;
        return ProcessArgv.ReceivedBy(arguments);
    }
}
