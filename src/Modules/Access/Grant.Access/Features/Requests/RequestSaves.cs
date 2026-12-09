using Grant.Access.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Grant.Access.Features.Requests;

/// <summary>Saves a change of a request, or reports that someone changed it at the same time.</summary>
internal static class RequestSaves
{
    /// <summary>
    /// Saves, or answers <see langword="false"/> when the request changed since it was read: its row
    /// version differs, or another change already took the next place in its history (the insert of
    /// the event runs before the update that would have failed on the row version).
    /// </summary>
    public static async Task<bool> TrySaveRequestAsync(this AccessDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsConcurrentChange(exception))
        {
            return false;
        }
    }

    public static bool IsConcurrentChange(DbUpdateException exception)
        => exception is DbUpdateConcurrencyException
            || exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: RequestEventConfiguration.SequenceIndexName,
            };
}
