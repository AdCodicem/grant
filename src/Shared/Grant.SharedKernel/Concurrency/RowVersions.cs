using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Grant.SharedKernel.Concurrency;

/// <summary>
/// PostgreSQL's <c>xmin</c> system column as an entity's row version: optimistic concurrency without
/// a column of our own. Every update changes it, and EF Core reads it back after each save.
/// </summary>
public static class RowVersions
{
    /// <summary>
    /// The shadow property that holds it. In a query, read it with
    /// <c>EF.Property&lt;uint&gt;(entity, RowVersions.PropertyName)</c> and project it with
    /// <see cref="ResourceVersion.FromRowVersion"/>.
    /// </summary>
    public const string PropertyName = "xmin";

    /// <summary>Maps <c>xmin</c> as the entity's row version: an update made from another one fails.</summary>
    public static PropertyBuilder<uint> HasRowVersion<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : class
        => builder.Property<uint>(PropertyName).IsRowVersion();

    /// <summary>The version of a tracked entity: as read, or as the last save left it.</summary>
    public static ResourceVersion VersionOf<TEntity>(this DbContext db, TEntity entity)
        where TEntity : class
        => ResourceVersion.FromRowVersion(db.Entry(entity).Property<uint>(PropertyName).CurrentValue);

    /// <summary>
    /// Saves, or answers <see langword="false"/> when a row changed since it was read (its
    /// <c>xmin</c> differs): the caller reports <see cref="VersionStale"/> instead of overwriting.
    /// </summary>
    public static async Task<bool> TrySaveAsync(this DbContext db, CancellationToken cancellationToken)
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
