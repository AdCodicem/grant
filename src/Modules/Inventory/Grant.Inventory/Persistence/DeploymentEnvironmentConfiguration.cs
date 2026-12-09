using Grant.Inventory.Domain;
using Grant.SharedKernel.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Grant.Inventory.Persistence;

internal sealed class DeploymentEnvironmentConfiguration : IEntityTypeConfiguration<DeploymentEnvironment>
{
    public void Configure(EntityTypeBuilder<DeploymentEnvironment> builder)
    {
        builder.ToTable("environments");
        builder.HasKey(environment => environment.Name);
        builder.Property(environment => environment.Name).ValueGeneratedNever();
        builder.Property(environment => environment.Kind).HasConversion<string>().HasMaxLength(20);
        builder.HasRowVersion();
    }
}
