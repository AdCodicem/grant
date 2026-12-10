using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Access.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261210094137_PolicyChangesFromInventory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Cause",
            schema: "access",
            table: "notifications",
            type: "character varying(30)",
            maxLength: 30,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Environment",
            schema: "access",
            table: "notifications",
            type: "character varying(50)",
            unicode: false,
            maxLength: 50,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PreviousEnvironment",
            schema: "access",
            table: "notifications",
            type: "character varying(50)",
            unicode: false,
            maxLength: 50,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PreviousEnvironmentKind",
            schema: "access",
            table: "notifications",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "processed_events",
            schema: "access",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_processed_events", x => x.Id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "processed_events",
            schema: "access");

        migrationBuilder.DropColumn(
            name: "Cause",
            schema: "access",
            table: "notifications");

        migrationBuilder.DropColumn(
            name: "Environment",
            schema: "access",
            table: "notifications");

        migrationBuilder.DropColumn(
            name: "PreviousEnvironment",
            schema: "access",
            table: "notifications");

        migrationBuilder.DropColumn(
            name: "PreviousEnvironmentKind",
            schema: "access",
            table: "notifications");
    }
}
