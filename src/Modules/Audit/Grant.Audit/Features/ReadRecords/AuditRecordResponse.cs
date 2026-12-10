using System.Text.Json;
using Grant.Audit.Domain;
using Grant.SharedKernel.Auditing;

namespace Grant.Audit.Features.ReadRecords;

/// <summary>One record of the audit trail, as the API answers it.</summary>
/// <param name="Sequence">Its place in the chain.</param>
/// <param name="EventId">The action's identifier.</param>
/// <param name="OccurredAt">When the action happened.</param>
/// <param name="RecordedAt">When the trail recorded it.</param>
/// <param name="Actor">Who did it.</param>
/// <param name="Action">Its name.</param>
/// <param name="Category">Its category.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="Targets">What it concerns.</param>
/// <param name="Reason">The reason or comment given.</param>
/// <param name="Details">What is particular to the action.</param>
/// <param name="ClientAddress">The client's IP address.</param>
/// <param name="UserAgent">The client's user agent.</param>
/// <param name="TraceId">The call's trace identifier.</param>
/// <param name="PreviousHash">The previous record's hash.</param>
/// <param name="Hash">This record's hash.</param>
public sealed record AuditRecordResponse(
    long Sequence,
    Guid EventId,
    DateTimeOffset OccurredAt,
    DateTimeOffset RecordedAt,
    string Actor,
    string Action,
    AuditCategory Category,
    AuditOutcome Outcome,
    IReadOnlyList<AuditTarget> Targets,
    string? Reason,
    JsonElement? Details,
    string? ClientAddress,
    string? UserAgent,
    string? TraceId,
    string PreviousHash,
    string Hash)
{
    private static readonly JsonSerializerOptions TargetOptions = new(JsonSerializerDefaults.Web);

    /// <summary>The response for <paramref name="record"/>.</summary>
    public static AuditRecordResponse From(AuditRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new(
            record.Sequence,
            record.EventId,
            record.OccurredAt,
            record.RecordedAt,
            record.Actor.Value,
            record.Action,
            record.Category,
            record.Outcome,
            JsonSerializer.Deserialize<List<AuditTarget>>(record.Targets, TargetOptions) ?? [],
            record.Reason,
            record.Details is null ? null : JsonSerializer.Deserialize<JsonElement>(record.Details),
            record.ClientAddress,
            record.UserAgent,
            record.TraceId,
            record.PreviousHash,
            record.Hash);
    }
}

/// <summary>A page of records, newest first.</summary>
/// <param name="Items">The records.</param>
/// <param name="NextCursor">The <c>before</c> to pass for the next page; <see langword="null"/> on the last one.</param>
public sealed record AuditRecordPage(IReadOnlyList<AuditRecordResponse> Items, long? NextCursor);
