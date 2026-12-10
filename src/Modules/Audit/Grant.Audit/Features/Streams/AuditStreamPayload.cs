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
}
