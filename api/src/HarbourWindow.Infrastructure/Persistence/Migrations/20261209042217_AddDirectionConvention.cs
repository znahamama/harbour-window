using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HarbourWindow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDirectionConvention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "direction_convention",
                table: "station_variables",
                type: "text",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)1 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)2 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)3 },
                column: "direction_convention",
                value: "from");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)4 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)5 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)6 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)7 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)8 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)9 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)10 },
                column: "direction_convention",
                value: "to");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)11 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)12 },
                column: "direction_convention",
                value: "to");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)1 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)2 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)3 },
                column: "direction_convention",
                value: "from");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)4 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)5 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)6 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)7 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)8 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)9 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)10 },
                column: "direction_convention",
                value: "from");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)11 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)12 },
                column: "direction_convention",
                value: "to");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)1 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)3 },
                column: "direction_convention",
                value: "from");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)4 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)5 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)13 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)14 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)1 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)3 },
                column: "direction_convention",
                value: "from");

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)4 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)5 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)13 },
                column: "direction_convention",
                value: null);

            migrationBuilder.UpdateData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)14 },
                column: "direction_convention",
                value: null);

            migrationBuilder.AddCheckConstraint(
                name: "ck_station_variables_direction_convention",
                table: "station_variables",
                sql: "direction_convention in ('from', 'to')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_station_variables_direction_convention",
                table: "station_variables");

            migrationBuilder.DropColumn(
                name: "direction_convention",
                table: "station_variables");
        }
    }
}
