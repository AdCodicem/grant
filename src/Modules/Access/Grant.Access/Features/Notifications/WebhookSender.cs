using Grant.SharedKernel.Webhooks;
using Microsoft.Extensions.Options;

namespace Grant.Access.Features.Notifications;

/// <summary>Sends webhook messages to the operator's endpoint, signed (<see cref="StandardWebhooks"/>), without following redirects.</summary>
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
        if (settings.Url is not { } url || !StandardWebhooks.TryReadSecret(settings.Secret, out _))
        {
            throw new InvalidOperationException("Webhooks are no longer configured.");
        }

        using var request = StandardWebhooks.CreateRequest(url, settings.Secret!, MessageIdOf(notificationId), clock.GetUtcNow(), body);
        using var response = await clients.CreateClient(ClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"The webhook endpoint answered {(int)response.StatusCode}.", inner: null, response.StatusCode);
        }
    }
}
