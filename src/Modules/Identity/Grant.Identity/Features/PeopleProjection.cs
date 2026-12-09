using System.Linq.Expressions;
using Grant.Identity.Contracts;
using Grant.Identity.Domain;

namespace Grant.Identity.Features;

internal static class PeopleProjection
{
    /// <summary>A person as the directory's queries answer it.</summary>
    public static readonly Expression<Func<Person, PersonSummary>> Summary
        = person => new PersonSummary(person.Subject, person.Name, person.Email);

    /// <summary>By name, people without one last, then by subject, so that the order is total.</summary>
    public static IOrderedQueryable<Person> ByName(this IQueryable<Person> people)
        => people.OrderBy(person => person.Name == null).ThenBy(person => person.Name).ThenBy(person => person.Subject);
}
