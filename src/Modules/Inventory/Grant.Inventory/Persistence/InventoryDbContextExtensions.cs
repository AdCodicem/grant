using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Persistence;

internal static class InventoryDbContextExtensions
{
    /// <summary>
    /// Saves, or answers <see langword="false"/> when the row changed since it was read
    /// (<c>xmin</c> differs): the caller reports a conflict instead of overwriting.
    /// </summary>
    public static async Task<bool> TrySaveAsync(this InventoryDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}
