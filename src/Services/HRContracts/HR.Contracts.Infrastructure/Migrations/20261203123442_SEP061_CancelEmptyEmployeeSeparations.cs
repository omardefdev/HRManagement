using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Contracts.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SEP061_CancelEmptyEmployeeSeparations : Migration
    {
        public const string CancellationReason = "PLAN-61: حكم بلا موظف";

        /// <summary>
        /// PLAN-61 (§4, P-5, G-ER-03): a separation record with no employee (a case's close published a judgment with an empty employee) can
        /// never be acted on. Every such record not cancelled is cancelled with its reason, and its linked transaction (PLAN-60's link) too,
        /// with a history row. PLAN-60's backfill already cancelled the drafts, and its factory refuses new ones, so this is a safety net that
        /// matches nothing on a healthy database. An UPDATE by the migrator matches no row under forced row security (PLAN-43): FORCE is lifted
        /// on each table the statements read or write, inside the migration's transaction, and put back exactly as it was.
        /// </summary>
        public const string Cleanup = """
            DO $$
            DECLARE
                force_records boolean;
                force_transactions boolean;
                force_history boolean;
            BEGIN
                SELECT relforcerowsecurity INTO force_records FROM pg_class WHERE oid = '"SeparationRecords"'::regclass;
                SELECT relforcerowsecurity INTO force_transactions FROM pg_class WHERE oid = '"ServiceTransactions"'::regclass;
                SELECT relforcerowsecurity INTO force_history FROM pg_class WHERE oid = '"ServiceTransactionStateHistories"'::regclass;
                IF force_records THEN EXECUTE 'ALTER TABLE "SeparationRecords" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_transactions THEN EXECUTE 'ALTER TABLE "ServiceTransactions" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_history THEN EXECUTE 'ALTER TABLE "ServiceTransactionStateHistories" NO FORCE ROW LEVEL SECURITY'; END IF;

                -- The linked transactions first, while their records are still the ones to cancel: each gets its history row.
                INSERT INTO "ServiceTransactionStateHistories"
                    ("Id", "TenantId", "CreatedAt", "UpdatedAt", "TransactionId", "FromState", "ToState", "ChangedBy", "Reason")
                SELECT md5(t."Id"::text || ':sep061-cancel')::uuid, t."TenantId", now(), now(), t."Id", t."State", 'Cancelled', NULL,
                       'PLAN-61: حكم بلا موظف'
                FROM "ServiceTransactions" t
                JOIN "SeparationRecords" r ON r."Id" = t."SeparationRecordId"
                WHERE r."EmployeeId" = '00000000-0000-0000-0000-000000000000'
                  AND r."Status" <> 'Cancelled'
                  AND t."State" NOT IN ('Cancelled', 'Completed', 'Archived');
                UPDATE "ServiceTransactions" t
                SET "State" = 'Cancelled', "UpdatedAt" = now()
                FROM "SeparationRecords" r
                WHERE r."Id" = t."SeparationRecordId"
                  AND r."EmployeeId" = '00000000-0000-0000-0000-000000000000'
                  AND r."Status" <> 'Cancelled'
                  AND t."State" NOT IN ('Cancelled', 'Completed', 'Archived');

                UPDATE "SeparationRecords"
                SET "Status" = 'Cancelled', "IsLegacyDraft" = false, "IsCancelled" = true,
                    "CancelledAt" = COALESCE("CancelledAt", now()), "CancellationReason" = 'PLAN-61: حكم بلا موظف', "UpdatedAt" = now()
                WHERE "EmployeeId" = '00000000-0000-0000-0000-000000000000' AND "Status" <> 'Cancelled';

                IF force_records THEN EXECUTE 'ALTER TABLE "SeparationRecords" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_transactions THEN EXECUTE 'ALTER TABLE "ServiceTransactions" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_history THEN EXECUTE 'ALTER TABLE "ServiceTransactionStateHistories" FORCE ROW LEVEL SECURITY'; END IF;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Cleanup);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A cancellation is not undone: the records stay cancelled, with their reason, as history.
        }
    }
}
