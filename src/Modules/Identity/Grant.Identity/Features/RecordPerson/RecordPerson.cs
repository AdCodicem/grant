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
/// Records what a sign-in or session refresh said of a person, now: the host sends it with the
/// claims of the provider's tokens.
/// </summary>
/// <param name="Subject">The person's subject.</param>
/// <param name="Name">Their display name, when the provider gave a valid one.</param>
/// <param name="Email">Their email address, when the provider gave a valid one.</param>
/// <param name="Groups">The groups their tokens carried.</param>
public sealed record RecordPerson(UserId Subject, PersonName? Name, EmailAddress? Email, IReadOnlyList<GroupName> Groups) : ICommand;

/// <summary>Handles <see cref="RecordPerson"/>.</summary>
public sealed class RecordPersonHandler(IdentityDbContext db, TimeProvider timeProvider) : ICommandHandler<RecordPerson>
{
    /// <inheritdoc />
    public async ValueTask<Unit> Handle(RecordPerson command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (await db.People.FindAsync([command.Subject], cancellationToken) is { } person)
        {
            person.See(command.Name, command.Email, command.Groups, now);
        }
        else
        {
            db.People.Add(Person.Record(command.Subject, command.Name, command.Email, command.Groups, now));
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two first sign-ins of the same person raced: the other one inserted the row.
            db.ChangeTracker.Clear();
            var recorded = await db.People.SingleAsync(existing => existing.Subject == command.Subject, cancellationToken);
            recorded.See(command.Name, command.Email, command.Groups, now);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Unit.Value;
    }
}
