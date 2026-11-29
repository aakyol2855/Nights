using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nights.Migrations
{
    /// <inheritdoc />
    public partial class AddSeasonBadgesTagsAndMemoryTimeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Tags",
                table: "Notes",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Location",
                table: "Memories",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "MemoryDate",
                table: "Memories",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SeasonBadges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SeasonKey = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PeriodType = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    GameSlug = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    BadgeTitle = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    BadgeIcon = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    PlayerDisplayName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    WinningScore = table.Column<int>(type: "int", nullable: false),
                    AwardedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AwardedBy = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    DeletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedBy = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonBadges", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SeasonBadges_Player_IsDeleted",
                table: "SeasonBadges",
                columns: new[] { "PlayerDisplayName", "IsDeleted" });

            migrationBuilder.CreateIndex(
                name: "IX_SeasonBadges_Season_Game_IsDeleted",
                table: "SeasonBadges",
                columns: new[] { "SeasonKey", "GameSlug", "IsDeleted" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SeasonBadges");

            migrationBuilder.DropColumn(
                name: "Tags",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "Location",
                table: "Memories");

            migrationBuilder.DropColumn(
                name: "MemoryDate",
                table: "Memories");
        }
    }
}
