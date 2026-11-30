using System.Text.RegularExpressions;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.SharedKernel.Auditing;

/// <summary>The actor behind a change: the OIDC subject of a user, or the system itself.</summary>
[ValueObject<string>(MaxLength = 255, Unicode = false)]
public readonly partial struct UserId : IValueObjectPatternValidator
{
    /// <summary>Printable ASCII without spaces, as an OIDC <c>sub</c> claim is.</summary>
    [GeneratedRegex("^[!-~]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex Pattern { get; }

    /// <summary>Changes made by the application itself: migrations, seeding, background jobs.</summary>
    [KnownValue(Description = "Changes made by the application itself.")]
    public static readonly UserId System = Known("system");
}
