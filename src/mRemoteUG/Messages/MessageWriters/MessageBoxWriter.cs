using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using mRemoteUG.UI;

namespace mRemoteUG.Messages.MessageWriters;

/// <summary>
/// Shows the messages that ask for a message box (<see cref="IMessage.BoxKind"/>), one box at a
/// time (ADR-0065).
/// </summary>
/// <remarks>
/// Messages are collected, and a box shows everything of one kind collected so far. Posting each
/// message as a box of its own would stack them: a posted call runs inside the message loop of a
/// box that is already open. So a call that finds a box open leaves its message to the loop in
/// <see cref="ShowPending"/>, which shows it once that box is closed.
/// </remarks>
public class MessageBoxWriter : IMessageWriter
{
    /// <summary>
    /// The most lines a box shows. A folder of a hundred unreachable machines would otherwise give
    /// a box taller than the screen, with its button below the edge.
    /// </summary>
    internal const int MaxLines = 30;

    private readonly IUiThreadInvoker _uiThreadInvoker;
    private readonly MessageCollector _messageCollector;
    private readonly Func<IWin32Window?> _ownerProvider;
    private readonly Func<bool> _isShuttingDown;
    private readonly object _gate = new object();
    private readonly List<IMessage> _pending = new List<IMessage>();

    /// <summary>Whether a box is open. Only the UI thread touches it.</summary>
    private bool _showing;

    /// <param name="uiThreadInvoker">Posts to the UI thread.</param>
    /// <param name="messageCollector">Says while the boxes are held back.</param>
    /// <param name="ownerProvider">The window that owns a box; null when none can, and then none is shown.</param>
    /// <param name="isShuttingDown">Whether the application is closing; then nothing is shown.</param>
    public MessageBoxWriter(
        IUiThreadInvoker uiThreadInvoker,
        MessageCollector messageCollector,
        Func<IWin32Window?> ownerProvider,
        Func<bool> isShuttingDown)
    {
        ArgumentNullException.ThrowIfNull(uiThreadInvoker);
        ArgumentNullException.ThrowIfNull(messageCollector);
        ArgumentNullException.ThrowIfNull(ownerProvider);
        ArgumentNullException.ThrowIfNull(isShuttingDown);

        _uiThreadInvoker = uiThreadInvoker;
        _messageCollector = messageCollector;
        _ownerProvider = ownerProvider;
        _isShuttingDown = isShuttingDown;
        messageCollector.MessageBoxesReleased += (_, _) => _uiThreadInvoker.Post(ShowPending);
    }

    /// <summary>
    /// Shows the box: owner, text, caption, icon. Tests replace it to see the call without a window.
    /// </summary>
    internal Action<IWin32Window, string, string, MessageBoxIcon> ShowMessageBox { get; set; } =
        (owner, text, caption, icon) => MessageBox.Show(owner, text, caption, MessageBoxButtons.OK, icon);

    /// <remarks>
    /// Posted, not shown here and not sent. MessageCollector runs its writers on the reporting
    /// thread: an autosave thread, an RDP callback, the PuTTY watcher. A box shown there has no
    /// owner, so it can open behind the main window, and it blocks that thread until clicked -
    /// the autosave thread while it holds the save lock. Sending would block it just the same,
    /// and while a teardown has the UI thread wedged it would never return (ADR-0005). Posted
    /// from the UI thread too, which also gets a box raised inside a COM callback out of it.
    /// </remarks>
    public void Write(IMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (message.BoxKind == MessageBoxKind.None)
        {
            return;
        }

        lock (_gate)
        {
            _pending.Add(message);
        }

        _uiThreadInvoker.Post(ShowPending);
    }

    private void ShowPending()
    {
        // ControlUiThreadInvoker runs a post inline when it has no live control left to marshal
        // through, during shutdown, which would be the reporting thread again. Show nothing then:
        // the log writer has had the message already.
        if (!_uiThreadInvoker.OnUiThread || _showing)
        {
            return;
        }

        _showing = true;
        try
        {
            while (true)
            {
                IWin32Window? owner = _isShuttingDown() ? null : _ownerProvider();
                List<IMessage> messages = TakeNextBox(owner != null);
                if (owner == null || messages.Count == 0)
                {
                    return;
                }

                Show(owner, messages);
            }
        }
        finally
        {
            _showing = false;
        }
    }

    /// <summary>
    /// Takes the messages of the next box: what the user just did first, then the background
    /// problems. Empty when there are none, or while the boxes are held back.
    /// </summary>
    /// <param name="canShow">Whether a box can be shown; if not, everything collected is dropped.</param>
    private List<IMessage> TakeNextBox(bool canShow)
    {
        lock (_gate)
        {
            if (!canShow)
            {
                _pending.Clear();
            }

            if (_pending.Count == 0 || _messageCollector.MessageBoxesHeld)
            {
                return [];
            }

            MessageBoxKind kind = _pending.Exists(message => message.BoxKind == MessageBoxKind.UserAction)
                ? MessageBoxKind.UserAction
                : MessageBoxKind.Background;
            List<IMessage> messages = _pending.FindAll(message => message.BoxKind == kind);
            _pending.RemoveAll(message => message.BoxKind == kind);
            return messages;
        }
    }

    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    private void Show(IWin32Window owner, List<IMessage> messages)
    {
        (string titleFormat, MessageBoxIcon icon) = messages.Max(message => message.Class) switch
        {
            MessageClass.ErrorMsg => (Language.strTitleError, MessageBoxIcon.Error),
            MessageClass.WarningMsg => (Language.strTitleWarning, MessageBoxIcon.Warning),
            _ => (Language.strTitleInformation, MessageBoxIcon.Information),
        };

        string boxText = TextOf(messages);
        foreach (IMessage message in messages)
        {
            if (boxText.Contains(message.Text.TrimEnd().ReplaceLineEndings(), StringComparison.Ordinal))
            {
                message.BoxShown?.Invoke();
            }
        }

        ShowMessageBox(
            owner,
            boxText,
            string.Format(CultureInfo.CurrentCulture, titleFormat, messages[0].Date),
            icon);
    }

    /// <summary>
    /// The messages one below the other, each different one once, under its heading unless the
    /// message above has the same one.
    /// </summary>
    private static string TextOf(List<IMessage> messages)
    {
        var lines = new List<string>();
        string? lastHeading = null;
        foreach ((string? heading, string text) in messages
                     .Select(message => (message.BoxHeading, message.Text.TrimEnd()))
                     .Distinct())
        {
            bool sameHeading = !string.IsNullOrEmpty(heading) && heading == lastHeading;
            if (lines.Count > 0 && !sameHeading)
            {
                lines.Add("");
            }

            if (!string.IsNullOrEmpty(heading) && !sameHeading)
            {
                lines.Add(heading);
            }

            lines.AddRange(text.ReplaceLineEndings("\n").Split('\n'));
            lastHeading = heading;
        }

        if (lines.Count > MaxLines)
        {
            lines.RemoveRange(MaxLines, lines.Count - MaxLines);
            lines.Add("");
            lines.Add(Language.strMessageBoxRestInLog);
        }

        return string.Join(Environment.NewLine, lines);
    }
}
