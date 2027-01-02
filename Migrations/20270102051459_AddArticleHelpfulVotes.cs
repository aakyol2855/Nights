using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nights.Migrations
{
    /// <inheritdoc />
    public partial class AddArticleHelpfulVotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ArticleHelpfulVotes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ArticleNoteId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    VoterKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArticleHelpfulVotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ArticleHelpfulVotes_ArticleNotes_ArticleNoteId",
                        column: x => x.ArticleNoteId,
                        principalTable: "ArticleNotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ArticleHelpfulVotes_ArticleNoteId_VoterKey",
                table: "ArticleHelpfulVotes",
                columns: new[] { "ArticleNoteId", "VoterKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ArticleHelpfulVotes_UserId",
                table: "ArticleHelpfulVotes",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ArticleHelpfulVotes");
        }
    }
}
