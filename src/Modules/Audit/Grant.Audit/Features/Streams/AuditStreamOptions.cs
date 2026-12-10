using System.ComponentModel.DataAnnotations;
using Grant.SharedKernel.Webhooks;
using Microsoft.Extensions.Options;

namespace Grant.Audit.Features.Streams;

/// <summary>
/// The streams that copy the audit trail to a SIEM, in the <c>Audit:Streams</c> configuration
/// section. Each stream is off until configured: webhooks with <see cref="WebhookStreamOptions.Url"/>,
/// Syslog with <see cref="SyslogStreamOptions.Host"/>.
/// </summary>
public sealed class AuditStreamOptions
{
    /// <summary>The configuration section.</summary>
    public const string Section = "Audit:Streams";

    /// <summary>Whether this replica sends the streams in the background; on unless set. Several replicas may.</summary>
    public bool SendEnabled { get; set; } = true;

    /// <summary>How often a stream looks for records to send: every 5 seconds unless set.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:10:00")]
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How many records one run of a stream sends at most: 100 unless set.</summary>
    [Range(1, 1000)]
    public int BatchSize { get; set; } = 100;

    /// <summary>How far behind a stream may fall before the readiness check reports it: 15 minutes unless set.</summary>
    [Range(typeof(TimeSpan), "00:01:00", "7.00:00:00")]
    public TimeSpan LagWarning { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Standard Webhooks messages to one endpoint, one per record.</summary>
    public WebhookStreamOptions Webhook { get; set; } = new();

    /// <summary>RFC 5424 messages to one Syslog collector, one per record, as OCSF events.</summary>
    public SyslogStreamOptions Syslog { get; set; } = new();

    /// <summary>The names of the streams configured, which the purge waits for.</summary>
    public IReadOnlyList<string> EnabledStreams =>
    [
        .. Webhook.IsConfigured ? [WebhookAuditSink.StreamName] : Array.Empty<string>(),
        .. Syslog.IsConfigured ? [SyslogAuditSink.StreamName] : Array.Empty<string>(),
    ];
}

/// <summary>Where the webhook stream posts the records, and the secret that signs them.</summary>
public sealed class WebhookStreamOptions
{
    /// <summary>The endpoint, an HTTPS address; the stream is off while it is unset.</summary>
    public Uri? Url { get; set; }

    /// <summary>
    /// The signing secret, <c>whsec_</c> then 24 to 64 random bytes in base64, as Standard Webhooks
    /// defines it; required with <see cref="Url"/>. A secret, from the platform's secret store.
    /// </summary>
    public string? Secret { get; set; }

    /// <summary>Whether the webhook stream is configured.</summary>
    public bool IsConfigured => Url is not null;
}

/// <summary>Where the Syslog stream sends the records, and how the connection is protected.</summary>
public sealed class SyslogStreamOptions
{
    /// <summary>The collector's host name or address; the stream is off while it is unset.</summary>
    public string? Host { get; set; }

    /// <summary>The collector's port: 6514, Syslog over TLS's, unless set.</summary>
    public int Port { get; set; } = 6514;

    /// <summary>How the connection is protected: TLS unless set. Plain TCP only when the operator says so.</summary>
    public SyslogTransport Transport { get; set; } = SyslogTransport.Tls;

    /// <summary>
    /// A PEM file of the certificate authorities that may issue the collector's certificate, in
    /// place of the system's; the system's trust store unless set.
    /// </summary>
    public string? CertificateAuthorityPath { get; set; }

    /// <summary>The certificate Grant presents to the collector, a PFX file or a PEM certificate with <see cref="ClientCertificateKeyPath"/>; none unless set.</summary>
    public string? ClientCertificatePath { get; set; }

    /// <summary>The client certificate's PEM private key, when <see cref="ClientCertificatePath"/> is a PEM certificate.</summary>
    public string? ClientCertificateKeyPath { get; set; }

    /// <summary>The PFX's password, or the PEM key's when it is encrypted: a secret, from the platform's secret store.</summary>
    public string? ClientCertificatePassword { get; set; }

    /// <summary>The <c>HOSTNAME</c> field of the messages: the machine's name unless set.</summary>
    public string? Hostname { get; set; }

    /// <summary>Whether the Syslog stream is configured.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);
}

/// <summary>How the connection to the Syslog collector is protected.</summary>
public enum SyslogTransport
{
    /// <summary>TLS, as RFC 5425 defines Syslog over TLS; the collector's certificate is validated.</summary>
    Tls = 1,

    /// <summary>Plain TCP, the records in clear: only for a collector on the same host or a protected network.</summary>
    Tcp = 2,
}

/// <summary>Checks the settings that data annotations cannot: the streams' required pairs and formats.</summary>
public sealed class AuditStreamOptionsValidator : IValidateOptions<AuditStreamOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, AuditStreamOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<string> failures = [];
        var webhook = options.Webhook;
        if (webhook.Url is { } url)
        {
            if (!url.IsAbsoluteUri || url.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(url.UserInfo))
            {
                failures.Add("Audit:Streams:Webhook:Url must be an absolute https address.");
            }

            if (!StandardWebhooks.TryReadSecret(webhook.Secret, out _))
            {
                failures.Add("Audit:Streams:Webhook:Secret must be whsec_ then 24 to 64 bytes in base64 when Audit:Streams:Webhook:Url is set.");
            }
        }

        var syslog = options.Syslog;
        if (syslog.IsConfigured)
        {
            if (syslog.Port is < 1 or > 65535)
            {
                failures.Add("Audit:Streams:Syslog:Port must be between 1 and 65535.");
            }

            if (!Enum.IsDefined(syslog.Transport))
            {
                failures.Add("Audit:Streams:Syslog:Transport must be Tls or Tcp.");
            }

            if (syslog.Transport == SyslogTransport.Tcp
                && (!string.IsNullOrEmpty(syslog.ClientCertificatePath) || !string.IsNullOrEmpty(syslog.CertificateAuthorityPath)))
            {
                failures.Add("Audit:Streams:Syslog:ClientCertificatePath and CertificateAuthorityPath need Transport Tls.");
            }

            if (string.IsNullOrEmpty(syslog.ClientCertificatePath)
                && (!string.IsNullOrEmpty(syslog.ClientCertificateKeyPath) || !string.IsNullOrEmpty(syslog.ClientCertificatePassword)))
            {
                failures.Add("Audit:Streams:Syslog:ClientCertificateKeyPath and ClientCertificatePassword need ClientCertificatePath.");
            }

            if (syslog.Hostname is { } hostname && !SyslogMessage.IsPrintable(hostname, 255))
            {
                failures.Add("Audit:Streams:Syslog:Hostname must be 1 to 255 printable ASCII characters, without spaces.");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
