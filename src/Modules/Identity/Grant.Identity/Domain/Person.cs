using Grant.Identity.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;

namespace Grant.Identity.Domain;

/// <summary>
/// Someone who signed in to Grant, as their last sign-in or session refresh described them. Grant
/// learns of a person only from the provider: one who never signed in is unknown here, and each
/// sign-in or refresh replaces what an earlier one said.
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

    /// <summary>The groups their last sign-in or refresh carried, distinct, in ordinal order.</summary>
    public IReadOnlyList<GroupName> Groups { get; private set; } = [];

    /// <summary>When they last signed in or had their session refreshed.</summary>
    public DateTimeOffset LastSeenAt { get; private set; }

    /// <summary>Records a person seen for the first time.</summary>
    public static Person Record(UserId subject, PersonName? name, EmailAddress? email, IEnumerable<GroupName> groups, DateTimeOffset seenAt)
    {
        var person = new Person(subject);
        person.See(name, email, groups, seenAt);
        return person;
    }

    /// <summary>
    /// Replaces what Grant knows of the person with what a sign-in or refresh at
    /// <paramref name="seenAt"/> said. A sighting older than the last saved one changes nothing.
    /// It is no lock: two refreshes saved at once, or handled out of order, can leave the groups
    /// of the earlier one until the next refresh (#96). Only email recipients read them;
    /// authorization reads the session.
    /// </summary>
    public void See(PersonName? name, EmailAddress? email, IEnumerable<GroupName> groups, DateTimeOffset seenAt)
    {
        if (seenAt < LastSeenAt)
        {
            return;
        }

        Name = name;
        Email = email;
        Groups = [.. groups.Distinct().Order()];
        LastSeenAt = seenAt;
    }
}
