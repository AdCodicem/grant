using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Inventory.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261130212310_ConnectionSecret : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ConnectionSecret",
            schema: "inventory",
            table: "databases",
            type: "character varying(127)",
            unicode: false,
            maxLength: 127,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ConnectionSecret",
            schema: "inventory",
            table: "databases");
    }
}
