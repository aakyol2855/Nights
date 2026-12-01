using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nights.Migrations
{
    /// <inheritdoc />
    public partial class AddOyunhaneExpansionProfileSudokuTabooVampire : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DailySudokuAttempts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    PuzzleDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Difficulty = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    IsCompleted = table.Column<bool>(type: "bit", nullable: false),
                    IsFailed = table.Column<bool>(type: "bit", nullable: false),
                    ElapsedSeconds = table.Column<int>(type: "int", nullable: false),
                    MistakeCount = table.Column<int>(type: "int", nullable: false),
                    Score = table.Column<int>(type: "int", nullable: false),
                    PlayedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailySudokuAttempts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "GameRoomStats",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    GameSlug = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    IsWin = table.Column<bool>(type: "bit", nullable: false),
                    PlayedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameRoomStats", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TabooCards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Word = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Forbidden1 = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Forbidden2 = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Forbidden3 = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Forbidden4 = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Forbidden5 = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TabooCards", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UserAchievements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    BadgeKey = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(240)", maxLength: 240, nullable: false),
                    Icon = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    UnlockedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserAchievements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UserProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    AvatarKey = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Bio = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserProfiles", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DailySudokuAttempts_UserId_PuzzleDate",
                table: "DailySudokuAttempts",
                columns: new[] { "UserId", "PuzzleDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GameRoomStats_UserId_GameSlug",
                table: "GameRoomStats",
                columns: new[] { "UserId", "GameSlug" });

            migrationBuilder.CreateIndex(
                name: "IX_TabooCards_Word",
                table: "TabooCards",
                column: "Word",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserAchievements_UserId_BadgeKey",
                table: "UserAchievements",
                columns: new[] { "UserId", "BadgeKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserProfiles_UserId",
                table: "UserProfiles",
                column: "UserId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DailySudokuAttempts");

            migrationBuilder.DropTable(
                name: "GameRoomStats");

            migrationBuilder.DropTable(
                name: "TabooCards");

            migrationBuilder.DropTable(
                name: "UserAchievements");

            migrationBuilder.DropTable(
                name: "UserProfiles");
        }
    }
}
