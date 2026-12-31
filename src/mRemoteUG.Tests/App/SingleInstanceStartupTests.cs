using mRemoteUG.App;

using NUnit.Framework;

namespace mRemoteUG.Tests.App;

/// <summary>
/// A second start with <em>Single instance</em> on says which of its arguments it did not
/// apply, instead of dropping them without a word.
/// </summary>
/// <remarks>
/// The mutex check is the real one: each test holds the lock under a name of its own, the way a
/// running instance holds it, and the start under test tries to take the same name. The dialog
/// and the switch to the running window are replaced, because one is modal and the other
/// would bring a window to the front of whatever desktop runs the tests.
/// </remarks>
[TestFixture]
public class SingleInstanceStartupTests
{
    private readonly List<string> _notices = [];
    private int _switches;
    private int _runs;

    [SetUp]
    public void SetUp()
    {
        _notices.Clear();
        _switches = 0;
        _runs = 0;
    }

    [Test]
    public void ASecondStartWithArgumentsListsThemInTheMessage()
    {
        string name = UniqueName();
        using var running = SingleInstanceLock.TryAcquire(name);

        Start(name, "--verbose", "/c", @"C:\Users\someone\My Connections.xml");

        Assert.That(_notices, Has.Count.EqualTo(1), "The dropped arguments were not reported.");
        Assert.That(_notices[0], Does.Contain("--verbose"));
        Assert.That(_notices[0], Does.Contain("/c"));
        Assert.That(_notices[0], Does.Contain(@"C:\Users\someone\My Connections.xml"));
        Assert.That(_runs, Is.Zero, "A second start must not open another copy.");
        Assert.That(_switches, Is.EqualTo(1), "The running window should still come to the front.");
    }

    [Test]
    public void ASecondStartWithoutArgumentsShowsNoMessage()
    {
        string name = UniqueName();
        using var running = SingleInstanceLock.TryAcquire(name);

        Start(name);

        Assert.That(_notices, Is.Empty);
        Assert.That(_runs, Is.Zero);
        Assert.That(_switches, Is.EqualTo(1));
    }

    [Test]
    public void TheFirstStartRunsWithItsArgumentsAndShowsNoMessage()
    {
        string name = UniqueName();

        Start(name, "--verbose");

        Assert.That(_notices, Is.Empty);
        Assert.That(_runs, Is.EqualTo(1));
        Assert.That(_switches, Is.Zero);
    }

    [Test]
    public void TheMessageListsEachArgumentOnItsOwnLineAndShowsAnEmptyOne()
    {
        string text = SingleInstanceStartup.ArgumentsNotAppliedText(["--verbose", "", "two words"]);

        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        Assert.That(lines, Does.Contain("--verbose"));
        Assert.That(lines, Does.Contain("\"\""));
        Assert.That(lines, Does.Contain("\"two words\""));
    }

    private void Start(string name, params string[] args)
    {
        SingleInstanceStartup.Run(name,
            args,
            _ => _runs++,
            _notices.Add,
            () => _switches++);
    }

    private static string UniqueName()
    {
        return "mRemoteUG_Test_SingleInstanceMutex_" + Guid.NewGuid().ToString("N");
    }
}
