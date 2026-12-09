using System.Text.RegularExpressions;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.Identity.Contracts;

/// <summary>A person's display name, as the identity provider's <c>name</c> claim gives it, trimmed.</summary>
[ValueObject<string>(MaxLength = 255, Description = "Display name of a person, as the identity provider gives it.")]
public readonly partial struct PersonName
    : IValueObjectNormalizer<string>, IValueObjectPatternValidator, IValueObjectExample<PersonName>
{
    /// <summary>No control character; the value is trimmed first.</summary>
    [GeneratedRegex(@"^[^\p{Cc}]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex Pattern { get; }

    /// <inheritdoc />
    public static PersonName Example => Create("Alice Martin");

    /// <inheritdoc />
    public static string NormalizeValue(string value) => value.Trim();
}
