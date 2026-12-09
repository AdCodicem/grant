using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Grant.IntegrationTests.Access;

/// <summary>
/// The operator's webhook endpoint, in the process: it keeps every message the host posts, and
/// answers 204, or the failures queued with <see cref="FailNext"/>.
/// </summary>
public sealed class WebhookReceiver
{
    private readonly ConcurrentQueue<ReceivedWebhook> _received = new();
    private readonly ConcurrentQueue<HttpStatusCode> _failures = new();

    /// <summary>The signing secret the host is configured with, made for this run.</summary>
    public string Secret { get; } = "whsec_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    /// <summary>The messages it received, in order, failed ones included.</summary>
    public IReadOnlyList<ReceivedWebhook> Received => [.. _received];

    /// <summary>The messages it accepted.</summary>
    public IReadOnlyList<ReceivedWebhook> Accepted => [.. _received.Where(message => message.Status == HttpStatusCode.NoContent)];

    /// <summary>Forgets the messages and the failures still queued.</summary>
    public void Reset()
    {
        _received.Clear();
        _failures.Clear();
    }

    /// <summary>Answers the next messages with <paramref name="statuses"/>, in order.</summary>
    public void FailNext(params HttpStatusCode[] statuses)
    {
        foreach (var status in statuses)
        {
            _failures.Enqueue(status);
        }
    }

    /// <summary>A handler for the host's webhook client; disposing it leaves the receiver as it is.</summary>
    public HttpMessageHandler CreateHandler() => new Handler(this);

    /// <summary>Whether <paramref name="message"/> carries the signature Standard Webhooks expects from the secret.</summary>
    public bool IsSigned(ReceivedWebhook message)
    {
        var key = Convert.FromBase64String(Secret["whsec_".Length..]);
        var expected = "v1," + Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{message.Id}.{message.Timestamp}.{message.Body}")));
        return message.Signature.Split(' ').Contains(expected);
    }

    private async Task<HttpResponseMessage> ReceiveAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var status = _failures.TryDequeue(out var failure) ? failure : HttpStatusCode.NoContent;
        _received.Enqueue(new ReceivedWebhook(
            request.RequestUri,
            Header(request, "webhook-id"),
            Header(request, "webhook-timestamp"),
            Header(request, "webhook-signature"),
            request.Content?.Headers.ContentType?.MediaType,
            body,
            status));
        return new HttpResponseMessage(status);
    }

    private static string Header(HttpRequestMessage request, string name)
        => request.Headers.TryGetValues(name, out var values) ? string.Join(',', values) : string.Empty;

    private sealed class Handler(WebhookReceiver receiver) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => receiver.ReceiveAsync(request, cancellationToken);
    }
}

/// <summary>A message the receiver got.</summary>
/// <param name="Url">Where the host posted it.</param>
/// <param name="Id">Its <c>webhook-id</c> header.</param>
/// <param name="Timestamp">Its <c>webhook-timestamp</c> header.</param>
/// <param name="Signature">Its <c>webhook-signature</c> header.</param>
/// <param name="MediaType">Its content type.</param>
/// <param name="Body">Its body.</param>
/// <param name="Status">What the receiver answered.</param>
public sealed record ReceivedWebhook(Uri? Url, string Id, string Timestamp, string Signature, string? MediaType, string Body, HttpStatusCode Status)
{
    /// <summary>Its <c>type</c>.</summary>
    public string Type => Json.GetProperty("type").GetString() ?? string.Empty;

    /// <summary>Its <c>data</c>.</summary>
    public JsonElement Data => Json.GetProperty("data");

    private JsonElement Json => JsonElement.Parse(Body);
}
