using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Concurrency;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Grant.Inventory.Features.DefineEnvironment;

/// <summary>Defines an environment, or changes the kind of one already defined.</summary>
/// <param name="Name">The environment's slug.</param>
/// <param name="Kind">Whether it is production.</param>
/// <param name="Version">
/// The version a change of kind was made from; <see langword="null"/> when the client named none,
/// as it does to define an environment it has not seen.
/// </param>
public sealed record DefineEnvironment(EnvironmentName Name, EnvironmentKind Kind, ResourceVersion? Version) : ICommand<DefineEnvironmentOutcome>;

/// <summary>An environment, as read.</summary>
/// <param name="Name">The slug.</param>
/// <param name="Kind">Whether it is production.</param>
/// <param name="Version">Its version, which a change of its kind sends back in <c>If-Match</c>.</param>
public sealed record EnvironmentDetails(EnvironmentName Name, EnvironmentKind Kind, ResourceVersion Version);

/// <summary>The environment did not exist and was defined.</summary>
/// <param name="Environment">The new environment.</param>
public sealed record EnvironmentDefined(EnvironmentDetails Environment);

/// <summary>The environment existed; its kind is now the one given.</summary>
/// <param name="Environment">The environment, as it now is.</param>
public sealed record EnvironmentClassified(EnvironmentDetails Environment);

/// <summary>What defining an environment did.</summary>
public union DefineEnvironmentOutcome(EnvironmentDefined, EnvironmentClassified, VersionRequired, VersionStale);

/// <summary>
/// Handles <see cref="DefineEnvironment"/>. Changing the kind of an existing environment needs its
/// current version; defining one needs none, and a version for an environment that does not exist,
/// or one defined by someone else meanwhile, is stale.
/// </summary>
public sealed class DefineEnvironmentHandler(InventoryDbContext db, ICurrentActor actor, TimeProvider timeProvider) : ICommandHandler<DefineEnvironment, DefineEnvironmentOutcome>
{
    /// <inheritdoc />
    public async ValueTask<DefineEnvironmentOutcome> Handle(DefineEnvironment command, CancellationToken cancellationToken)
    {
        if (await db.Environments.FirstOrDefaultAsync(environment => environment.Name == command.Name, cancellationToken) is { } existing)
        {
            return await ClassifyAsync(existing, command, cancellationToken);
        }

        if (command.Version is not null)
        {
            return new VersionStale();
        }

        var defined = DeploymentEnvironment.Define(command.Name, command.Kind, InventoryChange.Now(actor, timeProvider));
        db.Environments.Add(defined);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Defined by someone else between the read above and this insert: their kind stands.
            return new VersionStale();
        }

        return new EnvironmentDefined(Details(defined));
    }

    private async Task<DefineEnvironmentOutcome> ClassifyAsync(DeploymentEnvironment environment, DefineEnvironment command, CancellationToken cancellationToken)
    {
        if (command.Version is not { } expected)
        {
            return new VersionRequired();
        }

        if (expected != db.VersionOf(environment))
        {
            return new VersionStale();
        }

        environment.Classify(command.Kind, InventoryChange.Now(actor, timeProvider));

        // Another reclassification may land between the read and this save: xmin catches it.
        return await db.TrySaveAsync(cancellationToken)
            ? new EnvironmentClassified(Details(environment))
            : new VersionStale();
    }

    private EnvironmentDetails Details(DeploymentEnvironment environment)
        => new(environment.Name, environment.Kind, db.VersionOf(environment));
}
