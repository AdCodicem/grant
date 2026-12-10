using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Grant.IntegrationTests.Audit;

/// <summary>
/// A Syslog collector in the process, on a loopback port: it reads RFC 5425 frames (octet
/// counting) over TLS, with a certificate for <c>localhost</c> made for the run, or over plain TCP,
/// and keeps each message. While <see cref="Down"/>, it closes every connection at once.
/// </summary>
public sealed class SyslogCollector : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly X509Certificate2? _certificate;
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentQueue<SyslogFrame> _received = new();
    private readonly Task _accepting;

    private SyslogCollector(bool tls, string directory)
    {
        if (tls)
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
            var names = new SubjectAlternativeNameBuilder();
            names.AddDnsName("localhost");
            request.CertificateExtensions.Add(names.Build());
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
            using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
            // Through PKCS#12, so the TLS stack on Linux can use the private key.
            _certificate = X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), password: null);
            CertificateAuthorityPath = Path.Combine(directory, "syslog-collector.crt");
            File.WriteAllText(CertificateAuthorityPath, created.ExportCertificatePem());
        }

        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        _accepting = AcceptAsync(_stopping.Token);
    }

    /// <summary>The port it listens on.</summary>
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>The PEM file of its certificate, which the host trusts as the collector's authority; none over plain TCP.</summary>
    public string? CertificateAuthorityPath { get; }

    /// <summary>Whether it closes every connection at once, as a collector that is down would refuse it.</summary>
    public bool Down { get; set; }

    /// <summary>The frames it received, in order.</summary>
    public IReadOnlyList<SyslogFrame> Received => [.. _received];

    /// <summary>Starts a collector over TLS, or plain TCP.</summary>
    public static SyslogCollector Start(bool tls = true) => new(tls, Directory.CreateTempSubdirectory("grant-syslog-").FullName);

    /// <summary>Forgets the frames received, and comes back up.</summary>
    public void Reset()
    {
        _received.Clear();
        Down = false;
    }

    /// <summary>Waits until it holds <paramref name="count"/> frames, for 10 seconds at most.</summary>
    public async Task<IReadOnlyList<SyslogFrame>> WaitForAsync(int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (_received.Count < count && !timeout.IsCancellationRequested)
        {
            await Task.Delay(20, CancellationToken.None);
        }

        return Received;
    }

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        _listener.Stop();
        try
        {
            await _accepting;
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // Stopped.
        }

        _stopping.Dispose();
        _certificate?.Dispose();
    }

    private async Task AcceptAsync(CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            var client = await _listener.AcceptTcpClientAsync(stopping);
            _ = Task.Run(() => ReadAsync(client, stopping), stopping);
        }
    }

    private async Task ReadAsync(TcpClient client, CancellationToken stopping)
    {
        using (client)
        {
            if (Down)
            {
                return;
            }

            try
            {
                Stream stream = client.GetStream();
                if (_certificate is not null)
                {
                    var tls = new SslStream(stream, leaveInnerStreamOpen: false);
                    await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = _certificate }, stopping);
                    stream = tls;
                }

                await using (stream)
                {
                    while (await ReadFrameAsync(stream, stopping) is { } frame)
                    {
                        _received.Enqueue(frame);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or SocketException or AuthenticationException or OperationCanceledException)
            {
                // The sender went away.
            }
        }
    }

    /// <summary>Reads <c>MSG-LEN SP SYSLOG-MSG</c>; <see langword="null"/> at the end of the stream.</summary>
    private static async Task<SyslogFrame?> ReadFrameAsync(Stream stream, CancellationToken stopping)
    {
        var length = new StringBuilder();
        var one = new byte[1];
        while (true)
        {
            if (await stream.ReadAsync(one, stopping) == 0)
            {
                return null;
            }

            if (one[0] == (byte)' ')
            {
                break;
            }

            if (one[0] is < (byte)'0' or > (byte)'9' || length.Length > 9)
            {
                throw new IOException($"Not an octet-counting frame: '{(char)one[0]}' after '{length}'.");
            }

            length.Append((char)one[0]);
        }

        var declared = int.Parse(length.ToString(), System.Globalization.CultureInfo.InvariantCulture);
        var message = new byte[declared];
        await stream.ReadExactlyAsync(message, stopping);
        return new SyslogFrame(declared, message);
    }
}

/// <summary>A frame the collector read: the length it declared and the message's bytes.</summary>
/// <param name="DeclaredLength">The <c>MSG-LEN</c> the frame declared.</param>
/// <param name="Message">The RFC 5424 message.</param>
public sealed record SyslogFrame(int DeclaredLength, byte[] Message)
{
    /// <summary>The header, up to the byte order mark that starts the message's UTF-8 body.</summary>
    public string Header => Encoding.ASCII.GetString(Message, 0, BodyStart - 3);

    /// <summary>The message's body after the byte order mark: the OCSF event.</summary>
    public string Body => Encoding.UTF8.GetString(Message, BodyStart, Message.Length - BodyStart);

    private int BodyStart => Message.AsSpan().IndexOf([(byte)0xEF, (byte)0xBB, (byte)0xBF]) + 3;
}
