using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Window;

/// <summary>
/// What the session window and its Tabs have to give back when they go.
/// </summary>
/// <remarks>
/// Neither of these is a large number of bytes. Both are Windows handles, which are the kind
/// of resource a long-running session manager runs out of rather than merely wastes:
/// <c>TabPageCollection.Remove</c> only unparents, so a Tab closed without a dispose keeps its
/// window handle, and <c>Form.Dispose</c> does not reach into a designer's
/// <c>components</c> container by itself.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ConnectionWindowDisposalTests
{
    private sealed class QuietProtocol : ProtocolBase
    {
        public QuietProtocol() : base("quiet")
        {
            Control = new Panel();
        }

        protected override void CleanupProtocolResources()
        {
        }
    }

    [Test]
    public void ClosingATabDisposesItsPage()
    {
        // Removing a page from the collection does not dispose it - WinForms reparents the
        // page's live HWND to the thread's parking window instead, where it stays until the
        // finalizer gets to it. One per Session closed, for the lifetime of the process.
        using var window = new ConnectionWindow();
        window.Show();

        QuietProtocol closing = HostATab(window, "server1");

        HostATab(window, "server2");

        ConnectionTabPage page = closing.InterfaceControl?.Parent as ConnectionTabPage
                       ?? throw new AssertionException("The protocol was not hosted in a tab page.");

        window.OnProtocolClosed(closing);
        MessagePump.UntilIdle();

        Assert.Multiple(() =>
        {
            Assert.That(window.Pages.Tabs, Does.Not.Contain(page),
                        "The page was not removed from the strip at all.");
            Assert.That(page.IsDisposed, Is.True,
                        "The closed tab page was removed but never disposed, so its window "
                        + "handle outlives the Session it was showing.");
        });
    }

    /// <summary>
    /// The window is the only one there is, so it outlives its last Tab and takes the next one
    /// (ADR-0061). Closing the last Tab used to close the Panel around it.
    /// </summary>
    [Test]
    public void ClosingTheLastTabLeavesTheWindowOpenForTheNextOne()
    {
        using var window = new ConnectionWindow();
        window.Show();
        QuietProtocol last = HostATab(window, "server1");

        window.OnProtocolClosed(last);
        MessagePump.UntilIdle();
        bool closed = window.IsDisposed || !window.Visible;
        int tabsLeft = window.Pages.Tabs.Count;
        HostATab(window, "server2");

        Assert.Multiple(() =>
        {
            Assert.That(closed, Is.False, "The session window closed with its last Tab.");
            Assert.That(tabsLeft, Is.Zero);
            Assert.That(window.Pages.Tabs, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void DisposingThePanelDisposesItsContextMenu()
    {
        // cmenTab lives in the designer's components container, and Form.Dispose does not
        // dispose that container unless the generated Dispose(bool) override does it. The
        // menu carries fifteen image-bearing items.
        var window = new ConnectionWindow();
        ContextMenuStrip menu = window.cmenTab;
        Assume.That(menu, Is.Not.Null);

        window.Dispose();

        Assert.That(menu.IsDisposed, Is.True,
                    "The Tab menu survived the window it belongs to.");
    }


    [Test]
    public void AWindowDisposedWithoutClosingLetsGoOfTheMainWindow()
    {
        // The window subscribes to the main window's ResizeBegin and ResizeEnd, which outlive it.
        // Unsubscribing only on FormClosed kept a window disposed without a close reachable from
        // the main window, and ran its handlers on a disposed form (#382).
        var disposed = new ConnectionWindow();
        using var live = new ConnectionWindow();
        int disposedRaised = 0;
        int liveRaised = 0;
        disposed.ResizeBegin += (_, _) => disposedRaised++;
        disposed.ResizeEnd += (_, _) => disposedRaised++;
        live.ResizeBegin += (_, _) => liveRaised++;
        live.ResizeEnd += (_, _) => liveRaised++;

        disposed.Dispose();
        // A second unsubscribe, as a close followed by a dispose makes, must be harmless.
        Assert.That(() => disposed.Dispose(), Throws.Nothing);
        RaiseOnTheMainWindow("OnResizeBegin");
        RaiseOnTheMainWindow("OnResizeEnd");

        Assert.Multiple(() =>
        {
            Assert.That(liveRaised, Is.EqualTo(2), "The main window's resize did not reach a live window at all.");
            Assert.That(disposedRaised, Is.Zero,
                        "A window disposed without being closed still hears the main window's resize.");
        });
    }

    private static void RaiseOnTheMainWindow(string method)
    {
        System.Reflection.MethodInfo raise = typeof(Form).GetMethod(
                                                 method,
                                                 System.Reflection.BindingFlags.Instance
                                                 | System.Reflection.BindingFlags.NonPublic)
                                             ?? throw new InconclusiveException($"Form.{method} was not found.");
        raise.Invoke(mRemoteUG.UI.Forms.FrmMain.Default, [EventArgs.Empty]);
    }

    private static QuietProtocol HostATab(ConnectionWindow window, string name)
    {
        var connectionInfo = new ConnectionInfo { Name = name };
        ConnectionTabPage tabPage = window.AddConnectionTab(connectionInfo)
                          ?? throw new AssertionException("AddConnectionTab returned no tab page.");

        var protocol = new QuietProtocol();
        protocol.InterfaceControl = new InterfaceControl(tabPage, protocol, connectionInfo);
        Assert.That(protocol.Initialize(), Is.True, "ProtocolBase.Initialize() failed.");
        return protocol;
    }
}
