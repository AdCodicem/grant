using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.Inventory.Domain;

/// <summary>The name of the database on its server (the catalog), as the engine knows it.</summary>
[ValueObject<string>(MaxLength = 128, Description = "Name of the database on its server.")]
public readonly partial struct CatalogName : IValueObjectNormalizer<string>, IValueObjectExample<CatalogName>
{
    /// <inheritdoc />
    public static CatalogName Example => Create("sales");

    /// <inheritdoc />
    public static string NormalizeValue(string value) => value.Trim();
}
