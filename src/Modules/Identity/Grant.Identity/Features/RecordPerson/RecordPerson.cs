using Grant.Identity.Contracts;
using Grant.Identity.Domain;
using Grant.Identity.Persistence;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Grant.Identity.Features.RecordPerson;

/// <summary>
/// Records what a sign-in or session refresh said of a person: the host sends it with the claims
/// of the provider's tokens.
/// </summary>
/// <param name="Subject">The person's subject.</param>
/// <param name="Name">Their display name, when the provider gave a valid one.</param>
/// <param name="Email">Their email address, when the provider gave a valid one.</param>
/// <param name="Groups">The groups their tokens carried.</param>
/// <param name="ClaimsIssuedAt">When the provider issued those claims (the ID token's <c>iat</c>).</param>
public sealed record RecordPerson(
    UserId Subject,
    PersonName? Name,
    EmailAddress? Email,
    IReadOnlyList<GroupName> Groups,
    DateTimeOffset ClaimsIssuedAt) : ICommand;

/// <summary>
/// Handles <see cref="RecordPerson"/>. A save that races another sign-in or refresh of the same
/// person (the row changed since it was read, or the other one inserted it first) is retried once,
/// on what the other one saved, so the claims issued last are kept whatever the order of the saves.
/// </summary>
public sealed class RecordPersonHandler(IdentityDbContext db, TimeProvider timeProvider) : ICommandHandler<RecordPerson>
{
    /// <inheritdoc />
    public async ValueTask<Unit> Handle(RecordPerson command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        try
        {
            await RecordAsync(command, now, cancellationToken);
        }
        catch (DbUpdateException exception) when (IsRace(exception))
        {
            db.ChangeTracker.Clear();
            await RecordAsync(command, now, cancellationToken);
        }

        return Unit.Value;
    }

    private async Task RecordAsync(RecordPerson command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await db.People.FindAsync([command.Subject], cancellationToken) is { } person)
        {
            person.See(command.Name, command.Email, command.Groups, command.ClaimsIssuedAt, now);
        }
        else
        {
            db.People.Add(Person.Record(command.Subject, command.Name, command.Email, command.Groups, command.ClaimsIssuedAt, now));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    // Another save of the same person came first: it updated the row (its xmin changed) or, for a
    // first sign-in, inserted it.
    private static bool IsRace(DbUpdateException exception)
        => exception is DbUpdateConcurrencyException
            || exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
