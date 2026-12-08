using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nights.Migrations
{
    /// <inheritdoc />
    public partial class AddTasniflowDailyGoalsAndReset : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CurrentValue",
                table: "TasniflowTasks",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "GoalType",
                table: "TasniflowTasks",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "LastResetDateTr",
                table: "TasniflowTasks",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TargetValue",
                table: "TasniflowTasks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UnitLabel",
                table: "TasniflowTasks",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);
            // Geriye uyumluluk: süre hedefi (DailyDurationMinutes) olan günlük görevleri yeni hedef modeline taşı
            migrationBuilder.Sql(
                "UPDATE [TasniflowTasks] SET [GoalType] = 1, [TargetValue] = [DailyDurationMinutes], [UnitLabel] = N'Dk' " +
                "WHERE [IsDaily] = 1 AND [DailyDurationMinutes] > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CurrentValue",
                table: "TasniflowTasks");

            migrationBuilder.DropColumn(
                name: "GoalType",
                table: "TasniflowTasks");

            migrationBuilder.DropColumn(
                name: "LastResetDateTr",
                table: "TasniflowTasks");

            migrationBuilder.DropColumn(
                name: "TargetValue",
                table: "TasniflowTasks");

            migrationBuilder.DropColumn(
                name: "UnitLabel",
                table: "TasniflowTasks");
        }
    }
}
