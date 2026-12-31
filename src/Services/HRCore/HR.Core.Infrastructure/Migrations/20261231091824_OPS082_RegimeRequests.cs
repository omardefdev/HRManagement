using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Core.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OPS082_RegimeRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmployeeRegimeClassificationRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmploymentRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromRegimeId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ToRegimeId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ConditionCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DecisionReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecisionNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeRegimeClassificationRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeRegimeClassificationRequests_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeRegimeClassificationRequests_EmploymentRecords_Empl~",
                        column: x => x.EmploymentRecordId,
                        principalTable: "EmploymentRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeRegimeClassificationRequests_EmployeeId",
                table: "EmployeeRegimeClassificationRequests",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeRegimeClassificationRequests_EmploymentRecordId",
                table: "EmployeeRegimeClassificationRequests",
                column: "EmploymentRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeRegimeClassificationRequests_OneOpen",
                table: "EmployeeRegimeClassificationRequests",
                columns: new[] { "TenantId", "EmployeeId" },
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeRegimeClassificationRequests_Tenant_Status",
                table: "EmployeeRegimeClassificationRequests",
                columns: new[] { "TenantId", "Status", "RequestedAt" });

            // PLAN-82: a tenant table — ENABLE and FORCE row security with the standard policy.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "EmployeeRegimeClassificationRequests");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeRegimeClassificationRequests");
        }
    }
}
