using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.Access.Domain;

/// <summary>Identifies an access request, and the grant it becomes once approved.</summary>
[ValueObject<Guid>(Description = "Identifier of an access request.")]
public readonly partial struct AccessRequestId : IValueObjectExample<AccessRequestId>
{
    /// <inheritdoc />
    public static AccessRequestId Example => Create(new Guid("0194f0c2-7a10-7d2e-8b3c-4d5e6f708192"));

    /// <summary>A new identifier, ordered by creation time (UUID version 7).</summary>
    public static AccessRequestId New(DateTimeOffset now) => Create(Guid.CreateVersion7(now));
}
