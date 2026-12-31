using mRemoteUG.App.Initialization;
using mRemoteUG.Messages;
using mRemoteUG.Messages.MessageWriters;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI;

using NUnit.Framework;

using Message = mRemoteUG.Messages.Message;

namespace mRemoteUG.Tests.Messages.MessageWriters;

/// <summary>
/// One message box at a time (ADR-0065): what arrives while one is open, or while an action holds
/// the boxes back, is shown together afterwards.
/// </summary>
public class MessageBoxWriterTests
{
    private static readonly string[] s_theSaveFailed = ["the save failed"];
    private static readonly string[] s_firstSecond = ["first", "second"];
    private static readonly string[] s_usersThenBackground = ["the user's", "background"];

    private const string Heading = "The connection could not be opened.";

    // Rebuilt by [SetUp] before each test, so null! rather than an initializer here;
    // see ADR-0022 on when that is the right answer.
    private QueueInvoker _invoker = null!;
    private MessageCollector _collector = null!;
    private List<ShownBox> _shown = null!;
    private IWin32Window? _owner;
    private bool _shuttingDown;

    [SetUp]
    public void Setup()
    {
        _invoker = new QueueInvoker();
        _collector = new MessageCollector();
        _shown = [];
        _owner = new FakeWindow();
        _shuttingDown = false;
    }

    [Test]
    public void ABoxIsPostedAndOwnedNotShownOnTheReportingThread()
    {
        MessageBoxWriter writer = NewWriter();

        writer.Write(Failure("the save failed"));
        int shownBeforeThePump = _shown.Count;
        _invoker.Pump();

        Assert.Multiple(() =>
        {
            Assert.That(shownBeforeThePump, Is.Zero, "Shown on the thread that reported it.");
            Assert.That(Texts(), Is.EqualTo(s_theSaveFailed));
            Assert.That(_shown[0].Owner, Is.SameAs(_owner));
            Assert.That(_shown[0].Icon, Is.EqualTo(MessageBoxIcon.Error));
        });
    }

    [Test]
    public void AMessageThatAsksForNoBoxGetsNone()
    {
        MessageBoxWriter writer = NewWriter();

        writer.Write(new Message(MessageClass.ErrorMsg, "for the log"));
        _invoker.Pump();

        Assert.That(_shown, Is.Empty);
    }

    [Test]
    public void WhatHasCollectedIsShownInOneBox()
    {
        MessageBoxWriter writer = NewWriter();

        writer.Write(Problem("first"));
        writer.Write(Problem("second"));
        writer.Write(Problem("first"));
        _invoker.Pump();

        Assert.That(Texts(), Is.EqualTo(new[] { Lines("first", "", "second") }));
    }

    /// <summary>
    /// A box pumps messages while it is open, so what is posted meanwhile runs inside it. It must
    /// not open a second box there, but be shown when the first is closed, all of it at once.
    /// </summary>
    [Test]
    public void WhatArrivesWhileABoxIsOpenIsShownOnceAfterwards()
    {
        MessageBoxWriter writer = NewWriter();
        int open = 0;
        int mostOpen = 0;
        writer.ShowMessageBox = (owner, text, _, icon) =>
        {
            mostOpen = Math.Max(mostOpen, ++open);
            _shown.Add(new ShownBox(owner, text, icon));
            if (_shown.Count == 1)
            {
                writer.Write(Problem("second"));
                writer.Write(Problem("third"));
                _invoker.Pump();
            }

            open--;
        };

        writer.Write(Problem("first"));
        _invoker.Pump();

        Assert.Multiple(() =>
        {
            Assert.That(mostOpen, Is.EqualTo(1), "A box opened on top of another.");
            Assert.That(Texts(), Is.EqualTo(new[] { "first", Lines("second", "", "third") }));
        });
    }

