using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HRManagement.Gateway.Data.Migrations;

/// <summary>
/// PLAN-68 (§3, D-68-3): the old audit rows lose the token of a File.Storage link (<c>/api/files/links/&lt;token&gt;</c>) they stored
/// in their path, as the gateway now writes new rows: the segment after the prefix becomes <c>[redacted]</c>, in
/// <c>gateway_audit_entries."Path"</c> and <c>security_audit_events."Resource"</c>. Once and idempotent: a second run finds nothing to
/// change. The path is part of each row's hash (OBS-003), so the chain is sealed again from the first changed row on, with the
/// payload of <c>AuditHashChain.ComputeEventHash</c> over what the table holds (the time to the microsecond). Both tables are under
/// forced row security on a bootstrapped stack (TEN-002C), where the migrator owns them and would see no row (PLAN-43): FORCE is
/// lifted for these statements only and put back as it was. One-way: a token is not put back.
/// </summary>
[DbContext(typeof(GatewayAuditDbContext))]
[Migration("20261208130000_PLAN68_RedactLinkTokensInAuditPaths")]
public partial class PLAN68_RedactLinkTokensInAuditPaths : Migration
{
    /// <summary>The prefix of PLAN-68 (D-68-3), as a PostgreSQL pattern: the prefix (an encoded slash taken for a slash), then the secret segment.</summary>
    public const string Pattern = "((/|%2[fF])api(/|%2[fF])files(/|%2[fF])links(/|%2[fF]))[^/?#[:space:]]+";

    public const string Sql = $$"""
        DO $plan68$
        DECLARE
            force_entries boolean;
            force_events boolean;
            scrubbed integer := 0;
            resealed integer := 0;
            events integer := 0;
            chain record;
            r record;
            prev text;
            payload text;
            hash text;
        BEGIN
            SELECT relforcerowsecurity INTO force_entries FROM pg_class WHERE oid = 'gateway_audit_entries'::regclass;
            SELECT relforcerowsecurity INTO force_events FROM pg_class WHERE oid = 'security_audit_events'::regclass;
            IF force_entries THEN EXECUTE 'ALTER TABLE gateway_audit_entries NO FORCE ROW LEVEL SECURITY'; END IF;
            IF force_events THEN EXECUTE 'ALTER TABLE security_audit_events NO FORCE ROW LEVEL SECURITY'; END IF;

            -- The chains to seal again, each from its first changed sealed row (read before the paths change).
            CREATE TEMP TABLE plan68_chains ON COMMIT DROP AS
                SELECT coalesce("ChainKey", 'default') AS chain_key, min("Id") AS first_id
                FROM gateway_audit_entries
                WHERE "Path" ~* '{{Pattern}}'
                  AND regexp_replace("Path", '{{Pattern}}', '\1[redacted]', 'gi') <> "Path"
                  AND "EventHash" IS NOT NULL AND "EventHash" <> ''
                GROUP BY 1;

            UPDATE gateway_audit_entries
               SET "Path" = regexp_replace("Path", '{{Pattern}}', '\1[redacted]', 'gi')
             WHERE "Path" ~* '{{Pattern}}'
               AND regexp_replace("Path", '{{Pattern}}', '\1[redacted]', 'gi') <> "Path";
            GET DIAGNOSTICS scrubbed = ROW_COUNT;

            FOR chain IN SELECT chain_key, first_id FROM plan68_chains LOOP
                SELECT "PrevHash" INTO prev FROM gateway_audit_entries WHERE "Id" = chain.first_id;
                FOR r IN
                    SELECT * FROM gateway_audit_entries
                    WHERE coalesce("ChainKey", 'default') = chain.chain_key AND "Id" >= chain.first_id
                      AND "EventHash" IS NOT NULL AND "EventHash" <> ''
                    ORDER BY "Id"
                LOOP
                    payload := concat_ws('|',
                        coalesce(r."ChainKey", 'default'),
                        prev,
                        r."SequenceNumber"::text,
                        to_char(r."OccurredAtUtc" AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US') || '0Z',
                        coalesce(r."CorrelationId", ''),
                        coalesce(r."UserSub", ''),
                        coalesce(r."Method", ''),
                        coalesce(r."Path", ''),
                        coalesce(r."QueryString", ''),
                        r."StatusCode"::text,
                        r."ElapsedMs"::text,
                        coalesce(r."Decision", ''),
                        coalesce(r."ClientIp", ''),
                        coalesce(r."TenantId"::text, ''),
                        coalesce(r."ScopeOrgUnitId"::text, ''),
                        coalesce(r."Reason", ''),
                        coalesce(r."ResourceType", ''),
                        coalesce(r."ResourceId", ''));
                    hash := encode(sha256(convert_to(payload, 'UTF8')), 'hex');
                    UPDATE gateway_audit_entries SET "PrevHash" = prev, "EventHash" = hash WHERE "Id" = r."Id";
                    prev := hash;
                    resealed := resealed + 1;
                END LOOP;
            END LOOP;

            UPDATE security_audit_events
               SET "Resource" = regexp_replace("Resource", '{{Pattern}}', '\1[redacted]', 'gi')
             WHERE "Resource" ~* '{{Pattern}}'
               AND regexp_replace("Resource", '{{Pattern}}', '\1[redacted]', 'gi') <> "Resource";
            GET DIAGNOSTICS events = ROW_COUNT;

            IF force_entries THEN EXECUTE 'ALTER TABLE gateway_audit_entries FORCE ROW LEVEL SECURITY'; END IF;
            IF force_events THEN EXECUTE 'ALTER TABLE security_audit_events FORCE ROW LEVEL SECURITY'; END IF;
            RAISE NOTICE 'PLAN-68: % audit row(s) scrubbed, % sealed again, % security event(s) scrubbed', scrubbed, resealed, events;
        END
        $plan68$;
        """;

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        if (migrationBuilder.ActiveProvider != "Npgsql.EntityFrameworkCore.PostgreSQL")
            return;
        migrationBuilder.Sql(Sql);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // One-way: a token is never written back.
    }
}
