using Grant.Identity.Contracts;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using MimeKit.Text;

namespace Grant.Access.Features.Notifications;

/// <summary>
/// Sends plain-text emails through the organization's SMTP server. One connection serves a whole
/// dispatch run: opened at the first email, closed when the run's scope ends or an email fails.
/// </summary>
public sealed class SmtpEmailSender(IOptions<NotificationOptions> options, TimeProvider clock) : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private SmtpClient? _client;

    /// <summary>Sends <paramref name="body"/> to <paramref name="recipient"/>; throws when the server refuses it.</summary>
    public async Task SendAsync(EmailAddress recipient, string subject, string body, CancellationToken cancellationToken)
    {
        var settings = options.Value.Email;
        if (!settings.IsConfigured || settings.From is not { } from)
        {
            throw new InvalidOperationException("Email is no longer configured.");
        }

        using var message = new MimeMessage
        {
            Subject = subject,
            Date = clock.GetUtcNow(),
            Body = new TextPart(TextFormat.Plain) { Text = body },
        };
        message.From.Add(new MailboxAddress(settings.FromName, from));
        message.To.Add(new MailboxAddress(string.Empty, recipient.Value));
        try
        {
            var client = await ConnectAsync(settings, cancellationToken);
            await client.SendAsync(message, cancellationToken);
        }
        catch (Exception)
        {
            // A connection in an unknown state serves no other email: the next one reconnects.
            await DisconnectAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => new(DisconnectAsync());

    private async Task<SmtpClient> ConnectAsync(EmailOptions settings, CancellationToken cancellationToken)
    {
        if (_client is { IsConnected: true } connected)
        {
            return connected;
        }

        var client = new SmtpClient { Timeout = (int)Timeout.TotalMilliseconds };
        _client = client;
        var security = settings.Security switch
        {
            SmtpSecurity.Tls => SecureSocketOptions.SslOnConnect,
            SmtpSecurity.None => SecureSocketOptions.None,
            _ => SecureSocketOptions.StartTls,
        };
        await client.ConnectAsync(settings.Host ?? string.Empty, settings.Port, security, cancellationToken);
        if (!string.IsNullOrEmpty(settings.Username))
        {
            await client.AuthenticateAsync(settings.Username, settings.Password ?? string.Empty, cancellationToken);
        }

        return client;
    }

    private async Task DisconnectAsync()
    {
        if (_client is not { } client)
        {
            return;
        }

        _client = null;
        try
        {
            if (client.IsConnected)
            {
                await client.DisconnectAsync(quit: true, CancellationToken.None);
            }
        }
        catch (Exception exception) when (exception is IOException or ProtocolException or SmtpProtocolException or OperationCanceledException)
        {
            // Closing a broken connection: nothing more to do.
        }
        finally
        {
            client.Dispose();
        }
    }
}
