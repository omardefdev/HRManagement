using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Contracts.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-61 (P-5): the record's source and evidence. Every column is nullable or has a default (<c>SourceKind</c> is <c>Manual</c>), so
    /// the previous release keeps writing records on this schema; it writes no <c>SourceEntityId</c> and never meets the source's index.
    /// </summary>
    public partial class SEP061_SeparationSourceAndEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "EvidenceDate",
                table: "SeparationRecords",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EvidenceFileId",
                table: "SeparationRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EvidenceReference",
                table: "SeparationRecords",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LaterSourceReferences",
                table: "SeparationRecords",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LegalRuleStatus",
                table: "SeparationRecords",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NoticeExceptionReason",
                table: "SeparationRecords",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceEntityId",
                table: "SeparationRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceFinalityConfirmation",
                table: "SeparationRecords",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceKind",
                table: "SeparationRecords",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Manual");

            migrationBuilder.AddColumn<string>(
                name: "SourceReference",
                table: "SeparationRecords",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeparationRecords_Tenant_Source",
                table: "SeparationRecords",
                columns: new[] { "TenantId", "SourceKind", "SourceEntityId" },
                unique: true,
                filter: "\"SourceEntityId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SeparationRecords_Tenant_Source",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "EvidenceDate",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "EvidenceFileId",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "EvidenceReference",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "LaterSourceReferences",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "LegalRuleStatus",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "NoticeExceptionReason",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "SourceEntityId",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "SourceFinalityConfirmation",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "SourceKind",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "SourceReference",
                table: "SeparationRecords");
        }
    }
}
