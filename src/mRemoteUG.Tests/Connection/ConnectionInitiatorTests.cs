using System.Globalization;

using mRemoteUG.App;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Container;
using mRemoteUG.Messages;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection;

/// <summary>
/// The parts of opening a Connection that are decided before any window is touched.
/// </summary>
[TestFixture]
public class ConnectionInitiatorTests
{
    /// <summary>A protocol no build supports, so the factory refuses it before any UI exists.</summary>
    private const ProtocolType UnsupportedProtocol = (ProtocolType)int.MaxValue;

    private static IReadOnlyList<IMessage> NoHostnameWarnings(MessageRecorder recorder)
    {
        return recorder.Matching(MessageClass.WarningMsg, Language.strConnectionOpenFailedNoHostname);
    }

    [TestCase("")]
    [TestCase(null)]
    [TestCase("   ")]
    public void AConnectionWithoutAHostNameIsRefused(string hostname)
    {
        var initiator = new ConnectionInitiator();
        var connection = new ConnectionInfo { Hostname = hostname };
        using var recorder = new MessageRecorder();

        initiator.OpenConnection(connection);

        Assert.Multiple(() =>
        {
            Assert.That(NoHostnameWarnings(recorder), Has.Count.EqualTo(1));
            Assert.That(recorder.Messages, Has.Count.EqualTo(1));
            Assert.That(connection.OpenConnections, Is.Empty);
            Assert.That(initiator.ActiveConnections, Is.Empty);
        });
    }

    [TestCase(ConnectionInfo.Force.None)]
    [TestCase(ConnectionInfo.Force.DoNotJump)]
    [TestCase(ConnectionInfo.Force.Fullscreen)]
    public void TheRefusalComesBeforeAnyForceIsLookedAt(ConnectionInfo.Force force)
    {
        var initiator = new ConnectionInitiator();
        var connection = new ConnectionInfo { Hostname = "" };
        using var recorder = new MessageRecorder();

        initiator.OpenConnection(connection, force);

        Assert.Multiple(() =>
        {
            Assert.That(NoHostnameWarnings(recorder), Has.Count.EqualTo(1));
            Assert.That(recorder.Messages, Has.Count.EqualTo(1));
            Assert.That(initiator.ActiveConnections, Is.Empty);
        });
    }

    /// <summary>
    /// The other side of the refusal: a Connection with a host name goes on to the protocol.
    /// An unsupported protocol stops it there, before any window is needed.
    /// </summary>
    [Test]
    public void AConnectionWithAHostNameGoesOnToItsProtocol()
    {
        var initiator = new ConnectionInitiator();
        var connection = new ConnectionInfo { Hostname = "server01", Protocol = UnsupportedProtocol };
        using var recorder = new MessageRecorder();

        initiator.OpenConnection(connection);

        Assert.Multiple(() =>
        {
            Assert.That(NoHostnameWarnings(recorder), Is.Empty);
            Assert.That(recorder.Matching(MessageClass.ErrorMsg, NotSupported(UnsupportedProtocol)),
                        Has.Count.EqualTo(1));
            Assert.That(recorder.Messages, Has.Count.EqualTo(1));
            Assert.That(connection.OpenConnections, Is.Empty);
            Assert.That(initiator.ActiveConnections, Is.Empty);
        });
    }

    /// <summary>The protocol-not-supported error names the protocol, here only by its number.</summary>
    private static string NotSupported(ProtocolType protocol)
    {
        return ((int)protocol).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Nothing to switch to: a Connection without an open Session is answered without looking
    /// for its window at all.
    /// </summary>
    [Test]
    public void ThereIsNothingToSwitchToForAConnectionWithoutASession()
    {
        var initiator = new ConnectionInitiator();
        var connection = new ConnectionInfo { Hostname = "server01" };

        bool switched = initiator.SwitchToOpenConnection(connection);

        Assert.That(switched, Is.False);
    }

    [Test]
    public void OpeningAFolderOpensEveryConnectionInItAndInItsSubfolders()
    {
        var initiator = new ConnectionInitiator();
        var root = new ContainerInfo();
        var subfolder = new ContainerInfo();
        root.AddChild(new ConnectionInfo { Hostname = "" });
        root.AddChild(subfolder);
        subfolder.AddChild(new ConnectionInfo { Hostname = "" });
        subfolder.AddChild(new ConnectionInfo { Hostname = "" });
        using var recorder = new MessageRecorder();

        initiator.OpenConnection(root);

        Assert.Multiple(() =>
        {
            Assert.That(NoHostnameWarnings(recorder), Has.Count.EqualTo(3));
            Assert.That(recorder.Messages, Has.Count.EqualTo(3));
        });
    }

    /// <summary>One box for the folder: nothing is let go before the last Connection was tried.</summary>
    [Test]
    public void EverythingAFolderFailsToOpenIsHeldForOneBox()
    {
        var root = new ContainerInfo();
        var subfolder = new ContainerInfo();
        root.AddChild(new ConnectionInfo { Name = "first", Hostname = "" });
        root.AddChild(subfolder);
        subfolder.AddChild(new ConnectionInfo { Name = "second", Hostname = "x", Protocol = UnsupportedProtocol });
        using var recorder = new MessageRecorder();
        var releases = new List<int>();
        void OnReleased(object? sender, EventArgs e) => releases.Add(recorder.Messages.Count);
        Runtime.MessageCollector.MessageBoxesReleased += OnReleased;
        try
        {
            new ConnectionInitiator().OpenConnection(root);
        }
        finally
        {
            Runtime.MessageCollector.MessageBoxesReleased -= OnReleased;
        }

        Assert.Multiple(() =>
        {
            Assert.That(releases, Has.Count.EqualTo(1).And.All.EqualTo(2));
            Assert.That(recorder.Messages.Select(message => message.BoxKind),
                        Is.All.EqualTo(MessageBoxKind.UserAction));
            Assert.That(recorder.Messages[0].BoxHeading, Does.Contain("first"));
            Assert.That(recorder.Messages[1].BoxHeading, Does.Contain("second"));
        });
    }

    /// <summary>The exception an open fails with was only logged; now the user is told.</summary>
    [Test]
    public void AnOpenThatFailsWithAnExceptionIsShown()
    {
        ConnectionWindow? sessionWindow = Runtime.SessionWindow;
        using var recorder = new MessageRecorder();
        try
        {
            // The open throws where it needs the window
            Runtime.SessionWindow = null;
            new ConnectionInitiator().OpenConnection(
                new ConnectionInfo { Name = "first", Hostname = "x", Protocol = ProtocolType.SSH2 });
        }
        finally
        {
            Runtime.SessionWindow = sessionWindow;
        }

        IMessage failure = recorder.Matching(MessageClass.ErrorMsg, Language.strConnectionOpenFailed).Single();
        Assert.Multiple(() =>
        {
            Assert.That(failure.BoxKind, Is.EqualTo(MessageBoxKind.UserAction));
            Assert.That(failure.BoxHeading, Does.Contain("first"));
            Assert.That(failure.Text, Does.Not.Contain("   at "));
        });
    }

    [Test]
    public void OpeningAnEmptyFolderDoesNothing()
    {
        var initiator = new ConnectionInitiator();
        using var recorder = new MessageRecorder();

        initiator.OpenConnection(new ContainerInfo(), ConnectionInfo.Force.None);

        Assert.That(recorder.Messages, Is.Empty);
    }
}
