using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace HarbourWindow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeedPhase1Stations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "sources",
                columns: new[] { "id", "attribution", "base_url", "code", "licence_name", "licence_url", "name" },
                values: new object[,]
                {
                    { (short)1, "Marine Institute, Memorial University of Newfoundland (SmartAtlantic), licensed under CC BY 4.0. Units converted by Harbour Window.", "https://www.smartatlantic.ca/erddap", "smartatlantic-erddap", "CC BY 4.0", "https://creativecommons.org/licenses/by/4.0/", "SmartAtlantic ERDDAP" },
                    { (short)2, "Data Source: Environment and Climate Change Canada. Contains information licenced under the Data Server End-use Licence of Environment and Climate Change Canada. Units converted by Harbour Window.", "https://api.weather.gc.ca", "eccc-swob", "ECCC Data Server End-use Licence", "https://eccc-msc.github.io/open-data/licence/readme_en/", "ECCC SWOB real-time observations" }
                });

            migrationBuilder.InsertData(
                table: "variables",
                columns: new[] { "id", "code", "name", "unit" },
                values: new object[,]
                {
                    { (short)1, "wind_speed_avg", "Wind speed (average)", "m/s" },
                    { (short)2, "wind_speed_max", "Wind speed (maximum)", "m/s" },
                    { (short)3, "wind_direction", "Wind direction (from)", "deg" },
                    { (short)4, "air_temperature", "Air temperature", "degC" },
                    { (short)5, "air_pressure", "Air pressure", "hPa" },
                    { (short)6, "sea_surface_temperature", "Sea surface temperature", "degC" },
                    { (short)7, "wave_height_significant", "Significant wave height", "m" },
                    { (short)8, "wave_height_max", "Maximum wave height", "m" },
                    { (short)9, "wave_period_max", "Maximum wave period", "s" },
                    { (short)10, "wave_direction", "Wave direction", "deg" },
                    { (short)11, "current_speed_surface", "Surface current speed", "m/s" },
                    { (short)12, "current_direction_surface", "Surface current direction", "deg" },
                    { (short)13, "dew_point_temperature", "Dew point temperature", "degC" },
                    { (short)14, "relative_humidity", "Relative humidity", "%" }
                });

            migrationBuilder.InsertData(
                table: "stations",
                columns: new[] { "id", "attribution", "code", "expected_interval", "external_id", "is_active", "kind", "last_observation_at", "last_poll_at", "last_poll_error", "last_poll_status", "latitude", "longitude", "name", "offline_after", "source_id", "stale_after", "time_zone" },
                values: new object[,]
                {
                    { 1, null, "holyrood-buoy-2", new TimeSpan(0, 1, 0, 0, 0), "SMA_Holyrood_Buoy2", true, "buoy", null, null, null, null, 47.461835000000001, -53.108106999999997, "Holyrood Buoy 2", new TimeSpan(3, 0, 0, 0, 0), (short)1, new TimeSpan(0, 2, 0, 0, 0), "America/St_Johns" },
                    { 2, null, "st-johns-buoy", new TimeSpan(0, 0, 30, 0, 0), "SMA_st_johns", true, "buoy", null, null, null, null, 47.567160000000001, -52.630578, "St. John's Buoy", new TimeSpan(3, 0, 0, 0, 0), (short)1, new TimeSpan(0, 1, 0, 0, 0), "America/St_Johns" },
                    { 3, null, "st-johns-west-climate", new TimeSpan(0, 1, 0, 0, 0), "CAJW", true, "land", null, null, null, null, 47.513399999999997, -52.783299999999997, "St. John's West Climate", new TimeSpan(3, 0, 0, 0, 0), (short)2, new TimeSpan(0, 2, 0, 0, 0), "America/St_Johns" },
                    { 4, "Data Source: Environment and Climate Change Canada. Contains information licenced under the Data Server End-use Licence of Environment and Climate Change Canada. Units converted by Harbour Window. Observational data provided by NAV CANADA. All rights reserved.", "st-johns-international", new TimeSpan(0, 1, 0, 0, 0), "CYYT", true, "land", null, null, null, null, 47.618600000000001, -52.752400000000002, "St. John's International", new TimeSpan(3, 0, 0, 0, 0), (short)2, new TimeSpan(0, 2, 0, 0, 0), "America/St_Johns" }
                });

            migrationBuilder.InsertData(
                table: "station_variables",
                columns: new[] { "station_id", "variable_id", "source_field", "source_unit" },
                values: new object[,]
                {
                    { 1, (short)1, "wind_spd_avg", "m s-1" },
                    { 1, (short)2, "wind_spd_max", "m s-1" },
                    { 1, (short)3, "wind_dir_avg", "degree" },
                    { 1, (short)4, "air_temp_avg", "degree_C" },
                    { 1, (short)5, "air_pressure_avg", "mbar" },
                    { 1, (short)6, "surface_temp_avg", "degree_C" },
                    { 1, (short)7, "wave_ht_sig", "m" },
                    { 1, (short)8, "wave_ht_max", "m" },
                    { 1, (short)9, "wave_period_max", "s" },
                    { 1, (short)10, "wave_dir_avg", "degree" },
                    { 1, (short)11, "curr_spd_avg", "mm s-1" },
                    { 1, (short)12, "curr_dir_avg", "degree" },
                    { 2, (short)1, "wind_spd_avg", "m s-1" },
                    { 2, (short)2, "wind_spd_max", "m s-1" },
                    { 2, (short)3, "wind_dir_avg", "degree" },
                    { 2, (short)4, "air_temp_avg", "degree_C" },
                    { 2, (short)5, "air_pressure_avg", "mbar" },
                    { 2, (short)6, "surface_temp_avg", "degree_C" },
                    { 2, (short)7, "wave_ht_sig", "m" },
                    { 2, (short)8, "wave_ht_max", "m" },
                    { 2, (short)9, "wave_period_max", "s" },
                    { 2, (short)10, "wave_dir_avg", "degree" },
                    { 2, (short)11, "curr_spd_avg", "mm s-1" },
                    { 2, (short)12, "curr_dir_avg", "degree" },
                    { 3, (short)1, "avg_wnd_spd_10m_pst10mts", "km/h" },
                    { 3, (short)3, "avg_wnd_dir_10m_pst10mts", "°" },
                    { 3, (short)4, "air_temp", "°C" },
                    { 3, (short)5, "mslp", "hPa" },
                    { 3, (short)13, "dwpt_temp", "°C" },
                    { 3, (short)14, "rel_hum", "%" },
                    { 4, (short)1, "avg_wnd_spd_10m_pst10mts", "km/h" },
                    { 4, (short)3, "avg_wnd_dir_10m_pst10mts", "°" },
                    { 4, (short)4, "air_temp", "°C" },
                    { 4, (short)5, "mslp", "hPa" },
                    { 4, (short)13, "dwpt_temp", "°C" },
                    { 4, (short)14, "rel_hum", "%" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)1 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)2 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)3 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)4 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)5 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)6 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)7 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)8 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)9 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)10 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)11 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 1, (short)12 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)1 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)2 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)3 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)4 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)5 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)6 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)7 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)8 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)9 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)10 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)11 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 2, (short)12 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)1 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)3 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)4 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)5 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)13 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 3, (short)14 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)1 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)3 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)4 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)5 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)13 });

            migrationBuilder.DeleteData(
                table: "station_variables",
                keyColumns: new[] { "station_id", "variable_id" },
                keyValues: new object[] { 4, (short)14 });

            migrationBuilder.DeleteData(
                table: "stations",
                keyColumn: "id",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "stations",
                keyColumn: "id",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "stations",
                keyColumn: "id",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "stations",
                keyColumn: "id",
                keyValue: 4);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)1);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)2);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)3);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)4);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)5);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)6);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)7);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)8);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)9);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)10);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)11);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)12);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)13);

            migrationBuilder.DeleteData(
                table: "variables",
                keyColumn: "id",
                keyValue: (short)14);

            migrationBuilder.DeleteData(
                table: "sources",
                keyColumn: "id",
                keyValue: (short)1);

            migrationBuilder.DeleteData(
                table: "sources",
                keyColumn: "id",
                keyValue: (short)2);
        }
    }
}
