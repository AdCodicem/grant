using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace Grant.SharedKernel.Webhooks;

/// <summary>
/// Webhook messages as <see href="https://www.standardwebhooks.com/">Standard Webhooks</see>
/// defines them: a <c>whsec_</c> secret, and an HMAC-SHA256, keyed with the secret's bytes, over the
/// message identifier, the timestamp and the body joined by dots. Every webhook Grant sends, its
/// notifications and its audit stream, is signed here.
/// </summary>
public static class StandardWebhooks
{
    /// <summary>The prefix of a Standard Webhooks secret.</summary>
    public const string SecretPrefix = "whsec_";

    /// <summary>The <c>webhook-signature</c> header's value: <c>v1,</c> then the signature in base64.</summary>
    public static string Sign(ReadOnlySpan<byte> key, string messageId, long timestamp, string body)
    {
        var signed = Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{messageId}.{timestamp}.{body}"));
        return "v1," + Convert.ToBase64String(HMACSHA256.HashData(key, signed));
    }

    /// <summary>The key of a Standard Webhooks secret: the 24 to 64 bytes in base64 after its prefix.</summary>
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

    /// <summary>
    /// A <c>POST</c> of <paramref name="body"/> (JSON) to <paramref name="url"/>, with the
    /// <c>webhook-id</c>, <c>webhook-timestamp</c> and <c>webhook-signature</c> headers, signed with
    /// <paramref name="secret"/>, whose key is wiped once used.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="secret"/> is not a Standard Webhooks secret.</exception>
    public static HttpRequestMessage CreateRequest(Uri url, string secret, string messageId, DateTimeOffset now, string body)
    {
        if (!TryReadSecret(secret, out var key))
        {
            throw new ArgumentException("The signing secret must be whsec_ then 24 to 64 bytes in base64.", nameof(secret));
        }

        var timestamp = now.ToUnixTimeSeconds();
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
        request.Headers.Add("webhook-id", messageId);
        request.Headers.Add("webhook-timestamp", timestamp.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add("webhook-signature", Sign(key, messageId, timestamp, body));
        CryptographicOperations.ZeroMemory(key);
        return request;
    }
}
