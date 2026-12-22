using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IDCard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class IDA077_CardUniqueness : Migration
    {
        /// <summary>
        /// PLAN-77 (P-5, G-IDA-11): before the two unique indexes, by a rule and not case by case. An employee with more than one active card
        /// in an agency keeps the newest — by the issue's time, then by id — and the others are revoked now with their reason; a card with no
        /// expiry gets one — its issue's day in Damascus plus its design's validity in days, or 60 months (D-77-3) for a design that sets none.
        /// A serial that repeats in an agency is not repaired: the serial's index then fails the migration. An UPDATE by the migrator matches
        /// no row under forced row security: FORCE is lifted on the two tables the statements read or write, inside the migration's
        /// transaction, and put back exactly as it was. A second run changes nothing. A test runs this constant on planted rows.
        /// </summary>
        public const string DataStep = """
            DO $$
            DECLARE
                force_cards boolean;
                force_designs boolean;
            BEGIN
                SELECT relforcerowsecurity INTO force_cards FROM pg_class WHERE oid = '"IssuedCards"'::regclass;
                SELECT relforcerowsecurity INTO force_designs FROM pg_class WHERE oid = '"CardDesigns"'::regclass;
                IF force_cards THEN EXECUTE 'ALTER TABLE "IssuedCards" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_designs THEN EXECUTE 'ALTER TABLE "CardDesigns" NO FORCE ROW LEVEL SECURITY'; END IF;

                WITH ranked AS (
                    SELECT "Id",
                           row_number() OVER (PARTITION BY "TenantId", "EmployeeId" ORDER BY "IssuedAt" DESC, "Id" DESC) AS rank_in_employee
                    FROM "IssuedCards"
                    WHERE "Status" = 0)
                UPDATE "IssuedCards" c
                SET "Status" = 3,
                    "RevokedAt" = now(),
                    "RevocationReasonCode" = 'duplicate-active',
                    "RevocationReason" = 'بطاقة نشطة مكررة — أُبطلت عند فرض بطاقة نشطة واحدة',
                    "UpdatedAt" = now()
                FROM ranked r
                WHERE c."Id" = r."Id" AND r.rank_in_employee > 1;

                UPDATE "IssuedCards" c
                SET "ExpiresAt" = CASE
                        WHEN d."ValidityDays" > 0 THEN (c."IssuedAt" AT TIME ZONE 'Asia/Damascus')::date + d."ValidityDays"
                        ELSE ((c."IssuedAt" AT TIME ZONE 'Asia/Damascus')::date + interval '60 months')::date
                    END,
                    "UpdatedAt" = now()
                FROM "CardDesigns" d
                WHERE d."Id" = c."CardDesignId" AND c."ExpiresAt" IS NULL;

                IF force_cards THEN EXECUTE 'ALTER TABLE "IssuedCards" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_designs THEN EXECUTE 'ALTER TABLE "CardDesigns" FORCE ROW LEVEL SECURITY'; END IF;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LostAt",
                table: "IssuedCards",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LostReason",
                table: "IssuedCards",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LostReportedBy",
                table: "IssuedCards",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RevocationReason",
                table: "IssuedCards",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RevocationReasonCode",
                table: "IssuedCards",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RevokedBy",
                table: "IssuedCards",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UrgentReportReason",
                table: "IssuedCards",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UrgentReportedAt",
                table: "IssuedCards",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UrgentReportedBy",
                table: "IssuedCards",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "IssuedCards",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<Guid>(
                name: "DeliveredBy",
                table: "CardDeliveryRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProxyAuthority",
                table: "CardDeliveryRecords",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProxyName",
                table: "CardDeliveryRecords",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ReceivedByProxy",
                table: "CardDeliveryRecords",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // The data step runs after its columns exist and before the indexes it makes possible.
            migrationBuilder.Sql(DataStep);

            migrationBuilder.CreateIndex(
                name: "UX_IssuedCards_OneActivePerEmployee",
                table: "IssuedCards",
                columns: new[] { "TenantId", "EmployeeId" },
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "UX_IssuedCards_Serial",
                table: "IssuedCards",
                columns: new[] { "TenantId", "SerialNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The cards the data step revoked stay revoked, and the expiries it gave stay: a revocation is not undone (P-12's rollback note).
            migrationBuilder.DropIndex(
                name: "UX_IssuedCards_OneActivePerEmployee",
                table: "IssuedCards");

            migrationBuilder.DropIndex(
                name: "UX_IssuedCards_Serial",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "LostAt",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "LostReason",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "LostReportedBy",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "RevocationReason",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "RevocationReasonCode",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "RevokedBy",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "UrgentReportReason",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "UrgentReportedAt",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "UrgentReportedBy",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "DeliveredBy",
                table: "CardDeliveryRecords");

            migrationBuilder.DropColumn(
                name: "ProxyAuthority",
                table: "CardDeliveryRecords");

            migrationBuilder.DropColumn(
                name: "ProxyName",
                table: "CardDeliveryRecords");

            migrationBuilder.DropColumn(
                name: "ReceivedByProxy",
                table: "CardDeliveryRecords");
        }
    }
}
