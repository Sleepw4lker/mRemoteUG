namespace mRemoteUG.Messages;

public class Message : IMessage
{
    public MessageClass Class { get; set; }
    public string Text { get; set; }
    public DateTime Date { get; set; }
    public Exception? Exception { get; set; }
    public MessageBoxKind BoxKind { get; set; }
    public string? BoxHeading { get; set; }
    public Action? BoxShown { get; set; }

    public Message(MessageClass messageClass, string messageText, Exception? exception = null)
    {
        Class = messageClass;
        Text = messageText;
        Date = DateTime.Now;
        Exception = exception;
    }
}
