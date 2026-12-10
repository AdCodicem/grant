using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Serialization;

namespace Grant.Audit.Domain;

/// <summary>
/// One link of the audit trail's hash chain: an action, who did it, when, how it ended and what
/// it concerned. Appended once, never changed: the database refuses any update.
/// </summary>
public sealed class AuditRecord
{
    /// <summary>The hash the first record follows: 64 zeros.</summary>
    public const string Genesis = "0000000000000000000000000000000000000000000000000000000000000000";

    /// <summary>
    /// The longest reason kept: a longer one, such as a provider's error that anyone can post to
    /// the sign-in callback, is cut rather than failing the record.
    /// </summary>
    public const int ReasonMaxLength = 2000;

    /// <summary>The longest action name, <c>&lt;module&gt;.&lt;resource&gt;.&lt;verb&gt;</c>.</summary>
    public const int ActionMaxLength = 100;

    private static readonly JsonSerializerOptions EnumOptions = new() { Converters = { WireNames.Converter() } };

    /// <summary>For EF Core.</summary>
    private AuditRecord()
    {
        Action = string.Empty;
        Targets = "[]";
        PreviousHash = Genesis;
        Hash = Genesis;
    }

    /// <summary>The record's place in the chain: 1, 2, 3 and so on, without a gap.</summary>
    public long Sequence { get; private set; }

    /// <summary>The action's identifier: an integration event's, or a direct entry's.</summary>
    public Guid EventId { get; private set; }

    /// <summary>When the action happened, to the microsecond.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>When the trail recorded it, to the microsecond.</summary>
    public DateTimeOffset RecordedAt { get; private set; }

    /// <summary>Who did it.</summary>
    public UserId Actor { get; private set; }

    /// <summary>The action's name, <c>&lt;module&gt;.&lt;resource&gt;.&lt;verb&gt;</c>.</summary>
    public string Action { get; private set; }

    /// <summary>What kind of action it is.</summary>
    public AuditCategory Category { get; private set; }

    /// <summary>How it ended.</summary>
    public AuditOutcome Outcome { get; private set; }

    /// <summary>What it concerns, as a JSON array of <c>{"type", "id"}</c>.</summary>
    public string Targets { get; private set; }

    /// <summary>The reason or comment the actor gave.</summary>
    public string? Reason { get; private set; }

    /// <summary>What is particular to the action, as a JSON object.</summary>
    public string? Details { get; private set; }

    /// <summary>The client's IP address, for an action from a call.</summary>
    public string? ClientAddress { get; private set; }

    /// <summary>The client's user agent, for an action from a call.</summary>
    public string? UserAgent { get; private set; }

    /// <summary>The call's trace identifier, for an action from a call.</summary>
    public string? TraceId { get; private set; }

    /// <summary>The previous record's hash, or the anchor's for the first record after it.</summary>
    public string PreviousHash { get; private set; }

    /// <summary>The SHA-256 of this record's canonical form, which includes <see cref="PreviousHash"/>, in lowercase hexadecimal.</summary>
    public string Hash { get; private set; }

