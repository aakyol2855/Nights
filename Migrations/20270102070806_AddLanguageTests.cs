using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nights.Migrations
{
    /// <inheritdoc />
    public partial class AddLanguageTests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UserLanguageTests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    LanguageId = table.Column<int>(type: "int", nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    OwnCorrect = table.Column<int>(type: "int", nullable: false),
                    OwnTotal = table.Column<int>(type: "int", nullable: false),
                    LowerCorrect = table.Column<int>(type: "int", nullable: false),
                    LowerTotal = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserLanguageTests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserLanguageTests_Languages_LanguageId",
                        column: x => x.LanguageId,
                        principalTable: "Languages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserLanguageTests_LanguageId",
                table: "UserLanguageTests",
                column: "LanguageId");

            migrationBuilder.CreateIndex(
                name: "IX_UserLanguageTests_UserId_LanguageId",
                table: "UserLanguageTests",
                columns: new[] { "UserId", "LanguageId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserLanguageTests");
        }
    }
}