    /// <summary>The same with real windows: a modal form stands in for the box, and a worker reports.</summary>
    [Test]
    public void ARealModalLoopDoesNotStackBoxesEither()
    {
        AssumeDialogsCanOpen();
        var texts = new List<string>();
        int mostOpen = 0;
        MessageLoopThread.Run(() =>
        {
            using var mainForm = new Form { ShowInTaskbar = false, Opacity = 0 };
            _ = mainForm.Handle;
            int open = 0;
            MessageBoxWriter writer = new(
                new ControlUiThreadInvoker(mainForm), _collector, () => mainForm, () => false);
            writer.ShowMessageBox = (_, text, _, _) =>
            {
                mostOpen = Math.Max(mostOpen, ++open);
                texts.Add(text);
                using var box = new Form { ShowInTaskbar = false, Opacity = 0 };
                box.Shown += (_, _) =>
                {
                    if (texts.Count == 1)
                    {
                        Task.Run(() => writer.Write(Problem("second"))).Wait(TimeSpan.FromSeconds(5));
                    }

                    // Through the same window as the writer's post, so behind it: that post has
                    // then run inside this loop
                    mainForm.BeginInvoke(box.Close);
                };
                box.ShowDialog();
                open--;
                if (texts.Count == 2)
                {
                    Application.ExitThread();
                }
            };

            writer.Write(Problem("first"));
            Application.Run();
        }, TimeSpan.FromSeconds(20));

        Assert.Multiple(() =>
        {
            Assert.That(mostOpen, Is.EqualTo(1), "A box opened on top of another.");
            Assert.That(texts, Is.EqualTo(s_firstSecond));
        });
    }

    [Test]
    public void WhatTheUserJustDidAndWhatHappenedInTheBackgroundAreNotMixed()
    {
        MessageBoxWriter writer = NewWriter();

        writer.Write(Problem("background"));
        writer.Write(Failure("the user's"));
        _invoker.Pump();

        Assert.That(Texts(), Is.EqualTo(s_usersThenBackground));
    }

    [Test]
    public void AHoldKeepsTheBoxBackUntilTheLastOneEnds()
    {
        MessageBoxWriter writer = NewWriter();
        int shownWhileHeld;
        using (_collector.HoldMessageBoxes())
        {
            using (_collector.HoldMessageBoxes())
            {
                writer.Write(Failure("first"));
                _invoker.Pump();
            }

            writer.Write(Failure("second"));
            _invoker.Pump();
            shownWhileHeld = _shown.Count;
        }

        _invoker.Pump();

        Assert.Multiple(() =>
        {
            Assert.That(shownWhileHeld, Is.Zero);
            Assert.That(Texts(), Is.EqualTo(new[] { Lines("first", "", "second") }));
        });
    }

    [Test]
    public void AHeadingSharedByTwoMessagesInARowIsShownOnce()
    {
        MessageBoxWriter writer = NewWriter();

        writer.Write(Failure("one", Heading));
        writer.Write(Failure("two", Heading));
        writer.Write(Failure("three", "Another."));
        _invoker.Pump();

        Assert.That(Texts(), Is.EqualTo(new[] { Lines(Heading, "one", "two", "", "Another.", "three") }));
    }

    [Test]
    public void ABoxDoesNotGrowBeyondTheScreen()
    {
        MessageBoxWriter writer = NewWriter();
        for (int i = 0; i < 100; i++)
        {
            writer.Write(Failure($"failure {i}"));
        }

        _invoker.Pump();

        string[] lines = _shown.Single().Text.Split(Environment.NewLine);
        Assert.Multiple(() =>
        {
            Assert.That(lines, Has.Length.EqualTo(MessageBoxWriter.MaxLines + 2));
            Assert.That(lines[0], Is.EqualTo("failure 0"));
            Assert.That(lines[^1], Is.EqualTo(Language.strMessageBoxRestInLog));
        });
    }

    /// <summary>What a box showed is remembered, so only what it really showed may count.</summary>
    [Test]
    public void AMessageIsToldWhenABoxShowsItAndNotWhenItDidNotFitOrNoneWasShown()
    {
        MessageBoxWriter writer = NewWriter();
        var told = new List<string>();
        Message Telling(string text)
        {
            Message message = Problem(text);
            message.BoxShown = () => told.Add(text);
            return message;
        }

        writer.Write(Telling("fits"));
        writer.Write(Problem(string.Join('\n', Enumerable.Range(0, 100))));
        writer.Write(Telling("does not fit"));
        int toldBeforeTheBox = told.Count;
        _invoker.Pump();
        _shuttingDown = true;
        writer.Write(Telling("too late"));
        _invoker.Pump();

        Assert.Multiple(() =>
        {
            Assert.That(toldBeforeTheBox, Is.Zero);
            Assert.That(told, Has.Count.EqualTo(1).And.All.EqualTo("fits"));
        });
    }

    [Test]
    public void TheIconIsThatOfTheMostSeriousMessage()
    {
        MessageBoxWriter writer = NewWriter();

        writer.Write(Failure("error"));
        writer.Write(new Message(MessageClass.WarningMsg, "warning") { BoxKind = MessageBoxKind.UserAction });
        _invoker.Pump();
        writer.Write(new Message(MessageClass.WarningMsg, "warning") { BoxKind = MessageBoxKind.UserAction });
        _invoker.Pump();

        Assert.That(_shown.Select(box => box.Icon),
                    Is.EqualTo(new[] { MessageBoxIcon.Error, MessageBoxIcon.Warning }));
    }

