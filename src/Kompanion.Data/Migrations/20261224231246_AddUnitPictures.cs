using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kompanion.Data.Migrations;

/// <inheritdoc />
public partial class _20261224231246_AddUnitPictures : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Pictures",
            columns: table => new
            {
                ArmyListId = table.Column<string>(type: "text", nullable: false),
                UnitId = table.Column<string>(type: "text", nullable: false),
                Full = table.Column<byte[]>(type: "bytea", nullable: false),
                Thumbnail = table.Column<byte[]>(type: "bytea", nullable: false),
                Width = table.Column<int>(type: "integer", nullable: false),
                Height = table.Column<int>(type: "integer", nullable: false),
                Version = table.Column<string>(type: "text", nullable: false),
                Credit = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Pictures", x => new { x.ArmyListId, x.UnitId });
                table.ForeignKey(
                    name: "FK_Pictures_Units_ArmyListId_UnitId",
                    columns: x => new { x.ArmyListId, x.UnitId },
                    principalTable: "Units",
                    principalColumns: new[] { "ArmyListId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Pictures");
    }
}
