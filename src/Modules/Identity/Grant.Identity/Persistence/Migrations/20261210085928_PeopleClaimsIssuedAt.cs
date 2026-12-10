using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Identity.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261210085928_PeopleClaimsIssuedAt : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ClaimsIssuedAt",
            schema: "identity",
            table: "people",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.AddColumn<uint>(
            name: "xmin",
            schema: "identity",
            table: "people",
            type: "xid",
            rowVersion: true,
            nullable: false,
            defaultValue: 0u);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ClaimsIssuedAt",
            schema: "identity",
            table: "people");

        migrationBuilder.DropColumn(
            name: "xmin",
            schema: "identity",
            table: "people");
    }
}
