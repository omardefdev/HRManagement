using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Contracts.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-71 (P-5): the hire's service start date on HR.Contracts' copy of the employee (what <c>IEmployeeCreated</c> v7 carries; empty for
    /// every employee known before, whose hire date HR.Core gives), and the record of the leave years' openings and closings
    /// (<c>LeaveYearRuns</c>, a tenant table under forced row security). No data step.
    /// </summary>
    public partial class LVA071_EmployeeSnapshotDates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "ServiceStartDate",
                table: "EmployeeOrgUnitSnapshots",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LeaveYearRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Step = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Made = table.Column<int>(type: "integer", nullable: false),
                    Skipped = table.Column<int>(type: "integer", nullable: false),
                    Refused = table.Column<int>(type: "integer", nullable: false),
                    Details = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveYearRuns", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveYearRuns_TenantId_Year_Step_StartedAt",
                table: "LeaveYearRuns",
                columns: new[] { "TenantId", "Year", "Step", "StartedAt" });

            // A tenant table like every other: ENABLE and FORCE with the standard policy (TEN-002C).
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "LeaveYearRuns");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LeaveYearRuns");

            migrationBuilder.DropColumn(
                name: "ServiceStartDate",
                table: "EmployeeOrgUnitSnapshots");
        }
    }
}
