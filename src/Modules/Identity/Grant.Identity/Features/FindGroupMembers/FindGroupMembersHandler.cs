using Grant.Identity.Contracts;
using Grant.Identity.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Identity.Features.FindGroupMembers;

/// <summary>
/// Answers <see cref="Contracts.FindGroupMembers"/>: the people whose last sign-in or refresh,
/// recent enough, carried one of the groups. Grant cannot ask the provider who belongs to a group;
/// it knows what each person's own tokens said.
/// </summary>
public sealed class FindGroupMembersHandler(IdentityDbContext db, TimeProvider timeProvider)
    : IQueryHandler<Contracts.FindGroupMembers, IReadOnlyList<PersonSummary>>
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<PersonSummary>> Handle(Contracts.FindGroupMembers query, CancellationToken cancellationToken)
    {
        if (query.Groups.Count == 0)
        {
            return [];
        }

        var groups = query.Groups.Distinct().ToArray();
        var since = timeProvider.GetUtcNow() - query.SeenWithin;
        return await db.People
            .AsNoTracking()
            .Where(person => person.LastSeenAt >= since && person.Groups.Any(group => groups.AsEnumerable().Contains(group)))
            .ByName()
            .Select(PeopleProjection.Summary)
            .ToListAsync(cancellationToken);
    }
}
