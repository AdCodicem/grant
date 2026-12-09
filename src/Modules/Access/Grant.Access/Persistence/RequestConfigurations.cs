using Grant.Access.Domain;
using Grant.SharedKernel.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Grant.Access.Persistence;

internal sealed class AccessRequestConfiguration : IEntityTypeConfiguration<AccessRequest>
{
    /// <summary>
    /// The filter of the open requests: pending, or approved and not closed. A lapse or an expiry
    /// is recorded on a requester's stale rows before they ask again, so the index sees them closed.
    /// </summary>
    public const string OpenFilter = "\"Status\" = 'Pending' OR (\"Status\" = 'Approved' AND \"ClosedAs\" IS NULL)";

    public const string OpenIndexName = "IX_requests_one_open_per_requester_and_database";

    public void Configure(EntityTypeBuilder<AccessRequest> builder)
    {
        builder.ToTable("requests", table =>
        {
            table.HasCheckConstraint("CK_AccessRequest_AutoApproval", "(\"AutoApprovalUpTo\" IS NULL) = (\"AutoApprovalMaxDuration\" IS NULL)");
            table.HasCheckConstraint("CK_AccessRequest_Grant", "(\"Status\" = 'Approved') = (\"GrantStart\" IS NOT NULL AND \"GrantEnd\" IS NOT NULL)");
            table.HasCheckConstraint("CK_AccessRequest_Closed", "(\"ClosedAs\" IS NULL) = (\"ClosedAt\" IS NULL)");
        });
        builder.HasKey(request => request.Id);
        builder.Property(request => request.Id).ValueGeneratedNever();
        builder.Ignore(request => request.Policy);
        builder.Property(request => request.Profile).HasConversion<string>().HasMaxLength(20);
        builder.Property(request => request.PolicySource).HasConversion<string>().HasMaxLength(20);
        builder.Property(request => request.AutoApprovalUpTo).HasConversion<string>().HasMaxLength(20);
        builder.Property(request => request.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(request => request.ClosedAs).HasConversion<string>().HasMaxLength(20);
        builder.HasMany(request => request.History)
            .WithOne()
            .HasForeignKey(step => step.RequestId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(request => request.History).UsePropertyAccessMode(PropertyAccessMode.Field);

        // One open request per requester and database, whatever races.
        builder.HasIndex(request => new { request.DatabaseId, request.Requester })
            .HasDatabaseName(OpenIndexName)
            .IsUnique()
            .HasFilter(OpenFilter);
        builder.HasIndex(request => new { request.Requester, request.SubmittedAt });
        builder.HasIndex(request => new { request.DatabaseId, request.Status });
        // What the sweep looks for.
        builder.HasIndex(request => request.LapsesAt).HasDatabaseName("IX_requests_pending_LapsesAt").HasFilter("\"Status\" = 'Pending'");
        builder.HasIndex(request => request.GrantEnd).HasDatabaseName("IX_requests_open_GrantEnd").HasFilter("\"Status\" = 'Approved' AND \"ClosedAs\" IS NULL");
        builder.HasRowVersion();
    }
}

internal sealed class RequestEventConfiguration : IEntityTypeConfiguration<RequestEvent>
{
    /// <summary>One event per place in a request's history: two concurrent changes cannot both append.</summary>
    public const string SequenceIndexName = "IX_request_events_RequestId_Sequence";

    public void Configure(EntityTypeBuilder<RequestEvent> builder)
    {
        builder.ToTable("request_events");
        builder.HasKey(step => step.Id);
        // Set by the domain: a new event in a request's history is an insert.
        builder.Property(step => step.Id).ValueGeneratedNever();
        builder.Property(step => step.Kind).HasConversion<string>().HasMaxLength(30);
        builder.HasIndex(step => new { step.RequestId, step.Sequence }).HasDatabaseName(SequenceIndexName).IsUnique();
    }
}
