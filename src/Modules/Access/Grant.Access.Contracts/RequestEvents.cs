using System.Text.Json.Serialization;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;

namespace Grant.Access.Contracts;

/// <summary>
/// A step of an access request's history, and the request as it stands after it. Each step a
/// request records raises one, with the step's identifier; Grant's own steps (an approval by the
/// policy, a lapse, an expiry) have <see cref="UserId.System"/> as their actor. The request's
/// members are set on every event.
/// </summary>
public abstract record AccessRequestEvent : IntegrationEvent
{
    /// <summary>The request.</summary>
    public Guid RequestId { get; init; }

    /// <summary>The database it asks access to.</summary>
    public DatabaseId DatabaseId { get; init; }

    /// <summary>Who asks.</summary>
    public UserId Requester { get; init; }

    /// <summary>The profile it asks for.</summary>
    public AccessProfile Profile { get; init; }

    /// <summary>How long the access lasts.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>When the access starts, if the requester scheduled it; otherwise it starts at approval.</summary>
    public DateTimeOffset? RequestedStart { get; init; }

    /// <summary>When its grant starts, once approved.</summary>
    public DateTimeOffset? GrantStart { get; init; }

    /// <summary>When its grant ends, once approved.</summary>
    public DateTimeOffset? GrantEnd { get; init; }

    /// <summary>How many distinct owners approve it, as its policy said at submission.</summary>
    public int ApprovalsRequired { get; init; }

    /// <summary>How many owners approved it so far.</summary>
    public int ApprovalsReceived { get; init; }

    /// <summary>The policy it is judged by, as applied at submission.</summary>
    public PolicyTerms Policy { get; init; } = null!;

    /// <summary>Whose policy that is: <c>database</c> for the database's own, <c>environment-kind</c> for its kind's.</summary>
    public string PolicySource { get; init; } = "";

    /// <summary>
    /// What the actor said: the request's reason on submission, a decision's comment, a
    /// revocation's reason. The audit trail keeps it as the record's reason.
    /// </summary>
    [JsonPropertyName("reason")]
    public string? Comment { get; init; }

    /// <inheritdoc />
    [JsonIgnore]
    public override string? Reason => Comment;

    /// <inheritdoc />
    [JsonIgnore]
    public override IReadOnlyList<AuditTarget> Targets
        => [new(AuditTarget.Request, RequestId.ToString()), new(AuditTarget.Database, DatabaseId.ToString())];
}

/// <summary>A requester submitted a request; its reason is the event's.</summary>
[IntegrationEvent("access.request.submitted")]
public sealed record RequestSubmitted : AccessRequestEvent;

/// <summary>An owner approved a request, or its policy approved it alone at submission.</summary>
[IntegrationEvent("access.request.approved")]
public sealed record RequestApproved : AccessRequestEvent
{
    /// <summary>Whether its policy approved it alone (named by <see cref="AccessRequestEvent.PolicySource"/>), rather than an owner.</summary>
    public bool ByPolicy { get; init; }

    /// <summary>Whether this approval made it a grant; an owner's may leave it waiting for another.</summary>
    public bool Granted { get; init; }
}

/// <summary>An owner refused a request, with a comment.</summary>
[IntegrationEvent("access.request.refused")]
public sealed record RequestRefused : AccessRequestEvent;

/// <summary>Its requester cancelled a request before a decision.</summary>
[IntegrationEvent("access.request.cancelled")]
public sealed record RequestCancelled : AccessRequestEvent;

/// <summary>No one decided a request in time.</summary>
[IntegrationEvent("access.request.lapsed")]
public sealed record RequestLapsed : AccessRequestEvent;

/// <summary>A grant reached its end.</summary>
[IntegrationEvent("access.grant.expired")]
public sealed record GrantExpired : AccessRequestEvent;

/// <summary>Its requester gave a grant up before its end.</summary>
[IntegrationEvent("access.grant.relinquished")]
public sealed record GrantRelinquished : AccessRequestEvent;

/// <summary>An owner or an inventory administrator ended a grant before its end, with a reason.</summary>
[IntegrationEvent("access.grant.revoked")]
public sealed record GrantRevoked : AccessRequestEvent;
