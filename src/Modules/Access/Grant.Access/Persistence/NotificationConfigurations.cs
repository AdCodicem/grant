using Grant.Access.Domain;
using Grant.SharedKernel.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Grant.Access.Persistence;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications", table =>
        {
            table.HasCheckConstraint(
                "CK_Notification_Policy",
                "(\"PolicyApprovals\" IS NULL) = (\"PolicyMaxDuration\" IS NULL) AND (\"PolicyAutoApprovalUpTo\" IS NULL) = (\"PolicyAutoApprovalMaxDuration\" IS NULL)");
        });
        builder.HasKey(notification => notification.Id);
        // Set by the domain: a request's notification keeps its event's identifier.
        builder.Property(notification => notification.Id).ValueGeneratedNever();
        builder.Ignore(notification => notification.Policy);
        builder.Property(notification => notification.Type).HasConversion<string>().HasMaxLength(30);
        builder.Property(notification => notification.EnvironmentKind).HasConversion<string>().HasMaxLength(20);
        builder.Property(notification => notification.Cause).HasConversion<string>().HasMaxLength(30);
        // An environment's slug, as Inventory names it.
        builder.Property(notification => notification.Environment).HasMaxLength(50).IsUnicode(false);
        builder.Property(notification => notification.PreviousEnvironment).HasMaxLength(50).IsUnicode(false);
        builder.Property(notification => notification.PreviousEnvironmentKind).HasConversion<string>().HasMaxLength(20);
        builder.Property(notification => notification.PolicyAutoApprovalUpTo).HasConversion<string>().HasMaxLength(20);
        builder.HasMany<Delivery>()
            .WithOne()
            .HasForeignKey(delivery => delivery.NotificationId)
            .OnDelete(DeleteBehavior.Cascade);
        // What the dispatcher expands next.
        builder.HasIndex(notification => notification.OccurredAt)
            .HasDatabaseName("IX_notifications_unexpanded_OccurredAt")
            .HasFilter("\"ExpandedAt\" IS NULL");
        builder.HasRowVersion();
    }
}

internal sealed class ProcessedEventConfiguration : IEntityTypeConfiguration<ProcessedEvent>
{
    public void Configure(EntityTypeBuilder<ProcessedEvent> builder)
    {
        builder.ToTable("processed_events");
        builder.HasKey(processed => processed.Id);
        // The event's identifier, set by the module that published it.
        builder.Property(processed => processed.Id).ValueGeneratedNever();
        builder.Property(processed => processed.Type).HasMaxLength(100);
    }
}

internal sealed class DeliveryConfiguration : IEntityTypeConfiguration<Delivery>
{
    public void Configure(EntityTypeBuilder<Delivery> builder)
    {
        builder.ToTable("deliveries", table =>
        {
            table.HasCheckConstraint(
                "CK_Delivery_Recipient",
                "(\"Channel\" = 'Email') = (\"Recipient\" IS NOT NULL AND \"Subject\" IS NOT NULL)");
        });
        builder.HasKey(delivery => delivery.Id);
        builder.Property(delivery => delivery.Id).ValueGeneratedNever();
        builder.Property(delivery => delivery.Channel).HasConversion<string>().HasMaxLength(20);
        builder.Property(delivery => delivery.Subject).HasMaxLength(500);
        builder.Property(delivery => delivery.LastError).HasMaxLength(1000);
        builder.Ignore(delivery => delivery.IsPending);
        // What the dispatcher sends next.
        builder.HasIndex(delivery => delivery.NextAttemptAt)
            .HasDatabaseName("IX_deliveries_pending_NextAttemptAt")
            .HasFilter("\"SentAt\" IS NULL AND \"AbandonedAt\" IS NULL");
        builder.HasRowVersion();
    }
}
