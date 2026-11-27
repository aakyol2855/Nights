using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nights.Migrations
{
    /// <inheritdoc />
    public partial class AddMubarezePvpMatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MubarezeMatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MatchCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ChallengerUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ChallengerUserName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    OpponentUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    OpponentUserName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    GeographyMode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CurrentGeography = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    CurrentRound = table.Column<int>(type: "int", nullable: false),
                    CurrentTurnUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    TurnStartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TurnTimeoutSeconds = table.Column<int>(type: "int", nullable: false),
                    StateJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    StateVersion = table.Column<int>(type: "int", nullable: false),
                    WinnerUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    WinnerUserName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MubarezeMatches", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MubarezeMatchMoves",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MatchId = table.Column<int>(type: "int", nullable: false),
                    MoveNumber = table.Column<int>(type: "int", nullable: false),
                    RoundNumber = table.Column<int>(type: "int", nullable: false),
                    ActorUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ActorUserName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    MoveType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CardId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    TargetRow = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    Summary = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MubarezeMatchMoves", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MubarezeMatchMoves_MubarezeMatches_MatchId",
                        column: x => x.MatchId,
                        principalTable: "MubarezeMatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MubarezeMatches_ChallengerUserId_Status_IsDeleted",
                table: "MubarezeMatches",
                columns: new[] { "ChallengerUserId", "Status", "IsDeleted" });

            migrationBuilder.CreateIndex(
                name: "IX_MubarezeMatches_MatchCode",
                table: "MubarezeMatches",
                column: "MatchCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MubarezeMatches_OpponentUserId_Status_IsDeleted",
                table: "MubarezeMatches",
                columns: new[] { "OpponentUserId", "Status", "IsDeleted" });

            migrationBuilder.CreateIndex(
                name: "IX_MubarezeMatchMoves_MatchId_MoveNumber",
                table: "MubarezeMatchMoves",
                columns: new[] { "MatchId", "MoveNumber" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MubarezeMatchMoves");

            migrationBuilder.DropTable(
                name: "MubarezeMatches");
        }
    }
}
