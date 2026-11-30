using System.Text.RegularExpressions;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.Inventory.Domain;

/// <summary>The environment a database belongs to (<c>production</c>, <c>staging</c>, ...), as a lowercase slug.</summary>
[ValueObject<string>(MaxLength = 50, Unicode = false, Description = "Environment the database belongs to, as a lowercase slug.")]
public readonly partial struct EnvironmentName
    : IValueObjectNormalizer<string>, IValueObjectPatternValidator, IValueObjectExample<EnvironmentName>
{
    /// <inheritdoc />
    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex Pattern { get; }

    /// <inheritdoc />
    public static EnvironmentName Example => Create("production");

    /// <inheritdoc />
    public static string NormalizeValue(string value) => value.Trim().ToLowerInvariant();
}
