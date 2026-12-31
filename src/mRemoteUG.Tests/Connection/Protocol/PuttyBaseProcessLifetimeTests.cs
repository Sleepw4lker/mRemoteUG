using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol.SSH;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// A PuTTY lives exactly as long as its Session: closing the Session kills it, and a PuTTY that
/// exits by itself closes the Session (#445).
/// </summary>
/// <remarks>
/// Losing the kill would leave an invisible, still logged-on SSH session behind every closed
/// Tab. Losing the exit wiring would leave a dead Tab behind every session that ends.
/// <para>
/// No PuTTY runs here. <c>ping.exe</c> to loopback stands in for it, attached through
/// <c>PuttyBase.AdoptProcess</c>, the same call <c>Connect</c> makes for the PuTTY it starts.
/// The Session is hosted in a Tab of a connection window that is never shown: its handle is
/// created so that the close a process exit posts has a window to be posted through.
/// </para>
/// </remarks>
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class PuttyBaseProcessLifetimeTests
{
    private ConnectionWindow _window = null!;
    private ProtocolSSH2 _protocol = null!;
    private int _closed;

    [SetUp]
    public void Setup()
    {
        _window = new ConnectionWindow();
        _ = _window.Handle;
        var info = new ConnectionInfo { Name = "server4", Hostname = "127.0.0.6" };
        ConnectionTabPage tabPage = _window.AddConnectionTab(info)
                          ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        _protocol = new ProtocolSSH2();
        _protocol.InterfaceControl = new InterfaceControl(tabPage, _protocol, info);
        // As ConnectionInitiator wires it: the Closed event is what removes the Tab.
        _protocol.Closed += _window.OnProtocolClosed;
        _protocol.Closed += _ => _closed++;
        Assert.That(_protocol.Initialize(), Is.True, "ProtocolSSH2.Initialize() failed.");
        _closed = 0;
    }

    [TearDown]
    public void TearDown()
    {
        _window?.Dispose();
    }

    [Test]
    public void ClosingTheSessionKillsItsPuttyProcess()
    {
        Process standIn = StartPing(120);
        // The protocol disposes the Process it adopted, so the test watches through its own.
        using var watcher = Process.GetProcessById(standIn.Id);
        try
        {
            _protocol.AdoptProcess(standIn);

            _protocol.Close();
            MessagePump.UntilIdle();

            Assert.That(watcher.WaitForExit(5000), Is.True,
                        "The PuTTY process outlived its closed Session.");
            Assert.That(_closed, Is.EqualTo(1), "The Session was not closed exactly once.");
            // Released: a disposed Process no longer knows its process. Kept, it holds a process
            // handle for every Session ever closed.
            Assert.That(() => standIn.HasExited, Throws.InvalidOperationException,
                        "The closed Session kept its PuTTY's Process.");
        }
        finally
        {
            if (!watcher.HasExited)
            {
                watcher.Kill();
            }
        }
    }

    [Test]
    public void APuttyThatExitsClosesItsSession()
    {
        Process standIn = StartPing(1);
        using var watcher = Process.GetProcessById(standIn.Id);
        try
        {
            _protocol.AdoptProcess(standIn);

            // Exited arrives on a thread-pool thread and posts the close to this one.
            var deadline = Stopwatch.StartNew();
            while (_closed == 0 && deadline.Elapsed < TimeSpan.FromSeconds(10))
            {
                MessagePump.UntilIdle();
            }

            Assert.Multiple(() =>
            {
                Assert.That(_closed, Is.EqualTo(1), "PuTTY exited and its Session stayed open.");
                Assert.That(_window.Pages.Tabs, Is.Empty, "PuTTY exited and its Tab stayed.");
            });
        }
        finally
        {
            if (!watcher.HasExited)
            {
                watcher.Kill();
            }
        }
    }

    /// <summary>A harmless process that runs for about <paramref name="echoes"/> seconds less one.</summary>
    private static Process StartPing(int echoes)
    {
        var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ping.exe"))
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("-n");
        startInfo.ArgumentList.Add(echoes.ToString(System.Globalization.CultureInfo.InvariantCulture));
        startInfo.ArgumentList.Add("127.0.0.1");
        return Process.Start(startInfo) ?? throw new AssertionException("ping.exe did not start.");
    }
}
