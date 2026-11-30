using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.Inventory.Contracts;

/// <summary>Identifies a database registered in Grant's inventory.</summary>
[ValueObject<Guid>(Description = "Identifier of a database registered in the inventory.")]
public readonly partial struct DatabaseId : IValueObjectExample<DatabaseId>
{
    /// <inheritdoc />
    public static DatabaseId Example => Create(new Guid("0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e8f"));

    /// <summary>A new identifier, ordered by creation time (UUID version 7).</summary>
    public static DatabaseId New(DateTimeOffset now) => Create(Guid.CreateVersion7(now));
}
