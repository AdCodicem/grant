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

    /// <summary>Changes made by the application itself: migrations, seeding, background jobs, its policies.</summary>
    [KnownValue(Description = "Changes made by the application itself.")]
    public static readonly UserId System = Known("grant");

    /// <summary>A caller who is not signed in, in the audit trail.</summary>
    [KnownValue(Description = "A caller who is not signed in.")]
    public static readonly UserId Anonymous = Known("anonymous");

    /// <summary>
    /// The subjects only Grant uses, and <c>system</c>, which it used before: a session whose
    /// subject is one of them is refused, so that a user and Grant are never confused.
    /// </summary>
    public static IReadOnlySet<string> ReservedSubjects { get; } = new HashSet<string>(["grant", "system", "anonymous"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="subject"/> is reserved to Grant.</summary>
    public static bool IsReserved(string? subject) => subject is not null && ReservedSubjects.Contains(subject);
}
