using NUnit.Framework;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Pins that <see cref="MessagePump.UntilIdle"/> still delivers what the fixtures pump for,
/// without waiting a timer tick per round.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class MessagePumpTests
{
    [Test]
    public void APostedCallHasRunWhenThePumpReturns()
    {
        using var control = new Control();
        _ = control.Handle;
        bool ran = false;

        control.BeginInvoke(() => ran = true);
        MessagePump.UntilIdle();

        Assert.That(ran, Is.True, "A BeginInvoke was still queued when the pump returned.");
    }

    [Test]
    public void APostThatPostsAgainRunsToTheEndOfTheChain()
    {
        // A posted handler that posts a follow-up, as a layout pass or a deferred focus can.
        using var control = new Control();
        _ = control.Handle;
        int remaining = 30;

        void Next()
        {
            if (--remaining > 0)
            {
                control.BeginInvoke(Next);
            }
        }

        control.BeginInvoke(Next);
        MessagePump.UntilIdle();

        Assert.That(remaining, Is.Zero, "The pump stopped before the chain of posts ended.");
    }

    [Test]
    public void ThePumpGivesNoIdleTurn()
    {
        // Measured: DoEvents does not raise Application.Idle here, and neither did the pump this
        // replaced, so idle-turn work such as the deferred teardowns is driven by hand. Should
        // that change, the fixtures that do so are worth revisiting.
        int idleTurns = 0;
        void OnIdle(object? sender, EventArgs e) => idleTurns++;

        Application.Idle += OnIdle;
        try
        {
            MessagePump.UntilIdle();
        }
        finally
        {
            Application.Idle -= OnIdle;
        }

        Assert.That(idleTurns, Is.Zero, "The pump raised Application.Idle after all.");
    }

    [Test]
    public void AnEmptyQueueEndsThePumpAfterTheQuietRounds()
    {
        MessagePump.UntilIdle();

        int rounds = MessagePump.UntilIdle();

        Assert.That(rounds, Is.EqualTo(MessagePump.QuietRoundsRequired),
                    "An empty queue kept the pump going past its quiet rounds.");
    }
}
