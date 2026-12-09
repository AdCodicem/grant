using Grant.SharedKernel.Auditing;

namespace Grant.Access.Domain;

/// <summary>One step of a request's history, recorded once and never changed.</summary>
public sealed class RequestEvent
{
    /// <summary>For EF Core.</summary>
    private RequestEvent()
    {
    }

    internal RequestEvent(AccessRequestId requestId, int sequence, RequestEventKind kind, UserId? actor, DateTimeOffset at, DecisionComment? comment)
    {
        Id = Guid.CreateVersion7(at);
        RequestId = requestId;
        Sequence = sequence;
        Kind = kind;
        Actor = actor;
        At = at;
        Comment = comment;
    }

    /// <summary>The event's identifier, ordered by its time; a notification of it keeps it.</summary>
    public Guid Id { get; private set; }

    /// <summary>The request it happened to.</summary>
    public AccessRequestId RequestId { get; private set; }

    /// <summary>Its position in the request's history, from 1: two events of the same instant keep their order.</summary>
    public int Sequence { get; private set; }

    /// <summary>What happened.</summary>
    public RequestEventKind Kind { get; private set; }

    /// <summary>Who did it; <see langword="null"/> when Grant did (a policy, a lapse, an expiry).</summary>
    public UserId? Actor { get; private set; }

    /// <summary>When it happened.</summary>
    public DateTimeOffset At { get; private set; }

    /// <summary>What its actor said, if anything.</summary>
    public DecisionComment? Comment { get; private set; }
}
