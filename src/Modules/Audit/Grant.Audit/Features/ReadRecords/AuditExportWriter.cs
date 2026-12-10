using System.Text;
using Grant.Audit.Domain;

namespace Grant.Audit.Features.ReadRecords;

/// <summary>The formats the trail is exported in.</summary>
public enum AuditExportFormat
{
    /// <summary>JSON Lines: one record per line, in its canonical form with its hash, so it can be checked offline.</summary>
    JsonLines,

    /// <summary>CSV after RFC 4180, with a header row.</summary>
    Csv,
}

/// <summary>Writes records as JSON Lines or as CSV.</summary>
public static class AuditExportWriter
{
    private static readonly byte[] NewLine = "\n"u8.ToArray();

    private static readonly string[] Columns =
    [
        "sequence", "eventId", "occurredAt", "recordedAt", "actor", "action", "category", "outcome", "targets",
        "reason", "details", "clientAddress", "userAgent", "traceId", "previousHash", "hash",
    ];

    /// <summary>The media type of <paramref name="format"/>.</summary>
    public static string ContentType(AuditExportFormat format) => format == AuditExportFormat.Csv ? "text/csv; charset=utf-8" : "application/jsonl; charset=utf-8";

    /// <summary>The file extension of <paramref name="format"/>.</summary>
    public static string Extension(AuditExportFormat format) => format == AuditExportFormat.Csv ? "csv" : "jsonl";

    /// <summary>Writes <paramref name="records"/> to <paramref name="stream"/> in <paramref name="format"/>.</summary>
    public static async Task WriteAsync(IAsyncEnumerable<AuditRecord> records, AuditExportFormat format, Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(stream);
        if (format == AuditExportFormat.Csv)
        {
            await stream.WriteAsync(Encoding.UTF8.GetBytes(CsvLine(Columns)), cancellationToken);
        }

        await foreach (var record in records.WithCancellation(cancellationToken))
        {
            if (format == AuditExportFormat.Csv)
            {
                await stream.WriteAsync(Encoding.UTF8.GetBytes(CsvLine(CsvFields(record))), cancellationToken);
            }
            else
            {
                await stream.WriteAsync(JsonLine(record), cancellationToken);
                await stream.WriteAsync(NewLine, cancellationToken);
            }
        }
    }

    /// <summary>The record in its canonical form, with its hash, on one line.</summary>
    public static byte[] JsonLine(AuditRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var node = record.ToCanonicalNode();
        node["hash"] = record.Hash;
        return CanonicalJson.Serialize(node);
    }

    /// <summary>The record's CSV fields, in the order of the header.</summary>
    public static string?[] CsvFields(AuditRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var node = record.ToCanonicalNode();
        return
        [
            record.Sequence.ToString(System.Globalization.CultureInfo.InvariantCulture),
            (string?)node["eventId"], (string?)node["occurredAt"], (string?)node["recordedAt"], record.Actor.Value,
            record.Action, (string?)node["category"], (string?)node["outcome"], record.Targets, record.Reason,
            record.Details, record.ClientAddress, record.UserAgent, record.TraceId, record.PreviousHash, record.Hash,
        ];
    }

    /// <summary>One CSV line after RFC 4180, ended by CRLF.</summary>
    public static string CsvLine(IEnumerable<string?> fields) => string.Join(',', fields.Select(CsvField)) + "\r\n";

    // RFC 4180 quoting; a field a spreadsheet would read as a formula starts with an apostrophe (OWASP CSV injection).
    private static string CsvField(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        return value.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : value;
    }
}
