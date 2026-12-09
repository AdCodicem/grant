using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Access.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261209201119_Notifications : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "notifications",
            schema: "access",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Actor = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: true),
                RequestId = table.Column<Guid>(type: "uuid", nullable: true),
                Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                DatabaseId = table.Column<Guid>(type: "uuid", nullable: true),
                EnvironmentKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                PolicyApprovals = table.Column<int>(type: "integer", nullable: true),
                PolicyMaxDuration = table.Column<TimeSpan>(type: "interval", nullable: true),
                PolicyAutoApprovalUpTo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                PolicyAutoApprovalMaxDuration = table.Column<TimeSpan>(type: "interval", nullable: true),
                ExpandedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_notifications", x => x.Id);
                table.CheckConstraint("CK_Notification_Policy", "(\"PolicyApprovals\" IS NULL) = (\"PolicyMaxDuration\" IS NULL) AND (\"PolicyAutoApprovalUpTo\" IS NULL) = (\"PolicyAutoApprovalMaxDuration\" IS NULL)");
            });

        migrationBuilder.CreateTable(
            name: "deliveries",
            schema: "access",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                NotificationId = table.Column<Guid>(type: "uuid", nullable: false),
                Channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Recipient = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                Subject = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                Body = table.Column<string>(type: "text", nullable: false),
                Attempts = table.Column<int>(type: "integer", nullable: false),
                NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                LeaseUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                AbandonedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LastError = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_deliveries", x => x.Id);
                table.CheckConstraint("CK_Delivery_Recipient", "(\"Channel\" = 'Email') = (\"Recipient\" IS NOT NULL AND \"Subject\" IS NOT NULL)");
                table.ForeignKey(
                    name: "FK_deliveries_notifications_NotificationId",
                    column: x => x.NotificationId,
                    principalSchema: "access",
                    principalTable: "notifications",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_deliveries_NotificationId",
            schema: "access",
            table: "deliveries",
            column: "NotificationId");

        migrationBuilder.CreateIndex(
            name: "IX_deliveries_pending_NextAttemptAt",
            schema: "access",
            table: "deliveries",
            column: "NextAttemptAt",
            filter: "\"SentAt\" IS NULL AND \"AbandonedAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_notifications_unexpanded_OccurredAt",
            schema: "access",
            table: "notifications",
            column: "OccurredAt",
            filter: "\"ExpandedAt\" IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "deliveries",
            schema: "access");

        migrationBuilder.DropTable(
            name: "notifications",
            schema: "access");
    }
}
