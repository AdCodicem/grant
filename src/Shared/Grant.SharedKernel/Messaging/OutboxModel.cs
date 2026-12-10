using Microsoft.EntityFrameworkCore;

namespace Grant.SharedKernel.Messaging;

/// <summary>Maps a module's outbox in its <c>DbContext</c>.</summary>
public static class OutboxModel
{
    /// <summary>The outbox's table, in the module's default schema.</summary>
    public const string Table = "outbox";

    /// <summary>Maps <see cref="OutboxMessage"/> to the <c>outbox</c> table of the context's default schema.</summary>
    public static ModelBuilder AddOutbox(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<OutboxMessage>(builder =>
        {
            builder.ToTable(Table);
            builder.HasKey(message => message.Position);
            builder.Property(message => message.Position).ValueGeneratedOnAdd();
            builder.Property(message => message.Id).ValueGeneratedNever();
            // An event is written once, whatever a retried save does.
            builder.HasIndex(message => message.Id).IsUnique();
            builder.Property(message => message.Type).HasMaxLength(100);
            builder.Property(message => message.Payload).HasColumnType("jsonb");
            builder.Property(message => message.LastError).HasMaxLength(1000);
            // What the relay hands over next.
            builder.HasIndex(message => message.Position)
                .HasDatabaseName("IX_outbox_pending_Position")
                .HasFilter("\"RelayedAt\" IS NULL");
        });
        return modelBuilder;
    }
}
