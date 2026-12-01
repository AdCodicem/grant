using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Grant.Inventory.Features.DefineEnvironment;

/// <summary>Defines an environment, or changes the kind of one already defined.</summary>
/// <param name="Name">The environment's slug.</param>
/// <param name="Kind">Whether it is production.</param>
public sealed record DefineEnvironment(EnvironmentName Name, EnvironmentKind Kind) : ICommand<DefineEnvironmentOutcome>;

/// <summary>An environment, as read.</summary>
/// <param name="Name">The slug.</param>
/// <param name="Kind">Whether it is production.</param>
public sealed record EnvironmentDetails(EnvironmentName Name, EnvironmentKind Kind);

/// <summary>The environment did not exist and was defined.</summary>
/// <param name="Environment">The new environment.</param>
public sealed record EnvironmentDefined(EnvironmentDetails Environment);

/// <summary>The environment existed; its kind is now the one given.</summary>
/// <param name="Environment">The environment, as it now is.</param>
public sealed record EnvironmentClassified(EnvironmentDetails Environment);

/// <summary>What defining an environment did.</summary>
public union DefineEnvironmentOutcome(EnvironmentDefined, EnvironmentClassified);

/// <summary>Handles <see cref="DefineEnvironment"/>.</summary>
public sealed class DefineEnvironmentHandler(InventoryDbContext db) : ICommandHandler<DefineEnvironment, DefineEnvironmentOutcome>
{
    /// <inheritdoc />
    public async ValueTask<DefineEnvironmentOutcome> Handle(DefineEnvironment command, CancellationToken cancellationToken)
    {
        if (await db.Environments.FirstOrDefaultAsync(environment => environment.Name == command.Name, cancellationToken) is { } existing)
        {
            return await ClassifyAsync(existing, command.Kind, cancellationToken);
        }

        var defined = DeploymentEnvironment.Define(command.Name, command.Kind);
        db.Environments.Add(defined);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Defined concurrently, between the read above and this insert: classify it instead.
            db.ChangeTracker.Clear();
            var concurrent = await db.Environments.FirstAsync(environment => environment.Name == command.Name, cancellationToken);
            return await ClassifyAsync(concurrent, command.Kind, cancellationToken);
        }

        return new EnvironmentDefined(new EnvironmentDetails(defined.Name, defined.Kind));
    }

    private async Task<DefineEnvironmentOutcome> ClassifyAsync(DeploymentEnvironment environment, EnvironmentKind kind, CancellationToken cancellationToken)
    {
        environment.Classify(kind);
        await db.SaveChangesAsync(cancellationToken);
        return new EnvironmentClassified(new EnvironmentDetails(environment.Name, environment.Kind));
    }
}
