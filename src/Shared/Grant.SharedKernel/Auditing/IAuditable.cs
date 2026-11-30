namespace Grant.SharedKernel.Auditing;

/// <summary>
/// An entity whose creation and last change are recorded. The fields are set by
/// <see cref="AuditInterceptor"/>, never by hand.
/// </summary>
public interface IAuditable
{
    /// <summary>Who created the entity.</summary>
    UserId CreatedBy { get; }

    /// <summary>When the entity was created.</summary>
    DateTimeOffset CreatedAt { get; }

    /// <summary>Who changed the entity last.</summary>
    UserId ModifiedBy { get; }

    /// <summary>When the entity was changed last.</summary>
    DateTimeOffset ModifiedAt { get; }
}
