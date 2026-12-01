using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Inventory.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261130210522_EnvironmentKindAndHosting : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Hosting",
            schema: "inventory",
            table: "databases",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateTable(
            name: "environments",
            schema: "inventory",
            columns: table => new
            {
                Name = table.Column<string>(type: "character varying(50)", unicode: false, maxLength: 50, nullable: false),
                Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ModifiedBy = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: false),
                ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_environments", x => x.Name);
            });

        migrationBuilder.AddForeignKey(
            name: "FK_databases_environments_Environment",
            schema: "inventory",
            table: "databases",
            column: "Environment",
            principalSchema: "inventory",
            principalTable: "environments",
            principalColumn: "Name",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_databases_environments_Environment",
            schema: "inventory",
            table: "databases");

        migrationBuilder.DropTable(
            name: "environments",
            schema: "inventory");

        migrationBuilder.DropColumn(
            name: "Hosting",
            schema: "inventory",
            table: "databases");
    }
}
