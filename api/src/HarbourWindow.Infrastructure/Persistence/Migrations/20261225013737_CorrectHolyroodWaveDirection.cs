using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HarbourWindow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CorrectHolyroodWaveDirection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)10 },
                column: "direction_convention",
                value: "from");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)10 },
                column: "direction_convention",
                value: "to");
        }
    }
}
