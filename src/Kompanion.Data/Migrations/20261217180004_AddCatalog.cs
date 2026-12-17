using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kompanion.Data.Migrations;

/// <inheritdoc />
public partial class _20261217180004_AddCatalog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ArmyLists",
            columns: table => new
            {
                Id = table.Column<string>(type: "text", nullable: false),
                Faction = table.Column<string>(type: "text", nullable: false),
                Edition = table.Column<string>(type: "text", nullable: false),
                SourceUrl = table.Column<string>(type: "text", nullable: false),
                SourceSha256 = table.Column<string>(type: "text", nullable: false),
                ImportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ArmyLists", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Units",
            columns: table => new
            {
                Id = table.Column<string>(type: "text", nullable: false),
                ArmyListId = table.Column<string>(type: "text", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                Page = table.Column<int>(type: "integer", nullable: false),
                Category = table.Column<string>(type: "text", nullable: false),
                Group = table.Column<string>(type: "text", nullable: true),
                UnitType = table.Column<string>(type: "text", nullable: false),
                Composition = table.Column<string>(type: "text", nullable: true),
                BaseSize = table.Column<string>(type: "text", nullable: true),
                StandardWeapons = table.Column<string>(type: "jsonb", nullable: false),
                Movement = table.Column<string>(type: "jsonb", nullable: false),
                Profiles = table.Column<string>(type: "jsonb", nullable: false),
                SpecialRules = table.Column<string>(type: "jsonb", nullable: false),
                Hero = table.Column<string>(type: "jsonb", nullable: true),
                Rift = table.Column<string>(type: "jsonb", nullable: true),
                Options = table.Column<string>(type: "jsonb", nullable: false),
                Upgrades = table.Column<string>(type: "jsonb", nullable: false),
                Transport = table.Column<string>(type: "text", nullable: true),
                Tow = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Units", x => new { x.ArmyListId, x.Id });
                table.ForeignKey(
                    name: "FK_Units_ArmyLists_ArmyListId",
                    column: x => x.ArmyListId,
                    principalTable: "ArmyLists",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Units");

        migrationBuilder.DropTable(
            name: "ArmyLists");
    }
}
