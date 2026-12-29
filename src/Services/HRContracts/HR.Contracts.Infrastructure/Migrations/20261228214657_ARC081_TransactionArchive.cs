using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Contracts.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-81 (P-8): when a transaction's work ended, and the archive's reference and time — the answer that archives it.
    /// </summary>
    public partial class ARC081_TransactionArchive : Migration
    {
        /// <summary>
        /// The three columns filled from what is known. <c>CompletedAt</c>: the history's first row that reached «مكتمل», else the first that left
        /// it; a hire's is its ended saga's time — a hire whose saga has not ended gets none, for it is still running, and an archived one with no
        /// saga the time it left «مكتمل». The reference and its time: from the row the archive's answer wrote on a leave or an advance
        /// (<c>Archived: {reference}</c>, by no person). No state is moved. A second run changes nothing. FORCE is lifted on the three tables and
        /// put back as it was, so it covers every agency. It reports numbers only. A test runs this constant.
        /// </summary>
        public const string DataStep = """
            DO $$
            DECLARE
                force_transactions boolean;
                force_histories boolean;
                force_sagas boolean;
                completed integer;
                hires integer;
                archived_hires integer;
                answered integer;
            BEGIN
                SELECT relforcerowsecurity INTO force_transactions FROM pg_class WHERE oid = '"ServiceTransactions"'::regclass;
                SELECT relforcerowsecurity INTO force_histories FROM pg_class WHERE oid = '"ServiceTransactionStateHistories"'::regclass;
                SELECT relforcerowsecurity INTO force_sagas FROM pg_class WHERE oid = '"HireCaseSagaStates"'::regclass;
                IF force_transactions THEN EXECUTE 'ALTER TABLE "ServiceTransactions" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_histories THEN EXECUTE 'ALTER TABLE "ServiceTransactionStateHistories" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_sagas THEN EXECUTE 'ALTER TABLE "HireCaseSagaStates" NO FORCE ROW LEVEL SECURITY'; END IF;

                UPDATE "ServiceTransactions" t SET "CompletedAt" = h.at
                FROM (SELECT "TransactionId", coalesce(min("CreatedAt") FILTER (WHERE "ToState" = 'Completed' AND "FromState" <> 'Completed'),
                                                       min("CreatedAt") FILTER (WHERE "FromState" = 'Completed' AND "ToState" <> 'Completed')) AS at
                      FROM "ServiceTransactionStateHistories" GROUP BY "TransactionId") h
                WHERE h."TransactionId" = t."Id" AND h.at IS NOT NULL AND t."CompletedAt" IS NULL
                  AND t."TransactionType" <> 'Appointment' AND t."State" IN ('Completed', 'Archived');
                GET DIAGNOSTICS completed = ROW_COUNT;

                UPDATE "ServiceTransactions" t SET "CompletedAt" = s.at
                FROM (SELECT "ServiceTransactionId", min("UpdatedAt") AS at FROM "HireCaseSagaStates"
                      WHERE "CurrentState" = 'Completed' GROUP BY "ServiceTransactionId") s
                WHERE s."ServiceTransactionId" = t."Id" AND t."CompletedAt" IS NULL
                  AND t."TransactionType" = 'Appointment' AND t."State" IN ('Completed', 'Archived');
                GET DIAGNOSTICS hires = ROW_COUNT;

                UPDATE "ServiceTransactions" t SET "CompletedAt" = h.at
                FROM (SELECT "TransactionId", min("CreatedAt") AS at FROM "ServiceTransactionStateHistories"
                      WHERE "FromState" = 'Completed' AND "ToState" = 'Archived' GROUP BY "TransactionId") h
                WHERE h."TransactionId" = t."Id" AND t."CompletedAt" IS NULL
                  AND t."TransactionType" = 'Appointment' AND t."State" = 'Archived';
                GET DIAGNOSTICS archived_hires = ROW_COUNT;

                UPDATE "ServiceTransactions" t SET "ArchiveReference" = a.reference, "ArchivedAt" = a.at
                FROM (SELECT DISTINCT ON ("TransactionId") "TransactionId", "CreatedAt" AS at, left(btrim(substr("Reason", length('Archived: ') + 1)), 100) AS reference
                      FROM "ServiceTransactionStateHistories"
                      WHERE "ToState" = 'Archived' AND "ChangedBy" IS NULL AND "Reason" LIKE 'Archived: _%'
                      ORDER BY "TransactionId", "CreatedAt") a
                WHERE a."TransactionId" = t."Id" AND a.reference <> '' AND t."ArchiveReference" IS NULL
                  AND t."TransactionType" = 'LeaveAdvance' AND t."State" = 'Archived';
                GET DIAGNOSTICS answered = ROW_COUNT;

                IF force_transactions THEN EXECUTE 'ALTER TABLE "ServiceTransactions" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_histories THEN EXECUTE 'ALTER TABLE "ServiceTransactionStateHistories" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_sagas THEN EXECUTE 'ALTER TABLE "HireCaseSagaStates" FORCE ROW LEVEL SECURITY'; END IF;
                RAISE NOTICE 'ARC081_TransactionArchive: % completions, % hires by their saga, % archived hires, % archive answers', completed, hires, archived_hires, answered;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ArchiveReference",
                table: "ServiceTransactions",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "ServiceTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAt",
                table: "ServiceTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql(DataStep);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ArchiveReference",
                table: "ServiceTransactions");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "ServiceTransactions");

            migrationBuilder.DropColumn(
                name: "CompletedAt",
                table: "ServiceTransactions");
        }
    }
}