    [Test]
    public void DuringShutdownNothingIsShown()
    {
        MessageBoxWriter writer = NewWriter();
        writer.Write(Problem("too late"));
        _shuttingDown = true;

        _invoker.Pump();

        Assert.That(_shown, Is.Empty);
    }

    [Test]
    public void WithoutAWindowToOwnItNothingIsShown()
    {
        MessageBoxWriter writer = NewWriter();
        _owner = null;

        writer.Write(Problem("nobody there"));
        _invoker.Pump();

        Assert.That(_shown, Is.Empty);
    }

    /// <summary>A post runs inline, on the reporting thread, once no window is left to go through.</summary>
    [Test]
    public void APostThatRunsOffTheUiThreadShowsNothing()
    {
        MessageBoxWriter writer = NewWriter();

        writer.Write(Problem("too late"));
        _invoker.Pump(onUiThread: false);

        Assert.That(_shown, Is.Empty);
    }

    /// <summary>An open dialog owns the box; owned by the main form, it would leave the dialog usable.</summary>
    [Test]
    public void AnOpenDialogOwnsTheBoxBeforeTheMainForm()
    {
        AssumeDialogsCanOpen();
        IWin32Window? withDialog = null;
        IWin32Window? withoutDialog = null;
        MessageLoopThread.Run(() =>
        {
            using var mainForm = new Form { ShowInTaskbar = false, Opacity = 0 };
            _ = mainForm.Handle;
            using var dialog = new Form { ShowInTaskbar = false, Opacity = 0, Name = "dialog" };
            dialog.Shown += (_, _) =>
            {
                withDialog = MessageCollectorSetup.BoxOwner(mainForm);
                dialog.Close();
            };
            dialog.ShowDialog();
            withoutDialog = ReferenceEquals(MessageCollectorSetup.BoxOwner(mainForm), mainForm) ? mainForm : null;
        }, TimeSpan.FromSeconds(20));

        Assert.Multiple(() =>
        {
            Assert.That((withDialog as Form)?.Name, Is.EqualTo("dialog"));
            Assert.That(withoutDialog, Is.Not.Null);
        });
    }

    /// <summary>WinForms refuses a modal form in a session without a desktop, as a CI service has.</summary>
    private static void AssumeDialogsCanOpen()
    {
        Assume.That(SystemInformation.UserInteractive, Is.True, "This session cannot show a modal form.");
    }

    private static Message Failure(string text, string? heading = null)
    {
        return new Message(MessageClass.ErrorMsg, text)
        {
            BoxKind = MessageBoxKind.UserAction,
            BoxHeading = heading,
        };
    }

    private static Message Problem(string text)
    {
        return new Message(MessageClass.WarningMsg, text) { BoxKind = MessageBoxKind.Background };
    }

    private static string Lines(params string[] lines) => string.Join(Environment.NewLine, lines);

    private List<string> Texts() => _shown.ConvertAll(box => box.Text);

    private MessageBoxWriter NewWriter()
    {
        return new MessageBoxWriter(_invoker, _collector, () => _owner, () => _shuttingDown)
        {
            ShowMessageBox = (owner, text, _, icon) => _shown.Add(new ShownBox(owner, text, icon)),
        };
    }

    private sealed record ShownBox(IWin32Window Owner, string Text, MessageBoxIcon Icon);

    private sealed class FakeWindow : IWin32Window
    {
        public IntPtr Handle => new IntPtr(1);
    }

    /// <summary>
    /// A message queue: a pump runs what is posted, also what is posted while it runs, and a pump
    /// inside another, as a modal box has, takes from the same queue.
    /// </summary>
    private sealed class QueueInvoker : IUiThreadInvoker
    {
        private readonly Queue<Action> _posted = new Queue<Action>();

        public bool OnUiThread { get; private set; }

        public void Post(Action action) => _posted.Enqueue(action);

        public void Send(Action action)
        {
            throw new InvalidOperationException("Send blocks the reporting thread; the writer must post.");
        }

        public void Pump(bool onUiThread = true)
        {
            bool before = OnUiThread;
            OnUiThread = onUiThread;
            while (_posted.TryDequeue(out Action? action))
            {
                action();
            }

            OnUiThread = before;
        }
    }
}
