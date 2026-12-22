using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Core.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ER076_ActiveSanction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "DisciplinarySuspendedUntil",
                table: "Employees",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ActiveSanctions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActionId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    SanctionCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SanctionName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    LegalReference = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    IsLab = table.Column<bool>(type: "boolean", nullable: false),
                    EffectFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    SuspensionLastDay = table.Column<DateOnly>(type: "date", nullable: true),
                    SuspensionApplied = table.Column<bool>(type: "boolean", nullable: false),
                    SuspensionEndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    PromotionBlockedUntil = table.Column<DateOnly>(type: "date", nullable: true),
                    RaiseBlockedUntil = table.Column<DateOnly>(type: "date", nullable: true),
                    ErasureDueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    RevisedByAppealId = table.Column<Guid>(type: "uuid", nullable: true),
                    RevisionOutcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    EndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ActiveSanctions", x => x.Id);
                });

            // PLAN-76 (P-8): a tenant table — row security enabled and forced, with the standard policy.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "ActiveSanctions");

            migrationBuilder.CreateIndex(
                name: "IX_ActiveSanctions_OnePerDecision",
                table: "ActiveSanctions",
                columns: new[] { "TenantId", "ActionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ActiveSanctions_TenantId_EmployeeId",
                table: "ActiveSanctions",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_ActiveSanctions_TenantId_SuspensionEndedOn_SuspensionLastDay",
                table: "ActiveSanctions",
                columns: new[] { "TenantId", "SuspensionEndedOn", "SuspensionLastDay" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRlsMigrationHelper.DisableRls(migrationBuilder, "ActiveSanctions");

            migrationBuilder.DropTable(
                name: "ActiveSanctions");

            migrationBuilder.DropColumn(
                name: "DisciplinarySuspendedUntil",
                table: "Employees");
        }
    }
}
