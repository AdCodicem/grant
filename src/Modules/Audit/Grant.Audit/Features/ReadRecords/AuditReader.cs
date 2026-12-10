using Grant.Audit.Contracts;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Mediator;

namespace Grant.Audit.Features.ReadRecords;

/// <summary>
/// Who reads the trail, and so which records they see: auditors and inventory administrators see
/// every record; anyone else sees the records of their own actions and those that concern the
/// databases they own.
/// </summary>
/// <param name="User">The reader.</param>
/// <param name="ReadsAll">Whether they see every record.</param>
/// <param name="OwnedDatabases">The identifiers of the databases they own, as the records name them.</param>
public sealed record AuditReader(UserId User, bool ReadsAll, IReadOnlyList<string> OwnedDatabases)
{
    /// <summary>Whether <paramref name="user"/> sees every record.</summary>
    public static bool MayReadAll(ICurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.IsInRole(AuditRoles.Auditor) || user.IsInRole(InventoryRoles.Administrator);
    }

    /// <summary>The reader that <paramref name="user"/> is.</summary>
    public static async Task<AuditReader> OfAsync(ICurrentUser user, ISender sender, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(sender);
        if (MayReadAll(user))
        {
            return new AuditReader(user.Id, true, []);
        }

        var owned = await sender.Send(new ListOwnedDatabases(user.Id, user.Groups), cancellationToken);
        return new AuditReader(user.Id, false, [.. owned.Select(database => database.Id.ToString())]);
    }
}
