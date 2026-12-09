using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Access.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261209193857_AccessRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "requests",
            schema: "access",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                DatabaseId = table.Column<Guid>(type: "uuid", nullable: false),
                Requester = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: false),
                Profile = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Duration = table.Column<TimeSpan>(type: "interval", nullable: false),
                Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                RequestedStart = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                LapsesAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                PolicySource = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                RequiredApprovals = table.Column<int>(type: "integer", nullable: false),
                PolicyMaxDuration = table.Column<TimeSpan>(type: "interval", nullable: false),
                AutoApprovalUpTo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                AutoApprovalMaxDuration = table.Column<TimeSpan>(type: "interval", nullable: true),
                Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                ApprovalsReceived = table.Column<int>(type: "integer", nullable: false),
                GrantStart = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                GrantEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ClosedAs = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                CreatedBy = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ModifiedBy = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: false),
                ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_requests", x => x.Id);
                table.CheckConstraint("CK_AccessRequest_AutoApproval", "(\"AutoApprovalUpTo\" IS NULL) = (\"AutoApprovalMaxDuration\" IS NULL)");
                table.CheckConstraint("CK_AccessRequest_Closed", "(\"ClosedAs\" IS NULL) = (\"ClosedAt\" IS NULL)");
                table.CheckConstraint("CK_AccessRequest_Grant", "(\"Status\" = 'Approved') = (\"GrantStart\" IS NOT NULL AND \"GrantEnd\" IS NOT NULL)");
            });

        migrationBuilder.CreateTable(
            name: "request_events",
            schema: "access",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                Sequence = table.Column<int>(type: "integer", nullable: false),
                Kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                Actor = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: true),
                At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_request_events", x => x.Id);
                table.ForeignKey(
                    name: "FK_request_events_requests_RequestId",
                    column: x => x.RequestId,
                    principalSchema: "access",
                    principalTable: "requests",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_request_events_RequestId_Sequence",
            schema: "access",
            table: "request_events",
            columns: new[] { "RequestId", "Sequence" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_requests_DatabaseId_Status",
            schema: "access",
            table: "requests",
            columns: new[] { "DatabaseId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_requests_one_open_per_requester_and_database",
            schema: "access",
            table: "requests",
            columns: new[] { "DatabaseId", "Requester" },
            unique: true,
            filter: "\"Status\" = 'Pending' OR (\"Status\" = 'Approved' AND \"ClosedAs\" IS NULL)");

        migrationBuilder.CreateIndex(
            name: "IX_requests_open_GrantEnd",
            schema: "access",
            table: "requests",
            column: "GrantEnd",
            filter: "\"Status\" = 'Approved' AND \"ClosedAs\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_requests_pending_LapsesAt",
            schema: "access",
            table: "requests",
            column: "LapsesAt",
            filter: "\"Status\" = 'Pending'");

        migrationBuilder.CreateIndex(
            name: "IX_requests_Requester_SubmittedAt",
            schema: "access",
            table: "requests",
            columns: new[] { "Requester", "SubmittedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "request_events",
            schema: "access");

        migrationBuilder.DropTable(
            name: "requests",
            schema: "access");
    }
}
