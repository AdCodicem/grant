using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Inventory.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261209191008_AccessProfiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string[]>(
            name: "Profiles",
            schema: "inventory",
            table: "databases",
            type: "character varying(20)[]",
            nullable: false,
            defaultValue: new string[0]);

        // Databases registered before profiles existed offer read access, the narrowest.
        migrationBuilder.Sql("""UPDATE inventory.databases SET "Profiles" = ARRAY['Read']::character varying(20)[];""");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Profiles",
            schema: "inventory",
            table: "databases");
    }
}
