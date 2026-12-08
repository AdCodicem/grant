using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Grant.IntegrationTests.Inventory;

/// <summary>
/// A server on 127.0.0.1 that speaks just enough of PostgreSQL's protocol to see what Grant sends
/// an impostor: it refuses TLS, or accepts it with a self-signed certificate and then asks for the
/// password, in clear or hashed with MD5.
/// </summary>
public sealed class FakePostgreSqlServer : IAsyncDisposable
{
    private const int SslRequestCode = 80877103;
    private const int GssEncryptionRequestCode = 80877104;

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly PasswordRequest? _passwordRequest;
    private readonly Task _serving;
    private int _connections;

    private FakePostgreSqlServer(PasswordRequest? passwordRequest)
    {
        _passwordRequest = passwordRequest;
        _listener.Start();
        _serving = ServeAsync(_stop.Token);
    }

    /// <summary>How the server asks for the password once TLS is up.</summary>
    public enum PasswordRequest
    {
        /// <summary>AuthenticationCleartextPassword.</summary>
        Cleartext = 3,

        /// <summary>AuthenticationMD5Password.</summary>
        Md5 = 5,

        /// <summary>AuthenticationKerberosV5, which no client supports any more.</summary>
        KerberosV5 = 2,
    }

    /// <summary>The port it listens on.</summary>
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>How many connections it accepted.</summary>
    public int Connections => Volatile.Read(ref _connections);

    /// <summary>Whether a client sent its startup message, over TLS.</summary>
    public bool StartupReceived { get; private set; }

    /// <summary>Whether a client sent anything after TLS was refused.</summary>
    public bool SentWithoutTls { get; private set; }

    /// <summary>The password message a client answered with, if one did.</summary>
    public string? ReceivedPassword { get; private set; }

    /// <summary>A server that answers no to TLS.</summary>
    public static FakePostgreSqlServer RefusingTls() => new(passwordRequest: null);

    /// <summary>A server that accepts TLS, then asks for the password.</summary>
    public static FakePostgreSqlServer AskingForPassword(PasswordRequest request) => new(request);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        try
        {
            await _serving;
        }
        catch (OperationCanceledException)
        {
            // Stopped while waiting for a client.
        }

        _stop.Dispose();
    }

    private async Task ServeAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            using var client = await _listener.AcceptTcpClientAsync(cancellationToken);
            Interlocked.Increment(ref _connections);
            try
            {
                await HandleAsync(client.GetStream(), cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or SocketException or System.Security.Authentication.AuthenticationException)
            {
                // The client hung up, as Grant should.
            }
        }
    }

    private async Task HandleAsync(NetworkStream network, CancellationToken cancellationToken)
    {
        var request = new byte[8];
        while (true)
        {
            await network.ReadExactlyAsync(request, cancellationToken);
            var code = BinaryPrimitives.ReadInt32BigEndian(request.AsSpan(4));
            if (code == GssEncryptionRequestCode)
            {
                await network.WriteAsync("N"u8.ToArray(), cancellationToken);
                continue;
            }

            if (code != SslRequestCode || _passwordRequest is not { } passwordRequest)
            {
                if (code == SslRequestCode)
                {
                    await network.WriteAsync("N"u8.ToArray(), cancellationToken);
                    SentWithoutTls = await network.ReadAsync(new byte[1], cancellationToken) > 0;
                }
                else
                {
                    SentWithoutTls = true;
                }

                return;
            }

            await network.WriteAsync("S"u8.ToArray(), cancellationToken);
            await using var tls = new SslStream(network, leaveInnerStreamOpen: true);
            using var certificate = CreateCertificate();
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, cancellationToken);
            await AskForPasswordAsync(tls, passwordRequest, cancellationToken);
            return;
        }
    }

    private async Task AskForPasswordAsync(Stream stream, PasswordRequest passwordRequest, CancellationToken cancellationToken)
    {
        // The startup message: its length, itself included, then the protocol version and parameters.
        var length = new byte[4];
        await stream.ReadExactlyAsync(length, cancellationToken);
        await stream.ReadExactlyAsync(new byte[BinaryPrimitives.ReadInt32BigEndian(length) - 4], cancellationToken);
        StartupReceived = true;

        // 'R', the length, the request's code and, for MD5, a salt.
        byte[] authentication = passwordRequest == PasswordRequest.Md5
            ? [(byte)'R', 0, 0, 0, 12, 0, 0, 0, 5, 1, 2, 3, 4]
            : [(byte)'R', 0, 0, 0, 8, 0, 0, 0, (byte)passwordRequest];
        await stream.WriteAsync(authentication, cancellationToken);
        await stream.FlushAsync(cancellationToken);

        // A client that complies answers a PasswordMessage: 'p', its length, the password and a NUL.
        var type = new byte[1];
        if (await stream.ReadAsync(type, cancellationToken) == 1 && type[0] == (byte)'p')
        {
            await stream.ReadExactlyAsync(length, cancellationToken);
            var body = new byte[BinaryPrimitives.ReadInt32BigEndian(length) - 4];
            await stream.ReadExactlyAsync(body, cancellationToken);
            ReceivedPassword = Encoding.UTF8.GetString(body).TrimEnd('\0');
        }
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=fake-postgresql", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        var now = TimeProvider.System.GetUtcNow();
        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        // SslStream needs a certificate whose key it can use as a server on every platform.
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), password: null);
    }
}
