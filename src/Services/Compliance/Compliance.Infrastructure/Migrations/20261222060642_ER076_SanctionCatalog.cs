using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Compliance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ER076_SanctionCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DisciplinaryCatalogVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalRegimeId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    MonthlyDeductionCapPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    IsLab = table.Column<bool>(type: "boolean", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    Editors = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CertifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CertifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PublishedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SupersededAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DisciplinaryCatalogVersions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DisciplinarySanctionTypes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Rank = table.Column<int>(type: "integer", nullable: false),
                    NameAr = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Category = table.Column<int>(type: "integer", nullable: false),
                    LegalSourceId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Article = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Str002ExceptionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DeductionPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    DeductionMonths = table.Column<int>(type: "integer", nullable: true),
                    SuspensionDays = table.Column<int>(type: "integer", nullable: true),
                    SuspensionPayPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    PromotionBlockMonths = table.Column<int>(type: "integer", nullable: true),
                    RaiseBlockMonths = table.Column<int>(type: "integer", nullable: true),
                    ErasureMonths = table.Column<int>(type: "integer", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DisciplinarySanctionTypes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DisciplinarySanctionTypes_DisciplinaryCatalogVersions_Catal~",
                        column: x => x.CatalogVersionId,
                        principalTable: "DisciplinaryCatalogVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // PLAN-76 (P-4): tenant tables — row security enabled and forced, with the standard policy.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "DisciplinaryCatalogVersions");
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "DisciplinarySanctionTypes");

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryCatalogVersions_OnePublished",
                table: "DisciplinaryCatalogVersions",
                columns: new[] { "TenantId", "LegalRegimeId" },
                unique: true,
                filter: "\"State\" = 3");

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryCatalogVersions_TenantId_LegalRegimeId_Number",
                table: "DisciplinaryCatalogVersions",
                columns: new[] { "TenantId", "LegalRegimeId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinarySanctionTypes_CatalogVersionId_Code",
                table: "DisciplinarySanctionTypes",
                columns: new[] { "CatalogVersionId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinarySanctionTypes_CatalogVersionId_Rank",
                table: "DisciplinarySanctionTypes",
                columns: new[] { "CatalogVersionId", "Rank" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRlsMigrationHelper.DisableRls(migrationBuilder, "DisciplinarySanctionTypes");
            TenantRlsMigrationHelper.DisableRls(migrationBuilder, "DisciplinaryCatalogVersions");

            migrationBuilder.DropTable(
                name: "DisciplinarySanctionTypes");

            migrationBuilder.DropTable(
                name: "DisciplinaryCatalogVersions");
        }
    }
}
