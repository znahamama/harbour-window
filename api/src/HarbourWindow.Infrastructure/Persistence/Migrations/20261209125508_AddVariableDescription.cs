using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HarbourWindow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVariableDescription : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "description",
                table: "variables",
                type: "text",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)1,
                column: "description",
                value: "Wind speed averaged over the reporting period, at the sensor's height.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)2,
                column: "description",
                value: "Highest wind speed (gust) in the reporting period, at the sensor's height.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)3,
                column: "description",
                value: "Direction the wind blows from, in degrees clockwise from true north.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)4,
                column: "description",
                value: "Air temperature near the station.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)5,
                column: "description",
                value: "Atmospheric pressure. Land stations report it reduced to mean sea level.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)6,
                column: "description",
                value: "Water temperature at the surface, measured by the buoy.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)7,
                column: "description",
                value: "Average height of the highest third of waves, trough to crest.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)8,
                column: "description",
                value: "Highest single wave in the measurement period, trough to crest.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)9,
                column: "description",
                value: "Period of the highest wave in the measurement period.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)10,
                column: "description",
                value: "Mean wave direction in degrees clockwise from true north. Each station states whether it is the direction waves come from or travel toward.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)11,
                column: "description",
                value: "Speed of the water current near the surface.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)12,
                column: "description",
                value: "Direction the surface current flows toward, in degrees clockwise from true north.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)13,
                column: "description",
                value: "Temperature at which the air would become saturated with water vapour.");

            migrationBuilder.UpdateData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)14,
                column: "description",
                value: "Water vapour in the air as a percentage of saturation.");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "description",
                table: "variables");
        }
    }
}
