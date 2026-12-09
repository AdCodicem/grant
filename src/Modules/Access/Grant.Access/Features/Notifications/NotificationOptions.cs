using System.ComponentModel.DataAnnotations;
using Grant.Identity.Contracts;
using Microsoft.Extensions.Options;

namespace Grant.Access.Features.Notifications;

/// <summary>
/// How Grant notifies people and automations, in the <c>Notifications</c> configuration section.
/// Each channel is off until configured: email with <see cref="EmailOptions.Host"/>, webhooks with
/// <see cref="WebhookOptions.Url"/>.
/// </summary>
public sealed class NotificationOptions
{
    /// <summary>The configuration section.</summary>
    public const string Section = "Notifications";

    /// <summary>
    /// Grant's public address, such as <c>https://grant.example.com</c>, for the links of emails
    /// and webhook messages; none when unset.
    /// </summary>
    public Uri? BaseUrl { get; set; }

    /// <summary>Whether this replica sends notifications in the background; on unless set.</summary>
    public bool DispatchEnabled { get; set; } = true;

    /// <summary>How often the dispatcher looks for notifications to send: every 10 seconds unless set.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:10:00")]
    public TimeSpan DispatchInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>How many attempts a message gets before the dispatcher gives up: 10 unless set (about 18 hours).</summary>
    [Range(1, 30)]
    public int MaxAttempts { get; set; } = 10;

    /// <summary>How long a notification is kept once all its messages are sent or given up: 7 days unless set.</summary>
    [Range(typeof(TimeSpan), "1.00:00:00", "365.00:00:00")]
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(7);

    /// <summary>Email through the organization's SMTP server.</summary>
    public EmailOptions Email { get; set; } = new();

    /// <summary>Standard Webhooks messages to one endpoint.</summary>
    public WebhookOptions Webhook { get; set; } = new();
}

/// <summary>How Grant reaches the organization's SMTP server.</summary>
public sealed class EmailOptions
{
    /// <summary>The SMTP server's host name; email is off while it is unset.</summary>
    public string? Host { get; set; }

    /// <summary>The SMTP server's port: 587 unless set.</summary>
    public int Port { get; set; } = 587;

    /// <summary>How the connection is protected: STARTTLS, required, unless set.</summary>
    public SmtpSecurity Security { get; set; } = SmtpSecurity.StartTls;

    /// <summary>The account Grant signs in with, if the server asks for one.</summary>
    public string? Username { get; set; }

    /// <summary>The account's password: a secret, from the platform's secret store, never from a file in the image.</summary>
    public string? Password { get; set; }

    /// <summary>The address the emails come from, such as <c>grant@example.com</c>; required with <see cref="Host"/>.</summary>
    public string? From { get; set; }

    /// <summary>The name the emails come from: <c>Grant</c> unless set.</summary>
    public string FromName { get; set; } = "Grant";

    /// <summary>Whether email is configured.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);
}

/// <summary>How the connection to the SMTP server is protected.</summary>
public enum SmtpSecurity
{
    /// <summary>A plain connection upgraded with STARTTLS, which the server must offer (usually port 587).</summary>
    StartTls = 1,

    /// <summary>TLS from the first byte (usually port 465).</summary>
    Tls = 2,

    /// <summary>No TLS: only for a relay on the same host or network that accepts no other.</summary>
    None = 3,
}

/// <summary>Where Grant sends its webhook messages, and the secret that signs them.</summary>
public sealed class WebhookOptions
{
    /// <summary>The endpoint, an HTTPS address; webhooks are off while it is unset.</summary>
    public Uri? Url { get; set; }

    /// <summary>
    /// The signing secret, <c>whsec_</c> then 24 to 64 random bytes in base64, as Standard Webhooks
    /// defines it; required with <see cref="Url"/>. A secret, from the platform's secret store.
    /// </summary>
    public string? Secret { get; set; }

    /// <summary>Whether webhooks are configured.</summary>
    public bool IsConfigured => Url is not null;
}

/// <summary>Checks the settings that data annotations cannot: the channels' required pairs and formats.</summary>
public sealed class NotificationOptionsValidator : IValidateOptions<NotificationOptions>
{
    /// <summary>The prefix of a Standard Webhooks secret.</summary>
    public const string SecretPrefix = "whsec_";

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, NotificationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<string> failures = [];
        if (options.BaseUrl is { } baseUrl && !IsWebAddress(baseUrl, allowHttp: true))
        {
            failures.Add("Notifications:BaseUrl must be an absolute http or https address.");
        }

        var email = options.Email;
        if (email.IsConfigured)
        {
            if (email.Port is < 1 or > 65535)
            {
                failures.Add("Notifications:Email:Port must be between 1 and 65535.");
            }

            if (!Enum.IsDefined(email.Security))
            {
                failures.Add("Notifications:Email:Security must be StartTls, Tls or None.");
            }

            if (!EmailAddress.TryCreate(email.From ?? string.Empty, out _))
            {
                failures.Add("Notifications:Email:From must be an email address when Notifications:Email:Host is set.");
            }

            if (!string.IsNullOrEmpty(email.Password) && string.IsNullOrEmpty(email.Username))
            {
                failures.Add("Notifications:Email:Password needs Notifications:Email:Username.");
            }

            // Without TLS, signing in would send the account's password in clear.
            if (!string.IsNullOrEmpty(email.Username) && email.Security == SmtpSecurity.None)
            {
                failures.Add("Notifications:Email:Username needs StartTls or Tls: without TLS the password would cross the network in clear.");
            }
        }

        var webhook = options.Webhook;
        if (webhook.Url is { } url)
        {
            if (!IsWebAddress(url, allowHttp: false))
            {
                failures.Add("Notifications:Webhook:Url must be an absolute https address.");
            }

            if (!TryReadSecret(webhook.Secret, out _))
            {
                failures.Add("Notifications:Webhook:Secret must be whsec_ then 24 to 64 bytes in base64 when Notifications:Webhook:Url is set.");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    /// <summary>The key of a Standard Webhooks secret: the bytes after its prefix.</summary>
    public static bool TryReadSecret(string? secret, out byte[] key)
    {
        key = [];
        if (secret is null || !secret.StartsWith(SecretPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var encoded = secret.AsSpan(SecretPrefix.Length);
        var buffer = new byte[(encoded.Length * 3 / 4) + 3];
        if (!Convert.TryFromBase64Chars(encoded, buffer, out var written) || written is < 24 or > 64)
        {
            return false;
        }

        key = buffer[..written];
        return true;
    }

    private static bool IsWebAddress(Uri address, bool allowHttp)
        => address.IsAbsoluteUri
            && (address.Scheme == Uri.UriSchemeHttps || (allowHttp && address.Scheme == Uri.UriSchemeHttp))
            && string.IsNullOrEmpty(address.UserInfo);
}
