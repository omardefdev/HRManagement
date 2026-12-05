using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Core.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-63 (§1, §4): HR.Core's separation effects (one row per separation: the position its party vacated, the status before), a
    /// tenant table under forced row security from its creation, and the employee's rehire eligibility and review. No data change: every
    /// column is new and empty (a separation before this release has no eligibility, and a rehire then needs a review).
    /// </summary>
    public partial class SEP063_SeparationEffects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "LastSeparationRecordId",
                table: "Employees",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastSeparationType",
                table: "Employees",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RehireApproverId",
                table: "Employees",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RehireEligibility",
                table: "Employees",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RehireReviewReason",
                table: "Employees",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RehireReviewSeparationRecordId",
                table: "Employees",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RehireReviewedAt",
                table: "Employees",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SeparationEffects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SeparationRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    VacatedPositionId = table.Column<Guid>(type: "uuid", nullable: true),
                    PreviousEmploymentStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DecisionNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ExecutedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CompensatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeparationEffects", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SeparationEffects_SeparationRecordId",
                table: "SeparationEffects",
                column: "SeparationRecordId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeparationEffects_TenantId_EmployeeId",
                table: "SeparationEffects",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_SeparationEffects_VacatedPositionId",
                table: "SeparationEffects",
                column: "VacatedPositionId");

            // PLAN-63: a tenant table, under forced row security from its creation (ENABLE, FORCE, the policy WITH CHECK).
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "SeparationEffects");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SeparationEffects");

            migrationBuilder.DropColumn(
                name: "LastSeparationRecordId",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "LastSeparationType",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "RehireApproverId",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "RehireEligibility",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "RehireReviewReason",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "RehireReviewSeparationRecordId",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "RehireReviewedAt",
                table: "Employees");
        }
    }
}
