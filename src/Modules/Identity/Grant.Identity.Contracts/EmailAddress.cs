using System.Text.RegularExpressions;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.Identity.Contracts;

/// <summary>
/// A person's email address, as the identity provider's <c>email</c> claim gives it: where Grant
/// sends the notifications that concern them. Kept as the provider writes it, trimmed.
/// </summary>
[ValueObject<string>(MaxLength = 254, SchemaFormat = "email", Description = "Email address, as the identity provider gives it.")]
public readonly partial struct EmailAddress
    : IValueObjectNormalizer<string>, IValueObjectPatternValidator, IValueObjectExample<EmailAddress>
{
    /// <summary>A local part, one <c>@</c> and a domain with a dot; no space or control character.</summary>
    [GeneratedRegex(@"^[^@\s\p{Cc}]+@[^@\s\p{Cc}]+\.[^@\s\p{Cc}]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex Pattern { get; }

    /// <inheritdoc />
    public static EmailAddress Example => Create("alice@example.com");

    /// <inheritdoc />
    public static string NormalizeValue(string value) => value.Trim();
}
