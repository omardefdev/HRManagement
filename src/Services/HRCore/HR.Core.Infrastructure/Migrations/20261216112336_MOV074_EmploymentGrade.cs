using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Core.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MOV074_EmploymentGrade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "GradeEffectiveFrom",
                table: "EmploymentRecords",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "GradePromotionRequestId",
                table: "EmploymentRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GradeStep",
                table: "EmploymentRecords",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayGradeCode",
                table: "EmploymentRecords",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DelegationRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    DelegationRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    HostOrg = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DelegationRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DelegationRecords_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DelegationRecords_EmployeeId",
                table: "DelegationRecords",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_DelegationRecords_TenantId_EmployeeId",
                table: "DelegationRecords",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "UX_DelegationRecords_OnePerRequest",
                table: "DelegationRecords",
                columns: new[] { "TenantId", "DelegationRequestId" },
                unique: true);

            // PLAN-74: a tenant table — ENABLE and FORCE row security with the standard policy.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "DelegationRecords");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DelegationRecords");

            migrationBuilder.DropColumn(
                name: "GradeEffectiveFrom",
                table: "EmploymentRecords");

            migrationBuilder.DropColumn(
                name: "GradePromotionRequestId",
                table: "EmploymentRecords");

            migrationBuilder.DropColumn(
                name: "GradeStep",
                table: "EmploymentRecords");

            migrationBuilder.DropColumn(
                name: "PayGradeCode",
                table: "EmploymentRecords");
        }
    }
}
