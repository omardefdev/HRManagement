using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Health.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-79 (review): two clinicians may edit one health status entry or one retirement file at once — one wins, the other is refused.
    /// PostgreSQL's system column xmin is the token, so this adds no column to the tables (EF records it in the model only).
    /// </summary>
    public partial class TBH079_ReviewConcurrency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "HealthStatusEntries",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "HealthRetirementRecords",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "xmin",
                table: "HealthStatusEntries");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "HealthRetirementRecords");
        }
    }
}
