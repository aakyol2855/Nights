using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nights.Migrations
{
    /// <inheritdoc />
    public partial class AddNoteVisibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Notes_IsDeleted_IsPinned_CreatedAt",
                table: "Notes");

            migrationBuilder.AddColumn<int>(
                name: "Visibility",
                table: "Notes",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "IX_Notes_IsDeleted_Visibility_IsPinned_CreatedAt",
                table: "Notes",
                columns: new[] { "IsDeleted", "Visibility", "IsPinned", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Notes_IsDeleted_Visibility_IsPinned_CreatedAt",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "Visibility",
                table: "Notes");

            migrationBuilder.CreateIndex(
                name: "IX_Notes_IsDeleted_IsPinned_CreatedAt",
                table: "Notes",
                columns: new[] { "IsDeleted", "IsPinned", "CreatedAt" });
        }
    }
}
