using Grant.Inventory.Features.DefineEnvironment;
using Grant.Inventory.Persistence;
using Grant.SharedKernel.Concurrency;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.ListEnvironments;

/// <summary>Lists the defined environments by slug.</summary>
public sealed record ListEnvironments : IQuery<IReadOnlyList<EnvironmentDetails>>;

/// <summary>Handles <see cref="ListEnvironments"/>.</summary>
public sealed class ListEnvironmentsHandler(InventoryDbContext db) : IQueryHandler<ListEnvironments, IReadOnlyList<EnvironmentDetails>>
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<EnvironmentDetails>> Handle(ListEnvironments query, CancellationToken cancellationToken)
        => await db.Environments
            .AsNoTracking()
            .OrderBy(environment => environment.Name)
            .Select(environment => new EnvironmentDetails(
                environment.Name,
                environment.Kind,
                ResourceVersion.FromRowVersion(EF.Property<uint>(environment, RowVersions.PropertyName))))
            .ToListAsync(cancellationToken);
}
