using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HRManagement.Gateway.Data.Migrations
{
    /// <inheritdoc />
    public partial class OPS069_GatewayAuditAgencies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "WithoutAgency",
                table: "security_audit_events",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "WithoutAgency",
                table: "gateway_audit_entries",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "LastEventHash",
                table: "gateway_audit_chain_state",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "KnownTenants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    Source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    FirstSeenAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KnownTenants", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_KnownTenants_IsActive",
                table: "KnownTenants",
                column: "IsActive");
            // PLAN-69 (P-5): the chain's head moves into its state (a global table), and the agencies the audit already holds rows of
            // join the registry its readers loop over. Both read the audit tables, which are under forced row-level security: as the
            // table owner without FORCE (PLAN-43's rule), inside this migration's transaction only, the previous state restored.
            migrationBuilder.Sql(
                """
                DO $$
                DECLARE
                    entries_forced boolean;
                    events_forced boolean;
                BEGIN
                    SELECT c.relforcerowsecurity INTO entries_forced FROM pg_class c WHERE c.oid = 'public.gateway_audit_entries'::regclass;
                    SELECT c.relforcerowsecurity INTO events_forced FROM pg_class c WHERE c.oid = 'public.security_audit_events'::regclass;
                    IF entries_forced THEN EXECUTE 'ALTER TABLE gateway_audit_entries NO FORCE ROW LEVEL SECURITY'; END IF;
                    IF events_forced THEN EXECUTE 'ALTER TABLE security_audit_events NO FORCE ROW LEVEL SECURITY'; END IF;

                    UPDATE gateway_audit_chain_state s
                    SET "LastEventHash" = (
                        SELECT e."EventHash" FROM gateway_audit_entries e
                        WHERE e."ChainKey" = s."ChainKey" AND e."EventHash" <> ''
                        ORDER BY e."SequenceNumber" DESC
                        LIMIT 1)
                    WHERE s."LastEventHash" IS NULL;

                    INSERT INTO "KnownTenants" ("Id", "IsActive", "Source", "FirstSeenAtUtc", "UpdatedAtUtc")
                    SELECT DISTINCT e."TenantId", TRUE, 'audit-log', now(), now()
                    FROM gateway_audit_entries e
                    WHERE e."TenantId" IS NOT NULL AND e."TenantId" <> '00000000-0000-0000-0000-000000000000'
                    ON CONFLICT ("Id") DO NOTHING;
                    INSERT INTO "KnownTenants" ("Id", "IsActive", "Source", "FirstSeenAtUtc", "UpdatedAtUtc")
                    SELECT DISTINCT e."TenantId", TRUE, 'audit-log', now(), now()
                    FROM security_audit_events e
                    WHERE e."TenantId" IS NOT NULL AND e."TenantId" <> '00000000-0000-0000-0000-000000000000'
                    ON CONFLICT ("Id") DO NOTHING;

                    IF entries_forced THEN EXECUTE 'ALTER TABLE gateway_audit_entries FORCE ROW LEVEL SECURITY'; END IF;
                    IF events_forced THEN EXECUTE 'ALTER TABLE security_audit_events FORCE ROW LEVEL SECURITY'; END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KnownTenants");

            migrationBuilder.DropColumn(
                name: "WithoutAgency",
                table: "security_audit_events");

            migrationBuilder.DropColumn(
                name: "WithoutAgency",
                table: "gateway_audit_entries");

            migrationBuilder.DropColumn(
                name: "LastEventHash",
                table: "gateway_audit_chain_state");
        }
    }
}
