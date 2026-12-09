using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HarbourWindow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SplitRowsRejected : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "rows_future",
                table: "ingestion_runs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "rows_null",
                table: "ingestion_runs",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "rows_future",
                table: "ingestion_runs");

            migrationBuilder.DropColumn(
                name: "rows_null",
                table: "ingestion_runs");
        }
    }
}
