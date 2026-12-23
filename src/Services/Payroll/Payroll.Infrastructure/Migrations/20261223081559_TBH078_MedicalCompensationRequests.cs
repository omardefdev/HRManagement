using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payroll.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH078_MedicalCompensationRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MedicalCompensationRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    DecisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    LegalReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DecisionDay = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecisionNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    AdjustmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    CancellationReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    NeedsDecision = table.Column<bool>(type: "boolean", nullable: false),
                    NeedsDecisionNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalCompensationRequests", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCompensationRequests_AdjustmentId",
                table: "MedicalCompensationRequests",
                column: "AdjustmentId",
                unique: true,
                filter: "\"AdjustmentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCompensationRequests_EmployeeId",
                table: "MedicalCompensationRequests",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCompensationRequests_TenantId_DecisionId",
                table: "MedicalCompensationRequests",
                columns: new[] { "TenantId", "DecisionId" },
                unique: true);

            // PLAN-78 (P-9): a tenant table — row security enabled and forced, with the standard policy.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "MedicalCompensationRequests");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRlsMigrationHelper.DisableRls(migrationBuilder, "MedicalCompensationRequests");

            migrationBuilder.DropTable(
                name: "MedicalCompensationRequests");
        }
    }
}
