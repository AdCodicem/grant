using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.Inventory.Domain;

/// <summary>The display name of a registered database, unique to people rather than to machines.</summary>
[ValueObject<string>(MaxLength = 100, Description = "Display name of the database.")]
public readonly partial struct DatabaseName : IValueObjectNormalizer<string>, IValueObjectExample<DatabaseName>
{
    /// <inheritdoc />
    public static DatabaseName Example => Create("Sales (production)");

    /// <inheritdoc />
    public static string NormalizeValue(string value) => value.Trim();
}
