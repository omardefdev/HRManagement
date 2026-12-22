using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Compliance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ER075_Inquiry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "InquiryId",
                table: "DisciplinaryActions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DisciplinaryInquiries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    InvestigatorEmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ComplaintId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssignedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    AssignedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Hearing = table.Column<int>(type: "integer", nullable: true),
                    RecordFileId = table.Column<Guid>(type: "uuid", nullable: true),
                    Conclusion = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ClosedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DisciplinaryInquiries", x => x.Id);
                });

            // PLAN-75 (P-4): a tenant table — row security enabled and forced, with the standard policy.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "DisciplinaryInquiries");

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryActions_InquiryId",
                table: "DisciplinaryActions",
                column: "InquiryId",
                unique: true,
                filter: "\"InquiryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryInquiries_TenantId_EmployeeId",
                table: "DisciplinaryInquiries",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryInquiries_TenantId_InvestigatorEmployeeId_Status",
                table: "DisciplinaryInquiries",
                columns: new[] { "TenantId", "InvestigatorEmployeeId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRlsMigrationHelper.DisableRls(migrationBuilder, "DisciplinaryInquiries");

            migrationBuilder.DropTable(
                name: "DisciplinaryInquiries");

            migrationBuilder.DropIndex(
                name: "IX_DisciplinaryActions_InquiryId",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "InquiryId",
                table: "DisciplinaryActions");
        }
    }
}
