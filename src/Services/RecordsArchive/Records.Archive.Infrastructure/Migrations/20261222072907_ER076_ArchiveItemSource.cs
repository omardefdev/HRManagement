using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Records.Archive.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ER076_ArchiveItemSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DocumentClassifications_Code",
                table: "DocumentClassifications");

            migrationBuilder.AddColumn<Guid>(
                name: "EmployeeId",
                table: "ArchiveItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceId",
                table: "ArchiveItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceType",
                table: "ArchiveItems",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentClassifications_TenantId_Code",
                table: "DocumentClassifications",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveItems_OnePerSource",
                table: "ArchiveItems",
                columns: new[] { "TenantId", "SourceType", "SourceId" },
                unique: true,
                filter: "\"SourceType\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveItems_TenantId_EmployeeId",
                table: "ArchiveItems",
                columns: new[] { "TenantId", "EmployeeId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DocumentClassifications_TenantId_Code",
                table: "DocumentClassifications");

            migrationBuilder.DropIndex(
                name: "IX_ArchiveItems_OnePerSource",
                table: "ArchiveItems");

            migrationBuilder.DropIndex(
                name: "IX_ArchiveItems_TenantId_EmployeeId",
                table: "ArchiveItems");

            migrationBuilder.DropColumn(
                name: "EmployeeId",
                table: "ArchiveItems");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "ArchiveItems");

            migrationBuilder.DropColumn(
                name: "SourceType",
                table: "ArchiveItems");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentClassifications_Code",
                table: "DocumentClassifications",
                column: "Code",
                unique: true);
        }
    }
}
