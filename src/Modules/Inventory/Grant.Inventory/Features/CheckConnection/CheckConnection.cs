using Grant.Inventory.Connectivity;
using Grant.Inventory.Contracts;
using Grant.Inventory.Persistence;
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

/// <summary>Handles <see cref="CheckConnection"/>.</summary>
public sealed class CheckConnectionHandler(
    InventoryDbContext db,
    IConnectionSecretStore secrets,
    IEnumerable<IConnectionChecker> checkers,
    TimeProvider timeProvider) : ICommandHandler<CheckConnection, CheckConnectionOutcome>
{
    /// <inheritdoc />
    public async ValueTask<CheckConnectionOutcome> Handle(CheckConnection command, CancellationToken cancellationToken)
    {
        var database = await db.Databases
            .AsNoTracking()
            .Where(database => database.Id == command.Id)
            .Select(database => new { database.Engine, database.Host, database.Port, database.Catalog, database.ConnectionSecret, database.RetiredAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (database is null)
        {
            return new DatabaseNotFound();
        }

        if (database.RetiredAt is not null)
        {
            return new DatabaseRetired();
        }

        if (database.ConnectionSecret is not { } secretName)
        {
            return Result(new ConnectionProbe(ConnectionCheckOutcome.SecretNotConfigured, null));
        }

        // The store gives the credential only for a server the secret names.
        var server = new ServerEndpoint(database.Host, database.Port);
        return await secrets.FindAsync(secretName, server, cancellationToken) switch
        {
            SecretMissing => Result(new ConnectionProbe(ConnectionCheckOutcome.SecretMissing, null)),
            SecretNotAllowed => Result(new ConnectionProbe(ConnectionCheckOutcome.SecretNotAllowed, null)),
            ConnectionCredential credential => Result(await checkers
                .Single(checker => checker.Engine == database.Engine)
                .CheckAsync(new ConnectionTarget(command.Id, database.Host, database.Port, database.Catalog, credential), cancellationToken)),
            null => throw new InvalidOperationException("Looking the secret up returned nothing."),
        };
    }

    private ConnectionCheckResult Result(ConnectionProbe probe)
        => new(probe.Outcome, probe.ServerVersion, timeProvider.GetUtcNow());
}
