using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Contracts.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-63 (P-5, P-6): the saga's mode (<c>IsCompensating</c>), whether this release started it (<c>CompensatesByMarker</c>, false for
    /// every older row) and its decision's number; the record's <c>CompensatesByMarker</c> and the person who cancelled its execution;
    /// <c>Compensating</c> in the open records' unique index. Data: a saga already compensating keeps compensating; PLAN-62's records left
    /// waiting for an intervention after their saga's cancel, and a transaction still executing whose record and saga are cancelled, are
    /// closed «PLAN-63: إلغاء سابق اكتمل تعويضه». An UPDATE by the migrator matches no row under forced row security (PLAN-43): FORCE is
    /// lifted on each table the statements read or write, inside the migration's transaction, and put back exactly as it was.
    /// </summary>
    public partial class SEP063_SeparationSagaCompensation : Migration
    {
        public const string ClosedLeftoverReason = "PLAN-63: إلغاء سابق اكتمل تعويضه";

        public const string Backfill = """
            DO $$
            DECLARE
                force_records boolean;
                force_sagas boolean;
                force_transactions boolean;
                force_history boolean;
            BEGIN
                SELECT relforcerowsecurity INTO force_records FROM pg_class WHERE oid = '"SeparationRecords"'::regclass;
                SELECT relforcerowsecurity INTO force_sagas FROM pg_class WHERE oid = '"SeparationSagaStates"'::regclass;
                SELECT relforcerowsecurity INTO force_transactions FROM pg_class WHERE oid = '"ServiceTransactions"'::regclass;
                SELECT relforcerowsecurity INTO force_history FROM pg_class WHERE oid = '"ServiceTransactionStateHistories"'::regclass;
                IF force_records THEN EXECUTE 'ALTER TABLE "SeparationRecords" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_sagas THEN EXECUTE 'ALTER TABLE "SeparationSagaStates" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_transactions THEN EXECUTE 'ALTER TABLE "ServiceTransactions" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_history THEN EXECUTE 'ALTER TABLE "ServiceTransactionStateHistories" NO FORCE ROW LEVEL SECURITY'; END IF;

                -- A saga already compensating keeps compensating (its resume compensates, never executes).
                UPDATE "SeparationSagaStates" SET "IsCompensating" = true WHERE "CurrentState" = 'Compensating';

                -- PLAN-62's D16 leftovers: a record still waiting for an intervention whose saga ended Cancelled.
                CREATE TEMP TABLE sep063_closed ON COMMIT DROP AS
                SELECT r."Id" AS record_id
                FROM "SeparationRecords" r
                WHERE r."Status" = 'AwaitingIntervention'
                  AND EXISTS (SELECT 1 FROM "SeparationSagaStates" s
                              WHERE s."SeparationRecordId" = r."Id" AND s."CurrentState" = 'Cancelled');
                UPDATE "SeparationRecords"
                SET "Status" = 'Cancelled',
                    "IsCancelled" = true,
                    "CancelledAt" = COALESCE("CancelledAt", now()),
                    "CancellationReason" = COALESCE("CancellationReason", 'PLAN-63: إلغاء سابق اكتمل تعويضه'),
                    "UpdatedAt" = now()
                WHERE "Id" IN (SELECT record_id FROM sep063_closed);

                -- A transaction still Executing whose record and saga are Cancelled (those just closed included): Cancelled, with its
                -- history row.
                CREATE TEMP TABLE sep063_transactions ON COMMIT DROP AS
                SELECT t."Id" AS transaction_id, t."TenantId" AS tenant_id
                FROM "ServiceTransactions" t
                JOIN "SeparationRecords" r ON r."Id" = t."SeparationRecordId"
                WHERE t."State" = 'Executing'
                  AND r."Status" = 'Cancelled'
                  AND EXISTS (SELECT 1 FROM "SeparationSagaStates" s
                              WHERE s."SeparationRecordId" = r."Id" AND s."CurrentState" = 'Cancelled');
                INSERT INTO "ServiceTransactionStateHistories"
                    ("Id", "TransactionId", "FromState", "ToState", "Reason", "ChangedBy", "TenantId", "CreatedAt", "UpdatedAt")
                SELECT gen_random_uuid(), x.transaction_id, 'Executing', 'Cancelled', 'PLAN-63: إلغاء سابق اكتمل تعويضه', NULL, x.tenant_id,
                       now(), now()
                FROM sep063_transactions x;
                UPDATE "ServiceTransactions"
                SET "State" = 'Cancelled', "UpdatedAt" = now()
                WHERE "Id" IN (SELECT transaction_id FROM sep063_transactions);

                IF force_records THEN EXECUTE 'ALTER TABLE "SeparationRecords" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_sagas THEN EXECUTE 'ALTER TABLE "SeparationSagaStates" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_transactions THEN EXECUTE 'ALTER TABLE "ServiceTransactions" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_history THEN EXECUTE 'ALTER TABLE "ServiceTransactionStateHistories" FORCE ROW LEVEL SECURITY'; END IF;
            END $$;
            """;
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SeparationRecords_Tenant_Employee_Open",
                table: "SeparationRecords");

            migrationBuilder.AddColumn<bool>(
                name: "CompensatesByMarker",
                table: "SeparationSagaStates",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "DecisionNumber",
                table: "SeparationSagaStates",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCompensating",
                table: "SeparationSagaStates",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "CompensatesByMarker",
                table: "SeparationRecords",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompensationRequestedAt",
                table: "SeparationRecords",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompensationRequestedBy",
                table: "SeparationRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeparationRecords_Tenant_Employee_Open",
                table: "SeparationRecords",
                columns: new[] { "TenantId", "EmployeeId" },
                unique: true,
                filter: "\"Status\" IN ('Draft', 'PendingApproval', 'Approved', 'Executing', 'AwaitingIntervention', 'Compensating')");

            migrationBuilder.Sql(Backfill);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SeparationRecords_Tenant_Employee_Open",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "CompensatesByMarker",
                table: "SeparationSagaStates");

            migrationBuilder.DropColumn(
                name: "DecisionNumber",
                table: "SeparationSagaStates");

            migrationBuilder.DropColumn(
                name: "IsCompensating",
                table: "SeparationSagaStates");

            migrationBuilder.DropColumn(
                name: "CompensatesByMarker",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "CompensationRequestedAt",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "CompensationRequestedBy",
                table: "SeparationRecords");

            migrationBuilder.CreateIndex(
                name: "IX_SeparationRecords_Tenant_Employee_Open",
                table: "SeparationRecords",
                columns: new[] { "TenantId", "EmployeeId" },
                unique: true,
                filter: "\"Status\" IN ('Draft', 'PendingApproval', 'Approved', 'Executing', 'AwaitingIntervention')");
        }
    }
}
