using System.Threading.Channels;

namespace BookMyMovie.Web.Services.Email;

public sealed record EmailInlineImage(string ContentId, string FileName, string MediaType, byte[] Content);

public sealed record EmailMessage(
    string ToAddress,
    string ToName,
    string Subject,
    string HtmlBody,
    string TextBody,
    IReadOnlyList<EmailInlineImage> InlineImages);

/// <summary>
/// In-memory hand-off between request code and <see cref="EmailSenderService"/>, so a slow or
/// unreachable mail server never delays a booking. Queued mail is lost if the app stops.
/// </summary>
public sealed class EmailQueue(ILogger<EmailQueue> logger)
{
    private readonly Channel<EmailMessage> _channel = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });

    public ChannelReader<EmailMessage> Reader => _channel.Reader;

    public void Enqueue(EmailMessage message)
    {
        if (!_channel.Writer.TryWrite(message))
        {
            logger.LogWarning("Email queue is full; dropped '{Subject}' to {To}", message.Subject, message.ToAddress);
        }
    }
}
