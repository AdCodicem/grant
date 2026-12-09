using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Access.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261209192200_ApprovalPolicies : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "access");

        migrationBuilder.CreateTable(
            name: "database_policies",
            schema: "access",
            columns: table => new
            {
                DatabaseId = table.Column<Guid>(type: "uuid", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                Approvals = table.Column<int>(type: "integer", nullable: false),
                MaxDuration = table.Column<TimeSpan>(type: "interval", nullable: false),
                AutoApprovalUpTo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                AutoApprovalMaxDuration = table.Column<TimeSpan>(type: "interval", nullable: true),
                CreatedBy = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ModifiedBy = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: false),
                ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_database_policies", x => x.DatabaseId);
                table.CheckConstraint("CK_DatabasePolicy_AutoApproval", "(\"AutoApprovalUpTo\" IS NULL) = (\"AutoApprovalMaxDuration\" IS NULL)");
            });

        migrationBuilder.CreateTable(
            name: "kind_policies",
            schema: "access",
            columns: table => new
            {
                Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                Approvals = table.Column<int>(type: "integer", nullable: false),
                MaxDuration = table.Column<TimeSpan>(type: "interval", nullable: false),
                AutoApprovalUpTo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                AutoApprovalMaxDuration = table.Column<TimeSpan>(type: "interval", nullable: true),
                CreatedBy = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ModifiedBy = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: false),
                ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_kind_policies", x => x.Kind);
                table.CheckConstraint("CK_KindPolicy_AutoApproval", "(\"AutoApprovalUpTo\" IS NULL) = (\"AutoApprovalMaxDuration\" IS NULL)");
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "database_policies",
            schema: "access");

        migrationBuilder.DropTable(
            name: "kind_policies",
            schema: "access");
    }
}
