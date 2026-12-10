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

/// <summary>Where a call came from.</summary>
/// <param name="ClientAddress">The client's IP address, as the host saw it.</param>
/// <param name="UserAgent">The client's user agent.</param>
/// <param name="TraceId">The call's W3C trace identifier.</param>
public sealed record AuditSource(string? ClientAddress, string? UserAgent, string? TraceId);

/// <summary>Appends to the audit trail directly, for actions that have no transaction to share.</summary>
public interface IAuditTrail
{
    /// <summary>
    /// Appends <paramref name="entry"/> to the chain, once: an entry whose identifier is already
    /// recorded is ignored. Throws when it cannot be written: the caller fails closed.
    /// </summary>
    ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken);
}
