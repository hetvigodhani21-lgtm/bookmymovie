using BookMyMovie.Web.Options;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace BookMyMovie.Web.Services.Email;

/// <summary>
/// Sends queued emails over SMTP (MailKit). When no SMTP host is configured, or the recipient is on a
/// reserved test domain such as the seeded *@bookmymovie.local accounts, the email is written as an
/// .eml file to the pickup directory instead (any mail client can open it) so demo data never bounces
/// through a real mail provider.
/// </summary>
public sealed class EmailSenderService(
    EmailQueue queue,
    IOptions<EmailOptions> options,
    IWebHostEnvironment environment,
    ILogger<EmailSenderService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await SendAsync(message, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Failed to send email '{Subject}' to {To}", message.Subject, message.ToAddress);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var mime = BuildMessage(message, settings);

        if (settings.Smtp.IsConfigured && IsDeliverable(message.ToAddress))
        {
            using var client = new SmtpClient();
            await client.ConnectAsync(settings.Smtp.Host, settings.Smtp.Port, SecureSocketOptions.Auto, cancellationToken);
            if (!string.IsNullOrEmpty(settings.Smtp.UserName))
            {
                await client.AuthenticateAsync(settings.Smtp.UserName, settings.Smtp.Password ?? string.Empty, cancellationToken);
            }

            await client.SendAsync(mime, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
            logger.LogInformation("Sent email '{Subject}' to {To}", message.Subject, message.ToAddress);
            return;
        }

        var directory = Path.Combine(environment.ContentRootPath, settings.PickupDirectory);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.eml");
        await mime.WriteToAsync(path, cancellationToken);
        logger.LogInformation(
            "{Reason}; saved email '{Subject}' to {To} as {Path}",
            settings.Smtp.IsConfigured ? "Recipient is on a test domain" : "SMTP is not configured",
            message.Subject,
            message.ToAddress,
            path);
    }

    /// <summary>False for reserved, non-routable domains (RFC 2606 / 6761), e.g. the seeded demo accounts.</summary>
    private static bool IsDeliverable(string address)
    {
        var domain = address[(address.LastIndexOf('@') + 1)..].TrimEnd('.').ToLowerInvariant();
        string[] reserved = ["local", "localhost", "test", "example", "invalid"];
        return !reserved.Any(tld => domain == tld || domain.EndsWith("." + tld, StringComparison.Ordinal))
               && domain is not ("example.com" or "example.org" or "example.net");
    }

    private static MimeMessage BuildMessage(EmailMessage message, EmailOptions settings)
    {
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
        mime.To.Add(new MailboxAddress(message.ToName, message.ToAddress));
        mime.Subject = message.Subject;

        var body = new BodyBuilder { TextBody = message.TextBody, HtmlBody = message.HtmlBody };
        foreach (var image in message.InlineImages)
        {
            var resource = body.LinkedResources.Add(image.FileName, image.Content, ContentType.Parse(image.MediaType));
            resource.ContentId = image.ContentId;
        }

        mime.Body = body.ToMessageBody();
        return mime;
    }
}
