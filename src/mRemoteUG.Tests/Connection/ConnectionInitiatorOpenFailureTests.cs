using System.Collections.Specialized;
using System.Reflection;

using mRemoteUG.App;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection;

/// <summary>
/// A Session whose protocol refuses to connect is closed again: its Tab goes, and nothing
/// records it as open (#445).
/// </summary>
/// <remarks>
/// A configured PuTTY path that does not exist makes <c>PuttyBase.Connect</c> refuse before it
/// creates any process, so no PuTTY runs here, on the CI runner or on a machine that has one on
/// PATH. Everything before that is the real open: a swapped
/// <see cref="Runtime.SessionWindow"/>, the Tab added, the handlers wired, the InterfaceControl
/// built and the protocol initialized.
/// <para>
/// Not reached: the success path, where the open itself records the Session. That takes a seam over
/// the protocol factory, which belongs to the Session opener (#434). Its removal on close is
/// covered here with a Session the test records itself.
/// </para>
/// </remarks>
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
public class ConnectionInitiatorOpenFailureTests
{
    private ConnectionWindow? _originalSessionWindow;
    private string _originalCustomPuttyPath = null!;

    [SetUp]
    public void Setup()
    {
        _originalSessionWindow = Runtime.SessionWindow;
        _originalCustomPuttyPath = Settings.Default.CustomPuttyPath;
    }

    [TearDown]
    public void TearDown()
    {
        Runtime.SessionWindow = _originalSessionWindow;
        Settings.Default.CustomPuttyPath = _originalCustomPuttyPath;
    }

    [Test]
    public void ASessionThatFailsToConnectLeavesNoTabAndIsNotRecorded()
    {
        string missingPutty = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "putty.exe");
        Settings.Default.CustomPuttyPath = missingPutty;
        using var window = new ConnectionWindow();
        Runtime.SessionWindow = window;
        var info = new ConnectionInfo
        {
            Hostname = "127.0.0.5",
            Protocol = ProtocolType.SSH2,
        };
        var initiator = new ConnectionInitiator();
        using var recorder = new MessageRecorder();

        initiator.OpenConnection(info, ConnectionInfo.Force.DoNotJump);
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            // Connect ran and refused, so the open got past the Tab.
            Assert.That(recorder.Matching(MessageClass.ErrorMsg, missingPutty), Has.Count.EqualTo(1),
                        "PuttyBase.Connect did not refuse the missing PuTTY exactly once.");
            Assert.That(recorder.Matching(MessageClass.ErrorMsg, missingPutty).Select(m => m.BoxKind),
                        Is.All.EqualTo(MessageBoxKind.UserAction));
            // Without this, a throw anywhere before Connect would empty the Tabs and the records
            // as well, and the test would pass for the wrong reason.
            Assert.That(recorder.Messages.Where(
                            m => m.Text.Contains(Language.strConnectionOpenFailed, StringComparison.Ordinal)),
                        Is.Empty, "The open failed with an exception rather than a refused connect.");
            Assert.That(window.Pages.Tabs, Is.Empty,
                        "The Tab of a Session that never connected was left behind.");
            Assert.That(info.OpenConnections, Is.Empty,
                        "A Session that never connected was recorded as open.");
            Assert.That(initiator.ActiveConnections, Is.Empty,
                        "A Session that never connected was recorded as active.");
        });
    }

    /// <summary>
    /// A Session that closes is taken off its Connection's open Sessions, or the tree would go on
    /// showing it as open (#531).
    /// </summary>
    /// <remarks>
    /// The refused connect closes the Session through the handlers of a real open. The Session is
    /// put on the Connection's list first, as an open that succeeds does.
    /// </remarks>
    [Test]
    public void ASessionThatClosesIsTakenOffItsConnectionsOpenSessions()
    {
        int recordedBefore = -1;

        ConnectionInfo info = OpenAndRefuse(protocol =>
        {
            ConnectionInfo connection = protocol.InterfaceControl!.Info;
            connection.OpenConnections.Add(protocol);
            recordedBefore = connection.OpenConnections.Count;
        });

        Assert.Multiple(() =>
        {
            Assert.That(recordedBefore, Is.EqualTo(1), "The Session was never recorded as open.");
            Assert.That(info.OpenConnections, Is.Empty);
        });
    }

    /// <summary>An error a protocol reports while its Session is open reaches the log (#531).</summary>
    [Test]
    public void AnErrorTheProtocolReportsIsLogged()
    {
        // Not null: the method is declared on ProtocolBase, where only a protocol can call it.
        MethodInfo raise = typeof(ProtocolBase).GetMethod(
            "OnErrorOccured", BindingFlags.Instance | BindingFlags.NonPublic)!;
        using var recorder = new MessageRecorder();

        OpenAndRefuse(protocol => raise.Invoke(protocol, [protocol, "1"]));

        Assert.That(recorder.Matching(MessageClass.InformationMsg, Language.strConnectionEventErrorOccured),
                    Has.Count.EqualTo(1));
    }

    /// <summary>
    /// Opens a Connection whose PuTTY does not exist, and runs <paramref name="whileOpen"/> on its
    /// Session after everything is wired and before the refused connect closes it.
    /// </summary>
    private static ConnectionInfo OpenAndRefuse(Action<ProtocolBase> whileOpen)
    {
        string missingPutty = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "putty.exe");
        Settings.Default.CustomPuttyPath = missingPutty;
        using var window = new ConnectionWindow();
        Runtime.SessionWindow = window;
        var info = new ConnectionInfo { Hostname = "127.0.0.5", Protocol = ProtocolType.SSH2 };
        int ran = 0;
        void OnMessage(object? sender, NotifyCollectionChangedEventArgs args)
        {
            // PuttyBase.Connect reports the missing PuTTY, which is the moment between the two.
            if (ran == 0 && args.NewItems?.Cast<IMessage>().Any(
                    message => message.Text.Contains(missingPutty, StringComparison.Ordinal)) == true)
            {
                ran++;
                whileOpen(window.Pages.Tabs.Single().Controls.OfType<InterfaceControl>().Single().Protocol);
            }
        }

        Runtime.MessageCollector.CollectionChanged += OnMessage;
        try
        {
            new ConnectionInitiator().OpenConnection(info, ConnectionInfo.Force.DoNotJump);
            MessagePump.UntilIdle();
        }
        finally
        {
            Runtime.MessageCollector.CollectionChanged -= OnMessage;
        }

        Assert.That(ran, Is.EqualTo(1), "PuttyBase.Connect did not refuse the missing PuTTY.");
        return info;
    }
}
