using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Contracts.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-71 (§1, P-4): the leave balances' ledger (<c>LeaveBalanceEntries</c>, a tenant table under forced row security) and the date a
    /// balance's entitlement counts from. Data: every balance that exists gets an <c>Opening</c> line for its entitlement and, when it has
    /// used days, one <c>Debit</c> line for them, both with the source <c>LVA071-migration</c> — after it every balance equals its lines.
    /// The insert runs as the migrator, which an INSERT under forced row security would refuse (no agency in its session, PLAN-43): FORCE
    /// is lifted on the two tables inside the migration's transaction and put back exactly as it was. A second run adds nothing (the
    /// ledger's unique index).
    /// </summary>
    public partial class LVA071_BalanceLedger : Migration
    {
        public const string SourceRef = "LVA071-migration";

        public const string OpeningNote = "PLAN-71: الرصيد كما كان قبل السجل";

        public const string Backfill = """
            DO $$
            DECLARE
                force_balances boolean;
                force_entries boolean;
            BEGIN
                SELECT relforcerowsecurity INTO force_balances FROM pg_class WHERE oid = '"LeaveBalances"'::regclass;
                SELECT relforcerowsecurity INTO force_entries FROM pg_class WHERE oid = '"LeaveBalanceEntries"'::regclass;
                IF force_balances THEN EXECUTE 'ALTER TABLE "LeaveBalances" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_entries THEN EXECUTE 'ALTER TABLE "LeaveBalanceEntries" NO FORCE ROW LEVEL SECURITY'; END IF;

                -- The entitlement each balance holds, as its opening line.
                INSERT INTO "LeaveBalanceEntries"
                    ("Id", "LeaveBalanceId", "Kind", "Side", "Days", "Source", "SourceRef", "ActorId", "Note", "TenantId", "CreatedAt", "UpdatedAt")
                SELECT gen_random_uuid(), b."Id", 'Opening', 'Entitlement', b."TotalEntitlement", 'Migration', 'LVA071-migration', NULL,
                       'PLAN-71: الرصيد كما كان قبل السجل', b."TenantId", now(), now()
                FROM "LeaveBalances" b
                ON CONFLICT ("LeaveBalanceId", "Kind", "Side", "SourceRef") DO NOTHING;

                -- The used days each balance holds (debited before the ledger, by approvals or by the seed), as one debit line.
                INSERT INTO "LeaveBalanceEntries"
                    ("Id", "LeaveBalanceId", "Kind", "Side", "Days", "Source", "SourceRef", "ActorId", "Note", "TenantId", "CreatedAt", "UpdatedAt")
                SELECT gen_random_uuid(), b."Id", 'Debit', 'Used', b."Used", 'Migration', 'LVA071-migration', NULL,
                       'PLAN-71: الرصيد كما كان قبل السجل', b."TenantId", now(), now()
                FROM "LeaveBalances" b
                WHERE b."Used" <> 0
                ON CONFLICT ("LeaveBalanceId", "Kind", "Side", "SourceRef") DO NOTHING;

                IF force_balances THEN EXECUTE 'ALTER TABLE "LeaveBalances" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_entries THEN EXECUTE 'ALTER TABLE "LeaveBalanceEntries" FORCE ROW LEVEL SECURITY'; END IF;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "EntitlementFrom",
                table: "LeaveBalances",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LeaveBalanceEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LeaveBalanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Side = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Days = table.Column<int>(type: "integer", nullable: false),
                    Source = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    SourceRef = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveBalanceEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LeaveBalanceEntries_LeaveBalances_LeaveBalanceId",
                        column: x => x.LeaveBalanceId,
                        principalTable: "LeaveBalances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveBalanceEntries_Balance_Kind_Side_Source",
                table: "LeaveBalanceEntries",
                columns: new[] { "LeaveBalanceId", "Kind", "Side", "SourceRef" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeaveBalanceEntries_TenantId_Source_SourceRef",
                table: "LeaveBalanceEntries",
                columns: new[] { "TenantId", "Source", "SourceRef" });

            // A tenant table like every other: ENABLE and FORCE with the standard policy (TEN-002C).
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "LeaveBalanceEntries");
            migrationBuilder.Sql(Backfill);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LeaveBalanceEntries");

            migrationBuilder.DropColumn(
                name: "EntitlementFrom",
                table: "LeaveBalances");
        }
    }
}
