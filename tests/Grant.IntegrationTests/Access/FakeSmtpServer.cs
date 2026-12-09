using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MimeKit;

namespace Grant.IntegrationTests.Access;

/// <summary>
/// An SMTP server on 127.0.0.1 that speaks just enough of the protocol to accept Grant's emails,
/// without TLS or authentication, and keeps them for the tests to read. It can refuse the next
/// emails with a temporary failure, as a busy server does.
/// </summary>
public sealed class FakeSmtpServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<ReceivedEmail> _received = new();
    private readonly Task _serving;
    private int _refusals;

    private FakeSmtpServer()
    {
        _listener.Start();
        _serving = ServeAsync(_stop.Token);
    }

    /// <summary>The port it listens on.</summary>
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>The emails it accepted, in order.</summary>
    public IReadOnlyList<ReceivedEmail> Received => [.. _received];

    /// <summary>Starts a server on a free port.</summary>
    public static FakeSmtpServer Start() => new();

    /// <summary>Forgets the emails it accepted and the refusals still to come.</summary>
    public void Reset()
    {
        _received.Clear();
        Volatile.Write(ref _refusals, 0);
    }

    /// <summary>Refuses the next <paramref name="count"/> emails with a temporary failure.</summary>
    public void RefuseNext(int count) => Volatile.Write(ref _refusals, count);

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
            // Stopped.
        }

        _stop.Dispose();
    }

    private async Task ServeAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is ObjectDisposedException or SocketException)
            {
                return;
            }

            _ = Task.Run(() => TalkAsync(client, cancellationToken), cancellationToken);
        }
    }

    private async Task TalkAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using var _ = client;
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII);
        await using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 localhost fake ESMTP");
        string? from = null;
        List<string> recipients = [];
        try
        {
            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                var verb = line.Split(' ', 2)[0].ToUpperInvariant();
                switch (verb)
                {
                    case "EHLO":
                    case "HELO":
                        await writer.WriteLineAsync("250 localhost");
                        break;
                    case "MAIL":
                        from = Address(line);
                        recipients.Clear();
                        await writer.WriteLineAsync("250 OK");
                        break;
                    case "RCPT":
                        recipients.Add(Address(line));
                        await writer.WriteLineAsync("250 OK");
                        break;
                    case "DATA":
                        await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                        var data = await ReadDataAsync(reader, cancellationToken);
                        if (TryRefuse())
                        {
                            await writer.WriteLineAsync("451 Try again later");
                            break;
                        }

                        _received.Enqueue(new ReceivedEmail(from ?? string.Empty, [.. recipients], MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(data)), cancellationToken)));
                        await writer.WriteLineAsync("250 OK queued");
                        break;
                    case "QUIT":
                        await writer.WriteLineAsync("221 Bye");
                        return;
                    default:
                        // RSET, NOOP and anything else.
                        await writer.WriteLineAsync("250 OK");
                        break;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // The client went away, or the server stops.
        }
    }

    private bool TryRefuse()
    {
        while (true)
        {
            var left = Volatile.Read(ref _refusals);
            if (left <= 0)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _refusals, left - 1, left) == left)
            {
                return true;
            }
        }
    }

    private static async Task<string> ReadDataAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var data = new StringBuilder();
        while (await reader.ReadLineAsync(cancellationToken) is { } line && line != ".")
        {
            // Dot-stuffing: a line that starts with a dot was sent with one more.
            data.Append(line.StartsWith("..", StringComparison.Ordinal) ? line[1..] : line).Append("\r\n");
        }

        return data.ToString();
    }

    private static string Address(string line)
    {
        var start = line.IndexOf('<', StringComparison.Ordinal);
        var end = line.IndexOf('>', StringComparison.Ordinal);
        return start >= 0 && end > start ? line[(start + 1)..end] : string.Empty;
    }
}

/// <summary>An email the fake server accepted.</summary>
/// <param name="From">The envelope's sender.</param>
/// <param name="Recipients">The envelope's recipients.</param>
/// <param name="Message">The message itself.</param>
public sealed record ReceivedEmail(string From, IReadOnlyList<string> Recipients, MimeMessage Message)
{
    /// <summary>The message's plain text.</summary>
    public string Text => Message.TextBody ?? string.Empty;
}
