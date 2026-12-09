using Grant.Identity.Contracts;
using Grant.Identity.Persistence;
using Grant.SharedKernel.Auditing;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Identity.Features.SearchPeople;

/// <summary>
/// Finds people for the screens: those whose name or email contains <paramref name="Term"/>, or
/// whose subject starts with it, case aside; and, when <paramref name="Subjects"/> is not empty,
/// only among those subjects. By name.
/// </summary>
/// <param name="Term">The text searched, trimmed and not empty, or <see langword="null"/> to resolve subjects only.</param>
/// <param name="Subjects">The subjects to resolve, or none.</param>
public sealed record SearchPeople(string? Term, IReadOnlyCollection<UserId> Subjects) : IQuery<IReadOnlyList<PersonSummary>>
{
    /// <summary>The most people a search answers.</summary>
    public const int MaxResults = 20;

    /// <summary>The longest search text.</summary>
    public const int MaxTermLength = 100;

    /// <summary>The most subjects one call resolves.</summary>
    public const int MaxSubjects = 100;
}

/// <summary>Handles <see cref="SearchPeople"/>.</summary>
public sealed class SearchPeopleHandler(IdentityDbContext db) : IQueryHandler<SearchPeople, IReadOnlyList<PersonSummary>>
{
    private const string Escape = "\\";

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<PersonSummary>> Handle(SearchPeople query, CancellationToken cancellationToken)
    {
        var people = db.People.AsNoTracking();
        if (query.Subjects.Count > 0)
        {
            var subjects = query.Subjects.Distinct().ToArray();
            people = people.Where(person => subjects.AsEnumerable().Contains(person.Subject));
        }

        if (query.Term is { } term)
        {
            // The text is matched literally: LIKE's wildcards in it are escaped.
            var literal = term.Replace(Escape, Escape + Escape, StringComparison.Ordinal)
                .Replace("%", Escape + "%", StringComparison.Ordinal)
                .Replace("_", Escape + "_", StringComparison.Ordinal);
            var anywhere = $"%{literal}%";
            var prefix = $"{literal}%";
            people = people
                .Where(person => (person.Name != null && EF.Functions.ILike(person.Name.Value.Value, anywhere, Escape))
                    || (person.Email != null && EF.Functions.ILike(person.Email.Value.Value, anywhere, Escape))
                    || EF.Functions.ILike(person.Subject.Value, prefix, Escape))
                .ByName()
                .Take(SearchPeople.MaxResults);
        }
        else
        {
            people = people.ByName();
        }

        return await people.Select(PeopleProjection.Summary).ToListAsync(cancellationToken);
    }
}
