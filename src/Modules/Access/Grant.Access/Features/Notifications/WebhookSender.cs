using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Grant.Access.Features.Notifications;

/// <summary>
/// Signs webhook messages as Standard Webhooks defines it: an HMAC-SHA256, keyed with the secret's
/// bytes, over the message identifier, the timestamp and the body joined by dots.
/// </summary>
public static class WebhookSignature
{
    /// <summary>The <c>webhook-signature</c> header's value: <c>v1,</c> then the signature in base64.</summary>
    public static string Sign(ReadOnlySpan<byte> key, string messageId, long timestamp, string body)
    {
        var signed = Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{messageId}.{timestamp}.{body}"));
        return "v1," + Convert.ToBase64String(HMACSHA256.HashData(key, signed));
    }
}

/// <summary>Sends webhook messages to the operator's endpoint, signed, without following redirects.</summary>
public sealed class WebhookSender(IHttpClientFactory clients, IOptions<NotificationOptions> options, TimeProvider clock)
{
    /// <summary>The name of the HTTP client the module registers for webhooks.</summary>
    public const string ClientName = "Grant.Access.Webhooks";

    /// <summary>How long an attempt waits for the endpoint's answer, the attempt timeout of the service defaults' resilience handler.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>The message identifier of <paramref name="notificationId"/>'s webhook message, the same on every attempt.</summary>
    public static string MessageIdOf(Guid notificationId) => $"msg_{notificationId:N}";

    /// <summary>Sends <paramref name="body"/>; throws when the endpoint does not answer with a 2xx status.</summary>
    public async Task SendAsync(Guid notificationId, string body, CancellationToken cancellationToken)
    {
        var settings = options.Value.Webhook;
        if (settings.Url is not { } url || !NotificationOptionsValidator.TryReadSecret(settings.Secret, out var key))
        {
            throw new InvalidOperationException("Webhooks are no longer configured.");
        }

        var messageId = MessageIdOf(notificationId);
        var timestamp = clock.GetUtcNow().ToUnixTimeSeconds();
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
        request.Headers.Add("webhook-id", messageId);
        request.Headers.Add("webhook-timestamp", timestamp.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add("webhook-signature", WebhookSignature.Sign(key, messageId, timestamp, body));
        CryptographicOperations.ZeroMemory(key);

        using var response = await clients.CreateClient(ClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"The webhook endpoint answered {(int)response.StatusCode}.", inner: null, response.StatusCode);
        }
    }
}
