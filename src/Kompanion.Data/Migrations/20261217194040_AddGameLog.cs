using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kompanion.Data.Migrations;

/// <inheritdoc />
public partial class _20261217194040_AddGameLog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Campaigns",
            columns: table => new
            {
                PlayerId = table.Column<string>(type: "text", nullable: false),
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                Notes = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Campaigns", x => new { x.PlayerId, x.Id });
                table.ForeignKey(
                    name: "FK_Campaigns_AspNetUsers_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "LoggedGames",
            columns: table => new
            {
                PlayerId = table.Column<string>(type: "text", nullable: false),
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CampaignId = table.Column<Guid>(type: "uuid", nullable: true),
                PlayedOn = table.Column<DateOnly>(type: "date", nullable: false),
                Result = table.Column<string>(type: "text", nullable: false),
                ArmyListId = table.Column<string>(type: "text", nullable: false),
                Opponent = table.Column<string>(type: "text", nullable: true),
                OpponentArmyListId = table.Column<string>(type: "text", nullable: true),
                Scenario = table.Column<string>(type: "text", nullable: true),
                Score = table.Column<int>(type: "integer", nullable: true),
                OpponentScore = table.Column<int>(type: "integer", nullable: true),
                Turns = table.Column<int>(type: "integer", nullable: true),
                Notes = table.Column<string>(type: "text", nullable: true),
                LoggedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LoggedGames", x => new { x.PlayerId, x.Id });
                table.ForeignKey(
                    name: "FK_LoggedGames_AspNetUsers_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Campaigns");

        migrationBuilder.DropTable(
            name: "LoggedGames");
    }
}
