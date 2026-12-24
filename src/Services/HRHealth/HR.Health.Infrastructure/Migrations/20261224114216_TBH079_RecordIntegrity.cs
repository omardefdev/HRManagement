using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Health.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH079_RecordIntegrity : Migration
    {
        /// <summary>
        /// PLAN-79 (P-6, G-TBH-10): before one active card per agency, employee and provider is enforced, the duplicates an employee holds
        /// are suspended, never revoked: per employee and provider (trimmed and lower-cased, a missing one is one provider), the newest
        /// active card — by its issue day, then its id — stays active, and every other one becomes suspended with the duplicate's reason.
        /// SQL in the migration's transaction, never an update through the context (no audit row); FORCE is lifted on the table and put
        /// back as it was, so it covers every agency; a second run finds no duplicate and changes nothing. A test runs this constant.
        /// </summary>
        public const string DuplicateCardsStep = """
            DO $$
            DECLARE
                force_cards boolean;
            BEGIN
                SELECT relforcerowsecurity INTO force_cards FROM pg_class WHERE oid = '"InsuranceCards"'::regclass;
                IF force_cards THEN EXECUTE 'ALTER TABLE "InsuranceCards" NO FORCE ROW LEVEL SECURITY'; END IF;
                UPDATE "InsuranceCards" c
                SET "Status" = 2,
                    "SuspensionReason" = 'بطاقة نشطة مكررة — أُوقفت عند فرض بطاقة نشطة واحدة لكل مزوّد',
                    "UpdatedAt" = now()
                FROM (
                    SELECT "Id", row_number() OVER (
                        PARTITION BY "TenantId", "EmployeeId", lower(btrim(coalesce("Provider", '')))
                        ORDER BY "IssueDate" DESC, "Id" DESC) AS rn
                    FROM "InsuranceCards"
                    WHERE "Status" = 1 AND NOT "IsCancelled"
                ) d
                WHERE c."Id" = d."Id" AND d.rn > 1;
                IF force_cards THEN EXECUTE 'ALTER TABLE "InsuranceCards" FORCE ROW LEVEL SECURITY'; END IF;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                table: "WorkplaceAccidents",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAt",
                table: "WorkplaceAccidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCancelled",
                table: "WorkplaceAccidents",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "WorkplaceAccidents",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                table: "PeriodicMedicalChecks",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAt",
                table: "PeriodicMedicalChecks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCancelled",
                table: "PeriodicMedicalChecks",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "PeriodicMedicalChecks",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                table: "InsuranceContracts",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAt",
                table: "InsuranceContracts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCancelled",
                table: "InsuranceContracts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "InsuranceContracts",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<string>(
                name: "SuspensionReason",
                table: "InsuranceCards",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "InsuranceCards",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<string>(
                name: "ProviderKey",
                table: "InsuranceCards",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                computedColumnSql: "lower(btrim(coalesce(\"Provider\", '')))",
                stored: true);

            migrationBuilder.Sql(DuplicateCardsStep);

            migrationBuilder.CreateIndex(
                name: "UX_InsuranceCards_OneActivePerProvider",
                table: "InsuranceCards",
                columns: new[] { "TenantId", "EmployeeId", "ProviderKey" },
                unique: true,
                filter: "\"Status\" = 1 AND NOT \"IsCancelled\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_InsuranceCards_OneActivePerProvider",
                table: "InsuranceCards");

            migrationBuilder.DropColumn(
                name: "ProviderKey",
                table: "InsuranceCards");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                table: "WorkplaceAccidents");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                table: "WorkplaceAccidents");

            migrationBuilder.DropColumn(
                name: "IsCancelled",
                table: "WorkplaceAccidents");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "WorkplaceAccidents");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                table: "PeriodicMedicalChecks");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                table: "PeriodicMedicalChecks");

            migrationBuilder.DropColumn(
                name: "IsCancelled",
                table: "PeriodicMedicalChecks");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "PeriodicMedicalChecks");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                table: "InsuranceContracts");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                table: "InsuranceContracts");

            migrationBuilder.DropColumn(
                name: "IsCancelled",
                table: "InsuranceContracts");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "InsuranceContracts");

            migrationBuilder.DropColumn(
                name: "SuspensionReason",
                table: "InsuranceCards");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "InsuranceCards");
        }
    }
}
