using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nights.Migrations
{
    /// <inheritdoc />
    public partial class AddMedicalCards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MedicalCardPacks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Key = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalCardPacks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MedicalCardProgresses",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CardKey = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    IntervalDays = table.Column<double>(type: "float", nullable: false),
                    DueAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reviews = table.Column<int>(type: "int", nullable: false),
                    Lapses = table.Column<int>(type: "int", nullable: false),
                    FirstAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalCardProgresses", x => new { x.UserId, x.CardKey });
                });

            migrationBuilder.CreateTable(
                name: "MedicalCardReports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CardKey = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    Text = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ResolvedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalCardReports", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MedicalCards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PackId = table.Column<int>(type: "int", nullable: false),
                    Key = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Front = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    FrontNormalized = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Answer = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Info = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Detail = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: false),
                    SourcesJson = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    ImageHash = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: true),
                    ImageAuthor = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ImageLicence = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ImagePage = table.Column<string>(type: "nvarchar(800)", maxLength: 800, nullable: true),
                    AsksImage = table.Column<bool>(type: "bit", nullable: false),
                    IsHidden = table.Column<bool>(type: "bit", nullable: false),
                    ContentHash = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalCards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MedicalCards_MedicalCardPacks_PackId",
                        column: x => x.PackId,
                        principalTable: "MedicalCardPacks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCardPacks_Key",
                table: "MedicalCardPacks",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCardReports_ResolvedAtUtc",
                table: "MedicalCardReports",
                column: "ResolvedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCardReports_UserId_CardKey",
                table: "MedicalCardReports",
                columns: new[] { "UserId", "CardKey" });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCards_ImageHash",
                table: "MedicalCards",
                column: "ImageHash");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCards_Key",
                table: "MedicalCards",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCards_PackId",
                table: "MedicalCards",
                column: "PackId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MedicalCardProgresses");

            migrationBuilder.DropTable(
                name: "MedicalCardReports");

            migrationBuilder.DropTable(
                name: "MedicalCards");

            migrationBuilder.DropTable(
                name: "MedicalCardPacks");
        }
    }
}
