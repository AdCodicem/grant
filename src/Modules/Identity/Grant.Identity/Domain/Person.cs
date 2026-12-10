using Grant.Identity.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;

namespace Grant.Identity.Domain;

/// <summary>
/// Someone who signed in to Grant, as the newest claims their provider issued described them.
/// Grant learns of a person only from the provider: one who never signed in is unknown here, and
/// each sign-in or refresh replaces what claims issued earlier said.
/// </summary>
public sealed class Person
{
    private Person(UserId subject)
    {
        Subject = subject;
    }

    /// <summary>The person's OpenID Connect subject, unique per provider.</summary>
    public UserId Subject { get; private set; }

    /// <summary>Their display name, when the provider gives one.</summary>
    public PersonName? Name { get; private set; }

    /// <summary>Their email address, when the provider gives one.</summary>
    public EmailAddress? Email { get; private set; }

    /// <summary>The groups the newest claims carried, distinct, in ordinal order.</summary>
    public IReadOnlyList<GroupName> Groups { get; private set; } = [];

    /// <summary>
    /// When the provider issued the claims kept (the ID token's <c>iat</c>), by the provider's
    /// clock: what orders sightings, whatever the order in which they are saved.
    /// </summary>
    public DateTimeOffset ClaimsIssuedAt { get; private set; }

    /// <summary>When they last signed in or had their session refreshed, by Grant's clock.</summary>
    public DateTimeOffset LastSeenAt { get; private set; }

    /// <summary>Records a person seen for the first time.</summary>
    public static Person Record(
        UserId subject,
        PersonName? name,
        EmailAddress? email,
        IEnumerable<GroupName> groups,
        DateTimeOffset claimsIssuedAt,
        DateTimeOffset seenAt)
    {
        var person = new Person(subject);
        person.See(name, email, groups, claimsIssuedAt, seenAt);
        return person;
    }

    /// <summary>
    /// Records a sign-in or refresh handled at <paramref name="seenAt"/>, whose claims the provider
    /// issued at <paramref name="claimsIssuedAt"/>: they replace the name, email and groups unless
    /// the claims kept were issued later. Two sightings saved at once are ordered by the row
    /// version: the save that loses the race reads the other's claims and compares again.
    /// </summary>
    public void See(PersonName? name, EmailAddress? email, IEnumerable<GroupName> groups, DateTimeOffset claimsIssuedAt, DateTimeOffset seenAt)
    {
        if (seenAt > LastSeenAt)
        {
            LastSeenAt = seenAt;
        }

        if (claimsIssuedAt < ClaimsIssuedAt)
        {
            return;
        }

        Name = name;
        Email = email;
        Groups = [.. groups.Distinct().Order()];
        ClaimsIssuedAt = claimsIssuedAt;
    }
}
