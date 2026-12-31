using mRemoteUG.App;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection;

/// <summary>
/// Switching to a Connection's open Session looks through the Tabs for the one showing it, and a
/// Tab can be caught without its hosted control.
/// </summary>
/// <remarks>
/// These swap <see cref="Runtime.SessionWindow"/> and put the original back afterwards.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ConnectionInitiatorSwitchTests
{
    private ConnectionWindow? _original;

    private sealed class QuietProtocol : ProtocolBase
    {
        public QuietProtocol() : base("quiet")
        {
        }

        protected override void CleanupProtocolResources()
        {
        }
    }

    [SetUp]
    public void RememberTheSessionWindow()
    {
        _original = Runtime.SessionWindow;
    }

    [TearDown]
    public void RestoreTheSessionWindow()
    {
        Runtime.SessionWindow = _original;
    }

    /// <summary>
    /// A Tab whose control has already gone, as mid-teardown, is not a match, and the search
    /// goes on past it rather than throwing out of the indexer (#382).
    /// </summary>
    [Test]
    public void ATabWithoutAControlIsNotAMatch()
    {
        using var window = new ConnectionWindow();
        window.Pages.Add(new ConnectionTabPage { Title = "emptied" });
        Runtime.SessionWindow = window;

        var connection = new ConnectionInfo { Hostname = "server01" };
        connection.OpenConnections.Add(new QuietProtocol());
        var initiator = new ConnectionInitiator();

        bool switched = true;
        Assert.That(() => switched = initiator.SwitchToOpenConnection(connection), Throws.Nothing);
        Assert.That(switched, Is.False, "A Tab with no control was taken for the Connection's Session.");
    }

    /// <summary>
    /// The Session is found in the last Tab, past a Tab whose control is not a Session's and a Tab
    /// showing another Connection, and its Tab is brought forward (#425).
    /// </summary>
    [Test]
    public void TheTabShowingTheSessionIsFoundPastEveryOtherTabAndSelected()
    {
        var connection = new ConnectionInfo { Hostname = "server01" };
        var protocol = new QuietProtocol();
        connection.OpenConnections.Add(protocol);
        using ConnectionWindow window = WindowShowing(new ConnectionInfo { Hostname = "server02" });
        window.Pages.Add(TabWith(new Panel()));
        ConnectionTabPage showing = TabWith(new InterfaceControl(new Panel(), protocol, connection));
        window.Pages.Add(showing);
        Runtime.SessionWindow = window;

        bool switched = new ConnectionInitiator().SwitchToOpenConnection(connection);

        Assert.Multiple(() =>
        {
            Assert.That(switched, Is.True, "The Tab showing the Connection's Session was not found.");
            Assert.That(window.Pages.SelectedTab, Is.SameAs(showing));
        });
    }

    /// <summary>
    /// A Connection without an open Session is not switched to, even while a Tab still shows a
    /// control for it, as one can mid-teardown (#425).
    /// </summary>
    [Test]
    public void AConnectionWithoutASessionIsNotSwitchedToEvenWhileATabStillShowsIt()
    {
        var connection = new ConnectionInfo { Hostname = "server01" };
        using ConnectionWindow window = WindowShowing(connection);
        Runtime.SessionWindow = window;

        bool switched = new ConnectionInitiator().SwitchToOpenConnection(connection);

        Assert.That(switched, Is.False, "A Connection whose Session has closed was switched to.");
    }

    /// <summary>
    /// Before the main window has loaded there is no session window, and nothing to switch to (#425).
    /// </summary>
    [Test]
    public void WithoutASessionWindowThereIsNothingToSwitchTo()
    {
        Runtime.SessionWindow = null;
        var connection = new ConnectionInfo { Hostname = "server01" };
        connection.OpenConnections.Add(new QuietProtocol());

        bool switched = true;
        Assert.That(() => switched = new ConnectionInitiator().SwitchToOpenConnection(connection), Throws.Nothing);
        Assert.That(switched, Is.False);
    }

    /// <summary>A window with one Tab, whose control is a Session of <paramref name="connection"/>.</summary>
    private static ConnectionWindow WindowShowing(ConnectionInfo connection)
    {
        var window = new ConnectionWindow();
        var session = new InterfaceControl(new Panel(), new QuietProtocol(), connection);
        window.Pages.Add(TabWith(session));
        return window;
    }

    /// <summary>A Tab whose only control is <paramref name="control"/>, as a Session's Tab holds it.</summary>
    private static ConnectionTabPage TabWith(Control control)
    {
        var tab = new ConnectionTabPage { Title = control.GetType().Name };
        tab.Controls.Add(control);
        return tab;
    }
}
