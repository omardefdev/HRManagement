using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payroll.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ER076_DeductionSchedule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DisciplinaryDeductionSchedules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActionId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectJson = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    SanctionName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    BaseSalary = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ScheduledTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RevisedByAppealId = table.Column<Guid>(type: "uuid", nullable: true),
                    RevisedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    StandingEffectJson = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    RefundAdjustmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    RefundAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DisciplinaryDeductionSchedules", x => x.Id);
                });

            // PLAN-76 (P-7): a tenant table — row security enabled and forced, with the standard policy.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "DisciplinaryDeductionSchedules");

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryDeductionSchedules_OnePerDecision",
                table: "DisciplinaryDeductionSchedules",
                columns: new[] { "TenantId", "ActionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryDeductionSchedules_TenantId_EmployeeId",
                table: "DisciplinaryDeductionSchedules",
                columns: new[] { "TenantId", "EmployeeId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRlsMigrationHelper.DisableRls(migrationBuilder, "DisciplinaryDeductionSchedules");

            migrationBuilder.DropTable(
                name: "DisciplinaryDeductionSchedules");
        }
    }
}
