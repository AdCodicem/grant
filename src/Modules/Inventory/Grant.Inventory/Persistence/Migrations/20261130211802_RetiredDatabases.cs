using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Inventory.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261130211802_RetiredDatabases : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_databases_Host_Port_Catalog",
            schema: "inventory",
            table: "databases");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "RetiredAt",
            schema: "inventory",
            table: "databases",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_databases_Host_Port_Catalog",
            schema: "inventory",
            table: "databases",
            columns: new[] { "Host", "Port", "Catalog" },
            unique: true,
            filter: "\"RetiredAt\" IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_databases_Host_Port_Catalog",
            schema: "inventory",
            table: "databases");

        migrationBuilder.DropColumn(
            name: "RetiredAt",
            schema: "inventory",
            table: "databases");

        migrationBuilder.CreateIndex(
            name: "IX_databases_Host_Port_Catalog",
            schema: "inventory",
            table: "databases",
            columns: new[] { "Host", "Port", "Catalog" },
            unique: true);
    }
}
