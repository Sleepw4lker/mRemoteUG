using System.Diagnostics.CodeAnalysis;

namespace mRemoteUG.Messages;

[SuppressMessage("Naming", "CA1716",
    Justification = "No consumers in other languages: only this application implements or reads IMessage.")]
public interface IMessage
{
    MessageClass Class { get; set; }

    string Text { get; set; }

    /// <summary>
    /// The exception this message is about, if it is about one. Null for most messages.
    /// </summary>
    /// <remarks>
    /// Carried as the object rather than flattened into <see cref="Text"/>, so that each
    /// writer can decide how much of it to show. The log renders it in full; a message
    /// box keeps the short sentence in <see cref="Text"/>.
    /// </remarks>
    /// <summary>The exception this message reports, or null if it reports none.</summary>
    Exception? Exception { get; set; }

    DateTime Date { get; set; }

    /// <summary>
    /// Whether the message is shown in a message box. Box or not, it goes to the log, whose filter
    /// is the only one left.
    /// </summary>
    MessageBoxKind BoxKind { get; set; }

    /// <summary>
    /// A line the message box puts above <see cref="Text"/>, such as which Connection it is
    /// about, or null. The log does not get it.
    /// </summary>
    string? BoxHeading { get; set; }

    /// <summary>
    /// Called on the UI thread when a message box with this message opens, or null. Not called
    /// when no box is shown, or when the text did not fit in it.
    /// </summary>
    Action? BoxShown { get; set; }
}
