using System.Text.RegularExpressions;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.SharedKernel.Identity;

/// <summary>
/// A group of users as the identity provider names it in the groups claim: a name
/// (<c>dba</c>), a path (<c>/teams/dba</c>) or an object identifier (Entra ID). Compared exactly,
/// as the claim carries it.
/// </summary>
[ValueObject<string>(MaxLength = 255, Description = "Group of users, as the identity provider's groups claim names it.")]
public readonly partial struct GroupName
    : IValueObjectNormalizer<string>, IValueObjectPatternValidator, IValueObjectExample<GroupName>
{
    /// <summary>No control character; the value is trimmed first.</summary>
    [GeneratedRegex(@"^[^\p{Cc}]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex Pattern { get; }

    /// <inheritdoc />
    public static GroupName Example => Create("sales-dba");

    /// <inheritdoc />
    public static string NormalizeValue(string value) => value.Trim();
}