    /// <summary>The record of <paramref name="draft"/>, chained after <paramref name="sequence"/> - 1 whose hash is <paramref name="previousHash"/>.</summary>
    public static AuditRecord Append(AuditDraft draft, long sequence, string previousHash, DateTimeOffset recordedAt)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var record = new AuditRecord
        {
            Sequence = sequence,
            EventId = draft.EventId,
            OccurredAt = ToMicroseconds(draft.OccurredAt),
            RecordedAt = ToMicroseconds(recordedAt),
            Actor = draft.Actor,
            Action = draft.Action,
            Category = draft.Category,
            Outcome = draft.Outcome,
            Targets = new JsonArray([.. draft.Targets.Select(target => (JsonNode)new JsonObject { ["type"] = target.Type, ["id"] = target.Id })]).ToJsonString(),
            Reason = Cut(draft.Reason, ReasonMaxLength),
            Details = draft.Details?.ToJsonString(),
            ClientAddress = draft.ClientAddress,
            UserAgent = draft.UserAgent,
            TraceId = draft.TraceId,
            PreviousHash = previousHash,
        };
        record.Hash = record.ComputeHash();
        return record;
    }

    /// <summary>The hash this record should carry, recomputed from its fields.</summary>
    public string ComputeHash() => Convert.ToHexStringLower(SHA256.HashData(CanonicalJson.Serialize(ToCanonicalNode())));

    /// <summary>The record as the hash covers it, and as an export writes it (without its own hash).</summary>
    public JsonObject ToCanonicalNode() => new()
    {
        ["sequence"] = Sequence,
        ["eventId"] = EventId.ToString("D", CultureInfo.InvariantCulture),
        ["occurredAt"] = Format(OccurredAt),
        ["recordedAt"] = Format(RecordedAt),
        ["actor"] = Actor.Value,
        ["action"] = Action,
        ["category"] = WireName(Category),
        ["outcome"] = WireName(Outcome),
        ["targets"] = JsonNode.Parse(Targets),
        ["reason"] = Reason,
        ["details"] = Details is null ? null : JsonNode.Parse(Details),
        ["clientAddress"] = ClientAddress,
        ["userAgent"] = UserAgent,
        ["traceId"] = TraceId,
        ["previousHash"] = PreviousHash,
    };

    /// <summary>An instant as the chain writes it: UTC, to the microsecond, PostgreSQL's precision.</summary>
    public static string Format(DateTimeOffset instant) => instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);

    /// <summary><paramref name="instant"/> truncated to the microsecond, in UTC.</summary>
    public static DateTimeOffset ToMicroseconds(DateTimeOffset instant)
    {
        var ticks = instant.UtcTicks;
        return new DateTimeOffset(ticks - (ticks % 10), TimeSpan.Zero);
    }

    private static string? Cut(string? text, int maxLength)
    {
        if (text is null || text.Length <= maxLength)
        {
            return text;
        }

        // Never leave half of a surrogate pair at the end.
        var length = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
        return text[..length];
    }

    private static string WireName<TEnum>(TEnum value)
        where TEnum : struct, Enum
        => JsonSerializer.SerializeToElement(value, EnumOptions).GetString()!;
}

/// <summary>What a record holds before it is chained.</summary>
/// <param name="EventId">The action's identifier.</param>
/// <param name="OccurredAt">When it happened.</param>
/// <param name="Actor">Who did it.</param>
/// <param name="Action">Its name.</param>
/// <param name="Category">What kind of action it is.</param>
/// <param name="Outcome">How it ended.</param>
public sealed record AuditDraft(Guid EventId, DateTimeOffset OccurredAt, UserId Actor, string Action, AuditCategory Category, AuditOutcome Outcome)
{
    /// <summary>What it concerns.</summary>
    public IReadOnlyList<AuditTarget> Targets { get; init; } = [];

    /// <summary>The reason given.</summary>
    public string? Reason { get; init; }

    /// <summary>What is particular to the action.</summary>
    public JsonObject? Details { get; init; }

    /// <summary>The client's IP address.</summary>
    public string? ClientAddress { get; init; }

    /// <summary>The client's user agent.</summary>
    public string? UserAgent { get; init; }

    /// <summary>The call's trace identifier.</summary>
    public string? TraceId { get; init; }
}

/// <summary>Where the chain starts: the genesis, or the last record a purge removed.</summary>
public sealed class AuditAnchor
{
    /// <summary>The one row's key.</summary>
    public const int SingletonId = 1;

    /// <summary>For EF Core.</summary>
    private AuditAnchor()
    {
        Hash = AuditRecord.Genesis;
    }

    /// <summary>Always <see cref="SingletonId"/>.</summary>
    public int Id { get; private set; }

    /// <summary>The sequence number of the last record purged; 0 before any purge.</summary>
    public long Sequence { get; private set; }

    /// <summary>That record's hash; the genesis before any purge.</summary>
    public string Hash { get; private set; }

    /// <summary>When the last purge ran.</summary>
    public DateTimeOffset? PurgedAt { get; private set; }
}
