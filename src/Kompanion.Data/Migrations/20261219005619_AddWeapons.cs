using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kompanion.Data.Migrations;

/// <inheritdoc />
public partial class _20261219005619_AddWeapons : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Weapons",
            columns: table => new
            {
                Id = table.Column<string>(type: "text", nullable: false),
                Chart = table.Column<string>(type: "text", nullable: false),
                Type = table.Column<string>(type: "text", nullable: false),
                Mode = table.Column<string>(type: "text", nullable: true),
                Range = table.Column<string>(type: "text", nullable: false),
                Shots = table.Column<string>(type: "text", nullable: false),
                Pen = table.Column<string>(type: "text", nullable: false),
                SpecialRules = table.Column<string>(type: "text", nullable: false),
                HalvedOnVehicles = table.Column<bool>(type: "boolean", nullable: false),
                Page = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Weapons", x => x.Id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Weapons");
    }
}
