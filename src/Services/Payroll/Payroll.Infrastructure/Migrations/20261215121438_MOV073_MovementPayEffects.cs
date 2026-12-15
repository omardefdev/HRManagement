using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payroll.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-73 (P-4, P-5): the pay effect of a movement, one row per request under a unique index, and the unit and the regime a system
    /// change of the salary-change applier may now carry. No data step.
    /// </summary>
    public partial class MOV073_MovementPayEffects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ClearsRegimeCode",
                table: "PayProfileChangeRequests",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "ProposedOrgUnitId",
                table: "PayProfileChangeRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProposedRegimeCode",
                table: "PayProfileChangeRequests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MovementPayEffects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MovementType = table.Column<int>(type: "integer", nullable: false),
                    MovementRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AppliedFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    Outcome = table.Column<int>(type: "integer", nullable: false),
                    NoChangeReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ChangeRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    TargetGradeCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ProfileBeforeId = table.Column<Guid>(type: "uuid", nullable: true),
                    PayGradeBeforeId = table.Column<Guid>(type: "uuid", nullable: true),
                    BaseSalaryBefore = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    OrgUnitBeforeId = table.Column<Guid>(type: "uuid", nullable: true),
                    RegimeCodeBefore = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ProfileAfterId = table.Column<Guid>(type: "uuid", nullable: true),
                    PayGradeAfterId = table.Column<Guid>(type: "uuid", nullable: true),
                    BaseSalaryAfter = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    OrgUnitAfterId = table.Column<Guid>(type: "uuid", nullable: true),
                    RegimeCodeAfter = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    PendingRetroAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    PendingFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    PendingTo = table.Column<DateOnly>(type: "date", nullable: true),
                    FromEarlierVersion = table.Column<bool>(type: "boolean", nullable: false),
                    ExecutedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AppliedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Compensation = table.Column<int>(type: "integer", nullable: false),
                    CompensationChangeRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    CompensatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovementPayEffects", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MovementPayEffects_EmployeeId",
                table: "MovementPayEffects",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_MovementPayEffects_OnePerRequest",
                table: "MovementPayEffects",
                columns: new[] { "TenantId", "MovementType", "MovementRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MovementPayEffects_TenantId_PendingFrom",
                table: "MovementPayEffects",
                columns: new[] { "TenantId", "PendingFrom" });

            // PLAN-73 (P-4): a tenant table, ENABLE and FORCE, with the standard policy (PLAN-69). No data step: no existing row changes.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "MovementPayEffects");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MovementPayEffects");

            migrationBuilder.DropColumn(
                name: "ClearsRegimeCode",
                table: "PayProfileChangeRequests");

            migrationBuilder.DropColumn(
                name: "ProposedOrgUnitId",
                table: "PayProfileChangeRequests");

            migrationBuilder.DropColumn(
                name: "ProposedRegimeCode",
                table: "PayProfileChangeRequests");
        }
    }
}
