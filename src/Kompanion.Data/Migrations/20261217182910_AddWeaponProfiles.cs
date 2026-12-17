using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kompanion.Data.Migrations;

/// <inheritdoc />
public partial class _20261217182910_AddWeaponProfiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "WeaponProfiles",
            table: "Units",
            type: "jsonb",
            nullable: false,
            defaultValue: "[]"); // Units already loaded have none until they are imported again.
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "WeaponProfiles",
            table: "Units");
    }
}
