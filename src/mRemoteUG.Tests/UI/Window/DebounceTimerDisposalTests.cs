using System.Diagnostics;

using mRemoteUG.Connection;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Window;

/// <summary>
/// The two debounce timers that belong to a window rather than to its controls: the
/// connection tree's search and the Config window's host status check (#352).
/// </summary>
/// <remarks>
/// Neither timer is part of the control tree, so disposing the window did not stop it. On exit
/// the window is disposed, and a tick still queued then arrives in a later message pump - the
/// <c>Application.DoEvents</c> of <c>DeferredControlDisposal.DisposeEverythingNow</c> - where an
/// exception reaches WinForms' own error dialog rather than the application's handler (#350).
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class DebounceTimerDisposalTests
{
    private static readonly TimeSpan s_pingWait = TimeSpan.FromSeconds(10);

    [Test]
    public void ASearchTickAfterTheConnectionTreeWindowIsDisposedDoesNothing()
    {
        var window = new ConnectionTreeWindow();
        try
        {
            window.ConnectionTree.ConnectionTreeModel = WindowDisposalTests.TreeModel();
            window.CreateControl();

            window.txtSearch.Text = "alph";
            bool pendingBeforeDispose = window.IsSearchPending;

            window.Dispose();
            bool pendingAfterDispose = window.IsSearchPending;

            Assert.Multiple(() =>
            {
                Assert.That(pendingBeforeDispose, Is.True, "typing starts the debounce");
                Assert.That(pendingAfterDispose, Is.False, "the timer is stopped with the window");
                Assert.That(() => window.SearchDebounce_Tick(null, EventArgs.Empty), Throws.Nothing,
                    "a tick that was already queued");
            });
        }
        finally
        {
            window.Dispose();
        }
    }

    /// <summary>
    /// The same tick with filter search on, where a search rebuilds the tree rather than
    /// selecting a match. Testable once a disposed window no longer hears the setting change
    /// (#355); before that, turning it on reached every window the test run had created.
    /// </summary>
    [Test]
    public void AFilterSearchTickAfterTheConnectionTreeWindowIsDisposedDoesNothing()
    {
        bool original = Settings.Default.UseFilterSearch;
        var window = new ConnectionTreeWindow();
        try
        {
            Settings.Default.UseFilterSearch = true;
            window.ConnectionTree.ConnectionTreeModel = WindowDisposalTests.TreeModel();
            window.CreateControl();

            window.txtSearch.Text = "alph";
            window.Dispose();

            Assert.Multiple(() =>
            {
                Assert.That(() => window.SearchDebounce_Tick(null, EventArgs.Empty), Throws.Nothing,
                    "a tick that was already queued");
                Assert.That(window.ConnectionTree.IsFiltering, Is.False,
                    "the disposed window's tree is not filtered");
            });
        }
        finally
        {
            Settings.Default.UseFilterSearch = original;
            window.Dispose();
        }
    }

    [Test]
    public void AHostStatusTickAfterTheConfigWindowIsDisposedDoesNothing()
    {
        var window = new ConfigWindow { PropertiesVisible = true };
        try
        {
            window.SelectedTreeNode = new ConnectionInfo { Hostname = "127.0.0.1" };
            bool pendingBeforeDispose = window.IsHostStatusPending;
            Image? markAtDispose = window.HostStatusImage;

            window.Dispose();
            bool pendingAfterDispose = window.IsHostStatusPending;
            Task check = RunPumped(window.CheckHostStatusAsync);

            Assert.Multiple(() =>
            {
                Assert.That(pendingBeforeDispose, Is.True, "selecting a connection starts the debounce");
                Assert.That(pendingAfterDispose, Is.False, "the timer is stopped with the window");
                Assert.That(check.IsCompleted, Is.True, "the check finished within " + s_pingWait);
                Assert.That(check.Exception, Is.Null, "a tick that was already queued");
                Assert.That(window.HostStatusImage, Is.SameAs(markAtDispose),
                    "the disposed window's button is left alone");
            });
        }
        finally
        {
            window.Dispose();
        }
    }

    [Test]
    public void APingThatAnswersAfterTheConfigWindowIsDisposedLeavesTheButtonAlone()
    {
        var window = new ConfigWindow { PropertiesVisible = true };
        try
        {
            window.SelectedTreeNode = new ConnectionInfo { Hostname = "127.0.0.1" };
            Image? markAtDispose = null;

            Task check = RunPumped(() =>
            {
                // The ping is under way when the window goes; its continuation comes later
                Task started = window.CheckHostStatusAsync();
                markAtDispose = window.HostStatusImage;
                window.Dispose();
                return started;
            });

            Assert.Multiple(() =>
            {
                Assert.That(check.IsCompleted, Is.True, "the check finished within " + s_pingWait);
                Assert.That(check.Exception, Is.Null, "the ping's continuation");
                Assert.That(window.HostStatusImage, Is.SameAs(markAtDispose),
                    "the disposed window's button is left alone");
            });
        }
        finally
        {
            window.Dispose();
        }
    }

    /// <summary>
    /// Runs <paramref name="start"/> under the WinForms synchronization context, as a timer tick
    /// does, and pumps messages until the task it returns has finished or the wait is over.
    /// </summary>
    private static Task RunPumped(Func<Task> start)
    {
        SynchronizationContext? previous = SynchronizationContext.Current;
        // Not disposed: a continuation that outlives the wait still posts to it, and posting to
        // a disposed one throws on a thread-pool thread and takes the test host down
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try
        {
            Task task = start();
            var clock = Stopwatch.StartNew();
            while (!task.IsCompleted && clock.Elapsed < s_pingWait)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }

            return task;
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }
}
