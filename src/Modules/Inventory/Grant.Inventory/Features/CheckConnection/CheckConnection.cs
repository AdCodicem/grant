using Grant.Inventory.Connectivity;
using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.CheckConnection;

/// <summary>Checks whether Grant reaches a database's server, signs in and finds a supported engine.</summary>
/// <param name="Id">The database's identifier.</param>
public sealed record CheckConnection(DatabaseId Id) : ICommand<CheckConnectionOutcome>;

/// <summary>The result of a check: never the credential, never the server's error.</summary>
/// <param name="Outcome">What the check found.</param>
/// <param name="ServerVersion">The engine's version, when Grant signed in.</param>
/// <param name="CheckedAt">When the check ran.</param>
public sealed record ConnectionCheckResult(ConnectionCheckOutcome Outcome, string? ServerVersion, DateTimeOffset CheckedAt);

/// <summary>What checking the connection did.</summary>
public union CheckConnectionOutcome(ConnectionCheckResult, DatabaseNotFound, DatabaseRetired);

/// <summary>
/// Handles <see cref="CheckConnection"/>. Every check of a governed database is a use of Grant's
/// privileged credential, recorded whatever it found: it publishes its result and saves nothing else.
/// </summary>
public sealed class CheckConnectionHandler(
    InventoryDbContext db,
    IConnectionSecretStore secrets,
    IEnumerable<IConnectionChecker> checkers,
    ICurrentActor actor,
    IntegrationEventTypes eventTypes,
    TimeProvider timeProvider,
    IAuditSourceAccessor? callSources = null) : ICommandHandler<CheckConnection, CheckConnectionOutcome>
{
    /// <inheritdoc />
    public async ValueTask<CheckConnectionOutcome> Handle(CheckConnection command, CancellationToken cancellationToken)
    {
        var database = await db.Databases
            .AsNoTracking()
            .Where(database => database.Id == command.Id)
            .Select(database => new CheckedDatabase(database.Engine, database.Host, database.Port, database.Catalog, database.ConnectionSecret, database.RetiredAt))
            .FirstOrDefaultAsync(cancellationToken);
        if (database is null)
        {
            return new DatabaseNotFound();
        }

        if (database.RetiredAt is not null)
        {
            return new DatabaseRetired();
        }

        var probe = await ProbeAsync(command.Id, database, cancellationToken);
        var result = new ConnectionCheckResult(probe.Outcome, probe.ServerVersion, timeProvider.GetUtcNow());
        db.Publish(
            new DatabaseConnectionCheckedEvent(
                command.Id,
                database.Engine,
                database.Host,
                database.Port,
                database.Catalog.Value,
                database.ConnectionSecret,
                probe.Outcome,
                probe.ServerVersion)
            {
                Id = Guid.CreateVersion7(result.CheckedAt),
                Actor = actor.Id,
                OccurredAt = result.CheckedAt,
                Source = callSources?.Current,
            },
            eventTypes);

        // The check is not served unless it is recorded: a save that fails fails the call.
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    private async Task<ConnectionProbe> ProbeAsync(DatabaseId id, CheckedDatabase database, CancellationToken cancellationToken)
    {
        if (database.ConnectionSecret is not { } secretName)
        {
            return new ConnectionProbe(ConnectionCheckOutcome.SecretNotConfigured, null);
        }

        // The store gives the credential only for a server the secret names.
        var server = new ServerEndpoint(database.Host, database.Port);
        return await secrets.FindAsync(secretName, server, cancellationToken) switch
        {
            SecretMissing => new ConnectionProbe(ConnectionCheckOutcome.SecretMissing, null),
            SecretNotAllowed => new ConnectionProbe(ConnectionCheckOutcome.SecretNotAllowed, null),
            ConnectionCredential credential => await checkers
                .Single(checker => checker.Engine == database.Engine)
                .CheckAsync(new ConnectionTarget(id, database.Host, database.Port, database.Catalog, credential), cancellationToken),
            null => throw new InvalidOperationException("Looking the secret up returned nothing."),
        };
    }

    private sealed record CheckedDatabase(
        DatabaseEngine Engine,
        HostName Host,
        PortNumber Port,
        CatalogName Catalog,
        SecretName? ConnectionSecret,
        DateTimeOffset? RetiredAt);
}
