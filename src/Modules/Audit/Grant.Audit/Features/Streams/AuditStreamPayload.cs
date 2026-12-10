using Grant.Audit.Domain;

namespace Grant.Audit.Features.Streams;

/// <summary>
/// A record as the streams send it: its canonical form with its own <c>hash</c> added, serialized
/// canonically, so a receiver removes <c>hash</c>, hashes the rest and checks the chain.
/// </summary>
public static class AuditStreamPayload
{
    /// <summary>The canonical form of <paramref name="record"/> with its hash, as UTF-8 bytes.</summary>
    public static byte[] Serialize(AuditRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var node = record.ToCanonicalNode();
        node["hash"] = record.Hash;
        return CanonicalJson.Serialize(node);
    }

    /// <summary>The webhook message's type.</summary>
    public const string WebhookType = "audit.record";

    /// <summary>
    /// The body of the webhook message of <paramref name="record"/>: <c>{ "type", "timestamp", "data" }</c>,
    /// as Standard Webhooks suggests and as Grant's notifications are, with the record and its hash as <c>data</c>.
    /// </summary>
    public static byte[] WebhookBody(AuditRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var data = record.ToCanonicalNode();
        data["hash"] = record.Hash;
        return CanonicalJson.Serialize(new System.Text.Json.Nodes.JsonObject
        {
            ["type"] = WebhookType,
            ["timestamp"] = AuditRecord.Format(record.OccurredAt),
            ["data"] = data,
        });
    }
}
