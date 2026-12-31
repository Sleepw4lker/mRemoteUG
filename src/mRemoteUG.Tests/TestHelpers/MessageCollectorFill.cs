using mRemoteUG.App;
using mRemoteUG.Messages;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Fills <see cref="Runtime.MessageCollector"/> to the number of messages it keeps (#473).
/// </summary>
/// <remarks>
/// The collector is shared by the whole test run and drops its oldest message for each new one
/// once it holds that many. A test that reads what the code under test logged by counting the
/// collector's messages before and skipping that many afterwards sees nothing from then on;
/// <see cref="MessageRecorder"/> is the way that works. This puts the collector in that state on
/// purpose, rather than waiting for earlier tests to log enough.
/// </remarks>
public static class MessageCollectorFill
{
    /// <summary>MessageCollector's <c>MaxRetainedMessages</c>, which is private.</summary>
    public const int Capacity = 5000;

    public static void ToCapacity()
    {
        Runtime.MessageCollector.AddMessages(
            Enumerable.Range(0, Capacity)
                      .Select(i => new mRemoteUG.Messages.Message(
                          MessageClass.DebugMsg, $"Filler {i} (#473)"))
                      .ToList());
    }
}
