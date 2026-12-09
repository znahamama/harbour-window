using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HarbourWindow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UseTwoMinuteEcccWind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)1 },
                column: "source_field",
                value: "avg_wnd_spd_10m_pst2mts");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)3 },
                column: "source_field",
                value: "avg_wnd_dir_10m_pst2mts");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)1 },
                column: "source_field",
                value: "avg_wnd_spd_10m_pst2mts");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)3 },
                column: "source_field",
                value: "avg_wnd_dir_10m_pst2mts");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)1 },
                column: "source_field",
                value: "avg_wnd_spd_10m_pst10mts");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)3 },
                column: "source_field",
                value: "avg_wnd_dir_10m_pst10mts");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)1 },
                column: "source_field",
                value: "avg_wnd_spd_10m_pst10mts");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)3 },
                column: "source_field",
                value: "avg_wnd_dir_10m_pst10mts");
        }
    }
}
