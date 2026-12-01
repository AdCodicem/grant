using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Inventory.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261130211110_DatabaseOwners : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string[]>(
            name: "OwnerGroups",
            schema: "inventory",
            table: "databases",
            type: "character varying(255)[]",
            nullable: false,
            defaultValue: new string[0]);

        migrationBuilder.AddColumn<string[]>(
            name: "OwnerUsers",
            schema: "inventory",
            table: "databases",
            type: "character varying(255)[]",
            nullable: false,
            defaultValue: new string[0]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "OwnerGroups",
            schema: "inventory",
            table: "databases");

        migrationBuilder.DropColumn(
            name: "OwnerUsers",
            schema: "inventory",
            table: "databases");
    }
}
