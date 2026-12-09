using Grant.Access.Domain;
using Grant.SharedKernel.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Grant.Access.Persistence;

internal sealed class KindPolicyConfiguration : IEntityTypeConfiguration<KindPolicy>
{
    public void Configure(EntityTypeBuilder<KindPolicy> builder)
    {
        builder.ToTable("kind_policies");
        builder.HasKey(policy => policy.Kind);
        builder.Property(policy => policy.Kind).HasConversion<string>().HasMaxLength(20).ValueGeneratedNever();
        PolicyColumns.Configure(builder);
    }
}

internal sealed class DatabasePolicyConfiguration : IEntityTypeConfiguration<DatabasePolicy>
{
    public void Configure(EntityTypeBuilder<DatabasePolicy> builder)
    {
        builder.ToTable("database_policies");
        builder.HasKey(policy => policy.DatabaseId);
        builder.Property(policy => policy.DatabaseId).ValueGeneratedNever();
        PolicyColumns.Configure(builder);
    }
}

internal static class PolicyColumns
{
    public static void Configure<TPolicy>(EntityTypeBuilder<TPolicy> builder)
        where TPolicy : StoredPolicy
    {
        builder.Ignore(policy => policy.Policy);
        builder.Property(policy => policy.AutoApprovalUpTo).HasConversion<string>().HasMaxLength(20);
        // Both auto-approval columns are set, or neither.
        builder.ToTable(table => table.HasCheckConstraint(
            $"CK_{typeof(TPolicy).Name}_AutoApproval",
            "(\"AutoApprovalUpTo\" IS NULL) = (\"AutoApprovalMaxDuration\" IS NULL)"));
        builder.HasRowVersion();
    }
}
