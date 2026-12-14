using Grant.Audit.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Grant.Audit.Persistence;

internal sealed class AuditRecordConfiguration : IEntityTypeConfiguration<AuditRecord>
{
    public void Configure(EntityTypeBuilder<AuditRecord> builder)
    {
        builder.ToTable("records");
        builder.HasKey(record => record.Sequence);
        // Set by the chain under its lock, never by the database: the sequence has no gap.
        builder.Property(record => record.Sequence).ValueGeneratedNever();
        // An action is recorded once, however many times it is delivered.
        builder.HasIndex(record => record.EventId).IsUnique();
        builder.Property(record => record.Action).HasMaxLength(AuditRecord.ActionMaxLength);
        builder.Property(record => record.Category).HasConversion<string>().HasMaxLength(20);
        builder.Property(record => record.Outcome).HasConversion<string>().HasMaxLength(20);
        builder.Property(record => record.Targets).HasColumnType("jsonb");
        builder.Property(record => record.Reason).HasMaxLength(AuditRecord.ReasonMaxLength);
        builder.Property(record => record.Details).HasColumnType("jsonb");
        builder.Property(record => record.ClientAddress).HasMaxLength(45);
        builder.Property(record => record.UserAgent).HasMaxLength(500);
        builder.Property(record => record.TraceId).HasMaxLength(64);
        builder.Property(record => record.PreviousHash).HasMaxLength(64).IsFixedLength();
        builder.Property(record => record.Hash).HasMaxLength(64).IsFixedLength();
        builder.HasIndex(record => record.OccurredAt);
        builder.HasIndex(record => record.Actor);
        builder.HasIndex(record => record.Action);
    }
}

internal sealed class AuditAnchorConfiguration : IEntityTypeConfiguration<AuditAnchor>
{
    public void Configure(EntityTypeBuilder<AuditAnchor> builder)
    {
        builder.ToTable("anchor", table => table.HasCheckConstraint("CK_anchor_Singleton", $"\"Id\" = {AuditAnchor.SingletonId}"));
        builder.HasKey(anchor => anchor.Id);
        builder.Property(anchor => anchor.Id).ValueGeneratedNever();
        builder.Property(anchor => anchor.Hash).HasMaxLength(64).IsFixedLength();
    }
}

internal sealed class AuditStreamCursorConfiguration : IEntityTypeConfiguration<AuditStreamCursor>
{
    public void Configure(EntityTypeBuilder<AuditStreamCursor> builder)
    {
        builder.ToTable("stream_cursors");
        builder.HasKey(cursor => cursor.Stream);
        builder.Property(cursor => cursor.Stream).HasMaxLength(20);
    }
}
