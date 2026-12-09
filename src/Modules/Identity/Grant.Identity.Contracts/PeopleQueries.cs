using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Mediator;

namespace Grant.Identity.Contracts;

/// <summary>
/// A person Grant knows: someone who signed in at least once. Their name and email are the ones
/// their last sign-in or session refresh carried, either absent when the provider gave none.
/// </summary>
/// <param name="Subject">The person's OpenID Connect subject (<c>sub</c>).</param>
/// <param name="Name">Their display name, when the provider gives one.</param>
/// <param name="Email">Their email address, when the provider gives one.</param>
public sealed record PersonSummary(UserId Subject, PersonName? Name, EmailAddress? Email);

/// <summary>
/// Resolves people by their subjects, for screens that show names instead of subjects and for
/// notifications that need an address. A subject that never signed in is left out of the answer.
/// </summary>
/// <param name="Subjects">The subjects to resolve.</param>
public sealed record FindPeople(IReadOnlyCollection<UserId> Subjects) : IQuery<IReadOnlyList<PersonSummary>>;

/// <summary>
/// The people whose last sign-in or session refresh, within <paramref name="SeenWithin"/> of now,
/// carried any of <paramref name="Groups"/>: the members of owner groups, as far as Grant knows
/// them (the M02 specification looks back <see cref="DefaultWindow"/>).
/// </summary>
/// <param name="Groups">The groups, as the provider's groups claim names them.</param>
/// <param name="SeenWithin">How far back a sign-in or refresh still counts.</param>
public sealed record FindGroupMembers(IReadOnlyCollection<GroupName> Groups, TimeSpan SeenWithin) : IQuery<IReadOnlyList<PersonSummary>>
{
    /// <summary>How far back the M02 specification looks for the members of a group: 30 days.</summary>
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromDays(30);
}
