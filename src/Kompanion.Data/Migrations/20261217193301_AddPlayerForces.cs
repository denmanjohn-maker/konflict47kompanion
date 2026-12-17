using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kompanion.Data.Migrations;

/// <inheritdoc />
public partial class _20261217193301_AddPlayerForces : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Forces",
            columns: table => new
            {
                PlayerId = table.Column<string>(type: "text", nullable: false),
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Force = table.Column<string>(type: "jsonb", nullable: false),
                Revision = table.Column<long>(type: "bigint", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Forces", x => new { x.PlayerId, x.Id });
                table.ForeignKey(
                    name: "FK_Forces_AspNetUsers_PlayerId",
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
            name: "Forces");
    }
}
