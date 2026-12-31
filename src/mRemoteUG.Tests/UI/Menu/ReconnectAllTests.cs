using mRemoteUG.App;
using mRemoteUG.UI.Menu;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Menu;

/// <summary>
/// File &gt; Reconnect All closes each session and opens it again, so the Tabs change while it is
/// still working through them.
/// </summary>
[TestFixture]
public class ReconnectAllTests
{
    private static readonly string[] s_aThenBThenC = ["a", "b", "c"];

    /// <summary>
    /// A reconnected session goes to the end, as a new Tab does: it is neither reconnected a second
    /// time, nor does its removal make the loop skip the one after it.
    /// </summary>
    [Test]
    public void EverySessionIsReconnectedExactlyOnceWhileTheTabsChange()
    {
        var tabs = new List<string>(s_aThenBThenC);
        var reconnected = new List<string>();

        ReconnectAll.Run(Live(tabs), session =>
        {
            reconnected.Add(session);
            tabs.Remove(session);
            tabs.Add(session);
        });

        Assert.That(reconnected, Is.EqualTo(s_aThenBThenC));
    }

    /// <summary>One box for every session that does not come back.</summary>
    [Test]
    public void TheMessageBoxesAreHeldUntilEverySessionWasTried()
    {
        var held = new List<bool>();

        ReconnectAll.Run(s_aThenBThenC, _ => held.Add(Runtime.MessageCollector.MessageBoxesHeld));

        Assert.Multiple(() =>
        {
            Assert.That(held, Has.Count.EqualTo(3).And.All.True);
            Assert.That(Runtime.MessageCollector.MessageBoxesHeld, Is.False);
        });
    }

    [Test]
    public void WithoutSessionsNothingIsReconnected()
    {
        Assert.That(() => ReconnectAll.Run(Array.Empty<string>(), _ => throw new AssertionException("Reconnected.")),
                    Throws.Nothing);
    }

    /// <summary>Reads by index with no version check, as a TabPageCollection does.</summary>
    private static IEnumerable<string> Live(List<string> tabs)
    {
        for (int i = 0; i < tabs.Count; i++)
        {
            yield return tabs[i];
        }
    }
}
