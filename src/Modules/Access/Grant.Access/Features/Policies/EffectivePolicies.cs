using Grant.Access.Domain;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Concurrency;
using Microsoft.EntityFrameworkCore;

namespace Grant.Access.Features.Policies;

/// <summary>Which policy decides a database's requests: its own, else its kind's, else the kind's default.</summary>
internal static class EffectivePolicies
{
    /// <summary>The policy in force for <paramref name="database"/>, and where it comes from.</summary>
    public static async Task<(ApprovalPolicy Policy, PolicySource Source)> InForceAsync(this AccessDbContext db, RequestableDatabase database, CancellationToken cancellationToken)
        => await db.DatabasePolicies.AsNoTracking().FirstOrDefaultAsync(policy => policy.DatabaseId == database.Id, cancellationToken) is { } own
            ? (own.Policy, PolicySource.Database)
            : (await db.ForKindAsync(database.EnvironmentKind, cancellationToken), PolicySource.EnvironmentKind);

    public static async Task<ApprovalPolicy> ForKindAsync(this AccessDbContext db, EnvironmentKind kind, CancellationToken cancellationToken)
        => (await db.KindPolicies.AsNoTracking().FirstOrDefaultAsync(policy => policy.Kind == kind, cancellationToken))?.Policy
            ?? ApprovalPolicy.DefaultFor(kind);

    public static async Task<DatabasePolicyResponse> DescribeAsync(this AccessDbContext db, RequestableDatabase database, CancellationToken cancellationToken)
    {
        if (await db.DatabasePolicies.FirstOrDefaultAsync(policy => policy.DatabaseId == database.Id, cancellationToken) is { } own)
        {
            var policy = own.Policy;
            return new DatabasePolicyResponse(
                database.Id,
                database.EnvironmentKind,
                PolicySource.Database,
                policy.Approvals,
                policy.MaxDuration,
                AutoApprovalPayload.From(policy.AutoApproval),
                db.VersionOf(own),
                own.ModifiedBy,
                own.ModifiedAt);
        }

        var kind = await db.ForKindAsync(database.EnvironmentKind, cancellationToken);
        return new DatabasePolicyResponse(
            database.Id,
            database.EnvironmentKind,
            PolicySource.EnvironmentKind,
            kind.Approvals,
            kind.MaxDuration,
            AutoApprovalPayload.From(kind.AutoApproval),
            Version: null,
            ModifiedBy: null,
            ModifiedAt: null);
    }
}
