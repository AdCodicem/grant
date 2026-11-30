using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Inventory.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261130135357_InitialInventory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "inventory");

        migrationBuilder.CreateTable(
            name: "databases",
            schema: "inventory",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Engine = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Environment = table.Column<string>(type: "character varying(50)", unicode: false, maxLength: 50, nullable: false),
                Host = table.Column<string>(type: "character varying(253)", unicode: false, maxLength: 253, nullable: false),
                Port = table.Column<int>(type: "integer", nullable: false),
                Catalog = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ModifiedBy = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: false),
                ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_databases", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_databases_Environment",
            schema: "inventory",
            table: "databases",
            column: "Environment");

        migrationBuilder.CreateIndex(
            name: "IX_databases_Host_Port_Catalog",
            schema: "inventory",
            table: "databases",
            columns: new[] { "Host", "Port", "Catalog" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "databases",
            schema: "inventory");
    }
}
