using mRemoteUG.App;
using mRemoteUG.Messages;

using NUnit.Framework;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// <see cref="MessageRecorder"/> still sees a new message once the shared collector is full (#473).
/// </summary>
[TestFixture]
[NonParallelizable]
public class MessageRecorderTests
{
    [Test]
    public void ANewMessageIsRecordedWhenTheCollectorIsFull()
    {
        MessageCollectorFill.ToCapacity();
        int before = Runtime.MessageCollector.Messages.Count();
        const string text = "Logged into a full collector (#473)";

        using var recorder = new MessageRecorder();
        Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, text);

        Assert.Multiple(() =>
        {
            // If this one fails, the collector keeps more than MessageCollectorFill.Capacity now,
            // and the fill no longer reaches the state the other assertion is about.
            Assert.That(Runtime.MessageCollector.Messages.Skip(before), Is.Empty,
                        "The collector was not full, so this proves nothing.");
            Assert.That(recorder.Matching(MessageClass.InformationMsg, text), Has.Count.EqualTo(1),
                        "The recorder missed a message logged into a full collector.");
        });
    }
}
