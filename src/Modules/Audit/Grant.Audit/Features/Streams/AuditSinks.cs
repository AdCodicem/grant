using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Grant.Audit.Domain;
using Grant.SharedKernel.Webhooks;
using Microsoft.Extensions.Options;

namespace Grant.Audit.Features.Streams;

/// <summary>A stream that copies the audit trail to a SIEM, once the operator configures it.</summary>
public interface IAuditSink
{
    /// <summary>The stream's name, which keys its cursor.</summary>
    string Name { get; }

    /// <summary>Whether the operator configured it.</summary>
    bool IsConfigured { get; }

    /// <summary>Opens a connection for one run of sends.</summary>
    Task<IAuditSinkConnection> OpenAsync(CancellationToken cancellationToken);
}

/// <summary>One run's connection to a stream's receiver.</summary>
public interface IAuditSinkConnection : IAsyncDisposable
{
    /// <summary>Sends <paramref name="record"/>; throws when the receiver did not take it.</summary>
    Task SendAsync(AuditRecord record, CancellationToken cancellationToken);
}

/// <summary>
/// Posts each record to the operator's endpoint as a Standard Webhooks message, signed as the
/// notifications are, under the record's event identifier, with the record's canonical form and
/// its hash as the body.
/// </summary>
public sealed class WebhookAuditSink(IHttpClientFactory clients, IOptions<AuditStreamOptions> options, TimeProvider clock) : IAuditSink
{
    /// <summary>The stream's name.</summary>
    public const string StreamName = "webhook";

    /// <summary>The name of the HTTP client the module registers for the stream.</summary>
    public const string ClientName = "Grant.Audit.Webhooks";

    /// <summary>How long an attempt waits for the endpoint's answer.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <inheritdoc />
    public string Name => StreamName;

    /// <inheritdoc />
    public bool IsConfigured => options.Value.Webhook.IsConfigured;

    /// <inheritdoc />
    public Task<IAuditSinkConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value.Webhook;
        if (settings.Url is not { } url || settings.Secret is not { } secret)
        {
            throw new InvalidOperationException("The webhook stream is not configured.");
        }

        return Task.FromResult<IAuditSinkConnection>(new Connection(clients.CreateClient(ClientName), url, secret, clock));
    }

    private sealed class Connection(HttpClient client, Uri url, string secret, TimeProvider clock) : IAuditSinkConnection
    {
        public async Task SendAsync(AuditRecord record, CancellationToken cancellationToken)
        {
            var body = Encoding.UTF8.GetString(AuditStreamPayload.WebhookBody(record));
            using var request = StandardWebhooks.CreateRequest(url, secret, record.EventId.ToString("D"), clock.GetUtcNow(), body);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"The audit webhook endpoint answered {(int)response.StatusCode}.", inner: null, response.StatusCode);
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>
/// Sends each record to the operator's Syslog collector as an RFC 5424 message carrying its OCSF
/// event, over TLS (RFC 5425), or plain TCP when the operator chose it, framed by octet counting.
/// </summary>
public sealed class SyslogAuditSink(IOptions<AuditStreamOptions> options) : IAuditSink
{
    /// <summary>The stream's name.</summary>
    public const string StreamName = "syslog";

    /// <summary>How long connecting, the TLS handshake, or a write may take.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <inheritdoc />
    public string Name => StreamName;

    /// <inheritdoc />
    public bool IsConfigured => options.Value.Syslog.IsConfigured;

    /// <inheritdoc />
    public async Task<IAuditSinkConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value.Syslog;
        if (settings.Host is not { Length: > 0 } host)
        {
            throw new InvalidOperationException("The Syslog stream is not configured.");
        }

        var hostname = SyslogMessage.Hostname(settings.Hostname ?? Environment.MachineName);
        var client = new TcpClient();
        try
        {
            using (var connecting = Limit(cancellationToken))
            {
                await client.ConnectAsync(host, settings.Port, connecting.Token);
            }

            if (settings.Transport == SyslogTransport.Tcp)
            {
                return new Connection(client, client.GetStream(), hostname);
            }

            var tls = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
            try
            {
                using var handshake = Limit(cancellationToken);
                await tls.AuthenticateAsClientAsync(TlsOptions(host, settings), handshake.Token);
                return new Connection(client, tls, hostname);
            }
            catch
            {
                await tls.DisposeAsync();
                throw;
            }
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static SslClientAuthenticationOptions TlsOptions(string host, SyslogStreamOptions settings)
    {
        var tls = new SslClientAuthenticationOptions { TargetHost = host };
        if (settings.CertificateAuthorityPath is { Length: > 0 } authorities)
        {
            var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust };
            policy.CustomTrustStore.ImportFromPemFile(authorities);
            tls.CertificateChainPolicy = policy;
        }

        if (settings.ClientCertificatePath is { Length: > 0 } path)
        {
            tls.ClientCertificates = [LoadClientCertificate(path, settings.ClientCertificateKeyPath, settings.ClientCertificatePassword)];
        }

        return tls;
    }

    private static X509Certificate2 LoadClientCertificate(string path, string? keyPath, string? password)
    {
        try
        {
            return keyPath is { Length: > 0 }
                ? password is { Length: > 0 }
                    ? X509Certificate2.CreateFromEncryptedPemFile(path, password, keyPath)
                    : X509Certificate2.CreateFromPemFile(path, keyPath)
                : X509CertificateLoader.LoadPkcs12FromFile(path, password);
        }
        catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException)
        {
            // The message names the file, never the password.
            throw new InvalidOperationException($"The Syslog stream's client certificate could not be loaded from '{path}': {exception.Message}", exception);
        }
    }

    private static CancellationTokenSource Limit(CancellationToken cancellationToken)
    {
        var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limited.CancelAfter(Timeout);
        return limited;
    }

    private sealed class Connection(TcpClient client, Stream stream, string hostname) : IAuditSinkConnection
    {
        public async Task SendAsync(AuditRecord record, CancellationToken cancellationToken)
        {
            using var writing = Limit(cancellationToken);
            await stream.WriteAsync(SyslogMessage.Frame(SyslogMessage.Format(record, hostname)), writing.Token);
            await stream.FlushAsync(writing.Token);
        }

        public async ValueTask DisposeAsync()
        {
            await stream.DisposeAsync();
            client.Dispose();
        }
    }
}
