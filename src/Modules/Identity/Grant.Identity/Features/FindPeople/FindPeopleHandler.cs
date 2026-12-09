using Grant.Identity.Contracts;
using Grant.Identity.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Identity.Features.FindPeople;

/// <summary>Answers <see cref="Contracts.FindPeople"/>, the contract other modules resolve people with.</summary>
public sealed class FindPeopleHandler(IdentityDbContext db) : IQueryHandler<Contracts.FindPeople, IReadOnlyList<PersonSummary>>
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<PersonSummary>> Handle(Contracts.FindPeople query, CancellationToken cancellationToken)
    {
        if (query.Subjects.Count == 0)
        {
            return [];
        }

        var subjects = query.Subjects.Distinct().ToArray();
        return await db.People
            .AsNoTracking()
            .Where(person => subjects.AsEnumerable().Contains(person.Subject))
            .ByName()
            .Select(PeopleProjection.Summary)
            .ToListAsync(cancellationToken);
    }
}
