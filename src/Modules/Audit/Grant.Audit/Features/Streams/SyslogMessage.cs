using System.Globalization;
using System.Text;
using Grant.Audit.Domain;
using Grant.SharedKernel.Auditing;

namespace Grant.Audit.Features.Streams;

/// <summary>
/// A record as an RFC 5424 Syslog message carrying its OCSF event, framed for RFC 5425 (Syslog
/// over TLS) by octet counting: the message's length in bytes, a space, then the message.
/// </summary>
public static class SyslogMessage
{
    /// <summary>The facility: 13, log audit.</summary>
    public const int Facility = 13;

    /// <summary>The <c>APP-NAME</c> field.</summary>
    public const string AppName = "grant";

    private static readonly byte[] ByteOrderMark = [0xEF, 0xBB, 0xBF];

    /// <summary>
    /// The RFC 5424 message of <paramref name="record"/>: <c>&lt;PRI&gt;1 TIMESTAMP HOSTNAME grant - MSGID - </c>
    /// then the OCSF event as UTF-8 JSON after a byte order mark. <c>MSGID</c> is the OCSF class's identifier.
    /// </summary>
    public static byte[] Format(AuditRecord record, string hostname)
    {
        ArgumentNullException.ThrowIfNull(record);
        var ocsf = OcsfEvents.ToEvent(record);
        var severity = record.Outcome == AuditOutcome.Succeeded ? 6 : 5;
        var header = string.Create(
            CultureInfo.InvariantCulture,
            $"<{(Facility * 8) + severity}>1 {AuditRecord.Format(record.OccurredAt)} {hostname} {AppName} - {(int)ocsf["class_uid"]!} - ");
        return [.. Encoding.ASCII.GetBytes(header), .. ByteOrderMark, .. Encoding.UTF8.GetBytes(ocsf.ToJsonString())];
    }

    /// <summary>The octet-counting frame of <paramref name="message"/>: its length in bytes, a space, then it.</summary>
    public static byte[] Frame(byte[] message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return [.. Encoding.ASCII.GetBytes(message.Length.ToString(CultureInfo.InvariantCulture) + " "), .. message];
    }

    /// <summary>The <c>HOSTNAME</c> field for <paramref name="name"/>: printable ASCII cut to 255 characters, or <c>-</c>.</summary>
    public static string Hostname(string? name)
    {
        var printable = new string([.. (name ?? string.Empty).Where(character => character is > ' ' and <= '~').Take(255)]);
        return printable.Length == 0 ? "-" : printable;
    }

    /// <summary>Whether <paramref name="text"/> is 1 to <paramref name="maxLength"/> printable ASCII characters, as RFC 5424's header fields must be.</summary>
    public static bool IsPrintable(string text, int maxLength)
        => text.Length is > 0 && text.Length <= maxLength && text.All(character => character is > ' ' and <= '~');
}
