using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nights.Migrations
{
    /// <inheritdoc />
    public partial class AddLanguageLevelsAndPacks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ContentHash",
                table: "Flashcards",
                type: "varchar(16)",
                unicode: false,
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExampleTranslation",
                table: "Flashcards",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPhrase",
                table: "Flashcards",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Key",
                table: "Flashcards",
                type: "varchar(16)",
                unicode: false,
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PackId",
                table: "Flashcards",
                type: "int",
                nullable: true);

            // Eski zorluk (1 kolay, 2 orta, 3 ileri) A2, B1, B2 seviyelerine karşılık gelir
            migrationBuilder.Sql("UPDATE Flashcards SET DifficultyLevel = DifficultyLevel + 1, IsPhrase = CASE WHEN FrontWordOrPhrase LIKE '% %' OR FrontWordOrPhrase LIKE '%-%' THEN 1 ELSE 0 END");

            migrationBuilder.CreateTable(
                name: "FlashcardPacks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Key = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FlashcardPacks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UserLanguageLevels",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    LanguageId = table.Column<int>(type: "int", nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    ProvenLevel = table.Column<int>(type: "int", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserLanguageLevels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserLanguageLevels_Languages_LanguageId",
                        column: x => x.LanguageId,
                        principalTable: "Languages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Flashcards_Key",
                table: "Flashcards",
                column: "Key",
                unique: true,
                filter: "[Key] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Flashcards_LanguageId_DifficultyLevel",
                table: "Flashcards",
                columns: new[] { "LanguageId", "DifficultyLevel" });

            migrationBuilder.CreateIndex(
                name: "IX_Flashcards_PackId",
                table: "Flashcards",
                column: "PackId");

            migrationBuilder.CreateIndex(
                name: "IX_FlashcardPacks_Key",
                table: "FlashcardPacks",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserLanguageLevels_LanguageId",
                table: "UserLanguageLevels",
                column: "LanguageId");

            migrationBuilder.CreateIndex(
                name: "IX_UserLanguageLevels_UserId_LanguageId",
                table: "UserLanguageLevels",
                columns: new[] { "UserId", "LanguageId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Flashcards_FlashcardPacks_PackId",
                table: "Flashcards",
                column: "PackId",
                principalTable: "FlashcardPacks",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE Flashcards SET DifficultyLevel = CASE WHEN DifficultyLevel <= 2 THEN 1 WHEN DifficultyLevel = 3 THEN 2 ELSE 3 END");

            migrationBuilder.DropForeignKey(
                name: "FK_Flashcards_FlashcardPacks_PackId",
                table: "Flashcards");

            migrationBuilder.DropTable(
                name: "FlashcardPacks");

            migrationBuilder.DropTable(
                name: "UserLanguageLevels");

            migrationBuilder.DropIndex(
                name: "IX_Flashcards_Key",
                table: "Flashcards");

            migrationBuilder.DropIndex(
                name: "IX_Flashcards_LanguageId_DifficultyLevel",
                table: "Flashcards");

            migrationBuilder.DropIndex(
                name: "IX_Flashcards_PackId",
                table: "Flashcards");

            migrationBuilder.DropColumn(
                name: "ContentHash",
                table: "Flashcards");

            migrationBuilder.DropColumn(
                name: "ExampleTranslation",
                table: "Flashcards");

            migrationBuilder.DropColumn(
                name: "IsPhrase",
                table: "Flashcards");

            migrationBuilder.DropColumn(
                name: "Key",
                table: "Flashcards");

            migrationBuilder.DropColumn(
                name: "PackId",
                table: "Flashcards");
        }
    }
}
