using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Auth.Directory.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OPS082_LoginStages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "IdpProvisioningBatchId",
                table: "AuthUsers",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IdentityProvisioningBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    Requested = table.Column<int>(type: "integer", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdentityProvisioningBatches", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OrgUnitSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    MaterializedPath = table.Column<string>(type: "text", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    NameAr = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrgUnitSnapshots", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DirectoryEntries_TenantId_EmployeeId",
                table: "DirectoryEntries",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_AuthUsers_IdpProvisioningBatchId",
                table: "AuthUsers",
                column: "IdpProvisioningBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_AuthUsers_TenantId_EmployeeId",
                table: "AuthUsers",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_IdentityProvisioningBatches_TenantId_CreatedAt",
                table: "IdentityProvisioningBatches",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OrgUnitSnapshots_ParentId",
                table: "OrgUnitSnapshots",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_OrgUnitSnapshots_TenantId_MaterializedPath",
                table: "OrgUnitSnapshots",
                columns: new[] { "TenantId", "MaterializedPath" });

            // PLAN-82 (P-9): the numbers of the imported employees' login names (ImportedLoginNames): e1000001, e1000002…
            migrationBuilder.CreateSequence<long>(name: "ImportedLoginNumbers", startValue: 1_000_001L);

            // PLAN-82: two tenant tables — ENABLE and FORCE row security with the standard policy.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "IdentityProvisioningBatches", "OrgUnitSnapshots");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropSequence(name: "ImportedLoginNumbers");

            migrationBuilder.DropTable(
                name: "IdentityProvisioningBatches");

            migrationBuilder.DropTable(
                name: "OrgUnitSnapshots");

            migrationBuilder.DropIndex(
                name: "IX_DirectoryEntries_TenantId_EmployeeId",
                table: "DirectoryEntries");

            migrationBuilder.DropIndex(
                name: "IX_AuthUsers_IdpProvisioningBatchId",
                table: "AuthUsers");

            migrationBuilder.DropIndex(
                name: "IX_AuthUsers_TenantId_EmployeeId",
                table: "AuthUsers");

            migrationBuilder.DropColumn(
                name: "IdpProvisioningBatchId",
                table: "AuthUsers");
        }
    }
}
