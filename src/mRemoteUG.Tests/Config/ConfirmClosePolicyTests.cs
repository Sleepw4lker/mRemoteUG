using mRemoteUG.Config;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config;

/// <summary>
/// The "confirm closing connections" setting: when exiting the application or closing
/// a single tab asks first, and where "don't ask again" moves the
/// setting.
/// </summary>
[TestFixture]
public class ConfirmClosePolicyTests
{
    // Exiting the application asks in Exit mode too; closing a tab does not.
    [TestCase(ConfirmCloseMode.All, 0, CloseScope.Application, false)]
    [TestCase(ConfirmCloseMode.All, 1, CloseScope.Application, true)]
    [TestCase(ConfirmCloseMode.All, 5, CloseScope.Application, true)]
    [TestCase(ConfirmCloseMode.Multiple, 0, CloseScope.Application, false)]
    [TestCase(ConfirmCloseMode.Multiple, 1, CloseScope.Application, false)]
    [TestCase(ConfirmCloseMode.Multiple, 5, CloseScope.Application, true)]
    [TestCase(ConfirmCloseMode.Exit, 0, CloseScope.Application, false)]
    [TestCase(ConfirmCloseMode.Exit, 1, CloseScope.Application, true)]
    [TestCase(ConfirmCloseMode.Exit, 5, CloseScope.Application, true)]
    [TestCase(ConfirmCloseMode.Never, 0, CloseScope.Application, false)]
    [TestCase(ConfirmCloseMode.Never, 1, CloseScope.Application, false)]
    [TestCase(ConfirmCloseMode.Never, 5, CloseScope.Application, false)]
    public void AsksOnlyWhenTheModeCoversTheClose(
        ConfirmCloseMode mode, int openTabs, CloseScope scope, bool expected)
    {
        Assert.That(ConfirmClosePolicy.ShouldConfirmClose(mode, openTabs, scope), Is.EqualTo(expected));
    }

    // The setting is stored as an int in user.config, so a hand-edited file can hold any value.
    [TestCase(0, CloseScope.Application)]
    [TestCase(0, CloseScope.Tab)]
    [TestCase(5, CloseScope.Application)]
    [TestCase(5, CloseScope.Tab)]
    public void AnUnknownStoredValueNeverAsks(int stored, CloseScope scope)
    {
        Assert.That(ConfirmClosePolicy.ShouldConfirmClose((ConfirmCloseMode)stored, 5, scope), Is.False);
    }

    // Closing one tab asked only in All mode before it went through the policy
    // (`ConfirmCloseConnection == (int)ConfirmCloseMode.All` in ConnectionWindow). Every stored
    // value, the four modes and two a hand-edited user.config could hold, must give the same answer.
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    public void ClosingATabAsksExactlyWhenItDidBefore(int stored)
    {
        bool before = stored == (int)ConfirmCloseMode.All;

        Assert.That(
            ConfirmClosePolicy.ShouldConfirmClose((ConfirmCloseMode)stored, 1, CloseScope.Tab),
            Is.EqualTo(before));
    }

    // "Don't ask again" on a tab used to decrement the stored int. The dialog shows only in All
    // mode, so that is the one value where the two must agree.
    [Test]
    public void DontAskAgainOnATabRelaxesTheModeAsTheDecrementDid()
    {
        int stored = (int)ConfirmCloseMode.All;
        int before = stored - 1;

        Assert.That((int)ConfirmClosePolicy.Relaxed((ConfirmCloseMode)stored), Is.EqualTo(before));
    }

    // One step only: answering "don't ask again" while closing a tab in All mode must
    // still ask on exit.
    [TestCase(ConfirmCloseMode.All, ConfirmCloseMode.Multiple)]
    [TestCase(ConfirmCloseMode.Multiple, ConfirmCloseMode.Exit)]
    [TestCase(ConfirmCloseMode.Exit, ConfirmCloseMode.Never)]
    public void DontAskAgainRelaxesTheModeByOneStep(ConfirmCloseMode mode, ConfirmCloseMode expected)
    {
        Assert.That(ConfirmClosePolicy.Relaxed(mode), Is.EqualTo(expected));
    }

    [Test]
    public void DontAskAgainFromMultipleStillAsksOnExit()
    {
        ConfirmCloseMode relaxed = ConfirmClosePolicy.Relaxed(ConfirmCloseMode.Multiple);

        Assert.Multiple(() =>
        {
            Assert.That(ConfirmClosePolicy.ShouldConfirmClose(relaxed, 1, CloseScope.Tab), Is.False);
            Assert.That(ConfirmClosePolicy.ShouldConfirmClose(relaxed, 5, CloseScope.Application), Is.True);
        });
    }

    // Never asks, so no call site relaxes it; the helper still keeps it a valid mode.
    [Test]
    public void NeverStaysNever()
    {
        Assert.That(ConfirmClosePolicy.Relaxed(ConfirmCloseMode.Never), Is.EqualTo(ConfirmCloseMode.Never));
    }
}
