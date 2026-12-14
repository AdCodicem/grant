using System.Text.Json.Nodes;
using Grant.SharedKernel.Auditing;

namespace Grant.Audit.Contracts;

/// <summary>
/// An action to record that changes nothing in another module: a read, a sign-out, a refused
/// call. Changes reach the trail as integration events, through their module's outbox.
/// </summary>
/// <param name="Id">The action's identifier, a version 7 UUID: appending it twice records it once.</param>
/// <param name="OccurredAt">When it happened.</param>
/// <param name="Actor">Who did it.</param>
/// <param name="Action">Its name, <c>&lt;module&gt;.&lt;resource&gt;.&lt;verb&gt;</c>.</param>
/// <param name="Category">What kind of action it is.</param>
/// <param name="Outcome">How it ended.</param>
public sealed record AuditEntry(Guid Id, DateTimeOffset OccurredAt, UserId Actor, string Action, AuditCategory Category, AuditOutcome Outcome)
{
    /// <summary>What it concerns.</summary>
    public IReadOnlyList<AuditTarget> Targets { get; init; } = [];

    /// <summary>The reason the actor gave, if any.</summary>
    public string? Reason { get; init; }

    /// <summary>What is particular to the action, as a JSON object; never a secret.</summary>
    public JsonObject? Details { get; init; }

    /// <summary>Where the call came from, for an action from a call.</summary>
    public AuditSource? Source { get; init; }
}

/// <summary>Appends to the audit trail directly, for actions that have no transaction to share.</summary>
public interface IAuditTrail
{
    /// <summary>
    /// Appends <paramref name="entry"/> to the chain, once: an entry whose identifier is already
    /// recorded is ignored. Throws when it cannot be written: the caller fails closed.
    /// </summary>
    ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken);
}

/// <summary>
/// Counts entries instead of appending each one, for actions anyone can repeat at will, such as an
/// anonymous call refused: one record per client address, action and reason is appended per
/// interval, with the number of calls it stands for, so the number of appends stays bounded
/// whatever the number of calls.
/// </summary>
public interface IAuditCounter
{
    /// <summary>
    /// Counts <paramref name="entry"/>: the first entry of an interval is the one recorded, with
    /// <c>count</c> and <c>lastAt</c> added to its details. Never touches the database.
    /// </summary>
    void Count(AuditEntry entry);
}
