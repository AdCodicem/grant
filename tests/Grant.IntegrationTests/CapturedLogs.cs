using System.Collections.Concurrent;
using System.Globalization;
using Serilog.Core;
using Serilog.Events;

namespace Grant.IntegrationTests;

/// <summary>Keeps every log event the hosts of a test run write, rendered as text with its properties and exception.</summary>
public sealed class CapturedLogs : ILogEventSink
{
    private readonly ConcurrentQueue<string> _events = new();

    private CapturedLogs()
    {
    }

    public static CapturedLogs Shared { get; } = new();

    public IEnumerable<string> Events => _events;

    public void Emit(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        var properties = string.Join(", ", logEvent.Properties.Select(property => $"{property.Key}={property.Value}"));
        _events.Enqueue($"{logEvent.RenderMessage(CultureInfo.InvariantCulture)} [{properties}] {logEvent.Exception}");
    }
}
