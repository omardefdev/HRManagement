using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Records.Archive.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-81 (P-4, P-6, P-12, P-13): the unit an item was archived in; a reference unique in its agency, as HR.Core numbers it; the agency's
    /// units and employees' units; the requests to tie an item to its employee; the list's index. The three new tables have their row security.
    /// </summary>
    public partial class ARC081_ItemSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ArchiveItems_ReferenceNumber",
                table: "ArchiveItems");

            migrationBuilder.AddColumn<Guid>(
                name: "OrgUnitId",
                table: "ArchiveItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ArchiveEmployeeLinkRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ArchiveItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecisionNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchiveEmployeeLinkRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ArchiveEmployeeLinkRequests_ArchiveItems_ArchiveItemId",
                        column: x => x.ArchiveItemId,
                        principalTable: "ArchiveItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeOrgUnitSnapshots",
                columns: table => new
                {
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrimaryOrgUnitId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeOrgUnitSnapshots", x => x.EmployeeId);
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
                name: "IX_ArchiveItems_TenantId_CreatedAt",
                table: "ArchiveItems",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveItems_TenantId_ReferenceNumber",
                table: "ArchiveItems",
                columns: new[] { "TenantId", "ReferenceNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveEmployeeLinkRequests_OneOpen",
                table: "ArchiveEmployeeLinkRequests",
                column: "ArchiveItemId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveEmployeeLinkRequests_TenantId_Status",
                table: "ArchiveEmployeeLinkRequests",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeOrgUnitSnapshots_PrimaryOrgUnitId",
                table: "EmployeeOrgUnitSnapshots",
                column: "PrimaryOrgUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_OrgUnitSnapshots_ParentId",
                table: "OrgUnitSnapshots",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_OrgUnitSnapshots_TenantId_MaterializedPath",
                table: "OrgUnitSnapshots",
                columns: new[] { "TenantId", "MaterializedPath" });

            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "ArchiveEmployeeLinkRequests", "EmployeeOrgUnitSnapshots", "OrgUnitSnapshots");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ArchiveEmployeeLinkRequests");

            migrationBuilder.DropTable(
                name: "EmployeeOrgUnitSnapshots");

            migrationBuilder.DropTable(
                name: "OrgUnitSnapshots");

            migrationBuilder.DropIndex(
                name: "IX_ArchiveItems_TenantId_CreatedAt",
                table: "ArchiveItems");

            migrationBuilder.DropIndex(
                name: "IX_ArchiveItems_TenantId_ReferenceNumber",
                table: "ArchiveItems");

            migrationBuilder.DropColumn(
                name: "OrgUnitId",
                table: "ArchiveItems");

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveItems_ReferenceNumber",
                table: "ArchiveItems",
                column: "ReferenceNumber",
                unique: true);
        }
    }
}
