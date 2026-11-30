using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nights.Migrations
{
    /// <inheritdoc />
    public partial class AddTasniflowWorkspaceModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TasniflowLists",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DisplayOrder = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TasniflowLists", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TasniflowUserProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false, defaultValue: ""),
                    ProfileImageFileName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    ExternalAvatarUrl = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    LastSelectedListKey = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false, defaultValue: "all"),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TasniflowUserProfiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TasniflowTasks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ListId = table.Column<int>(type: "int", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Content = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false, defaultValue: ""),
                    IsImportant = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    IsDaily = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    DailyDurationMinutes = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    DueDateUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsCompleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    Status = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    StartTimeUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ElapsedTimeMs = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    DisplayOrder = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TasniflowTasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TasniflowTasks_TasniflowLists_ListId",
                        column: x => x.ListId,
                        principalTable: "TasniflowLists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TasniflowLists_UserId_DisplayOrder",
                table: "TasniflowLists",
                columns: new[] { "UserId", "DisplayOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_TasniflowLists_UserId_Name",
                table: "TasniflowLists",
                columns: new[] { "UserId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_TasniflowTasks_ListId",
                table: "TasniflowTasks",
                column: "ListId");

            migrationBuilder.CreateIndex(
                name: "IX_TasniflowTasks_UserId_DisplayOrder",
                table: "TasniflowTasks",
                columns: new[] { "UserId", "DisplayOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_TasniflowTasks_UserId_ListId",
                table: "TasniflowTasks",
                columns: new[] { "UserId", "ListId" });

            migrationBuilder.CreateIndex(
                name: "IX_TasniflowTasks_UserId_Status",
                table: "TasniflowTasks",
                columns: new[] { "UserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "UX_TasniflowUserProfiles_UserId",
                table: "TasniflowUserProfiles",
                column: "UserId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TasniflowTasks");

            migrationBuilder.DropTable(
                name: "TasniflowUserProfiles");

            migrationBuilder.DropTable(
                name: "TasniflowLists");
        }
    }
}
