using System.Globalization;
using System.Text;

namespace Payroll.Infrastructure.Migrations;

/// <summary>One interim end-of-service rule as the migration writes it (frozen here, so a later change of code never changes what this
/// migration did): its payroll regime's versions, its key and its values.</summary>
public sealed record Sep064InterimRule(
    string PayrollRegimeCode,
    string ServiceRegime,
    string SeparationType,
    bool Tiered,
    string TiersJson,
    bool Estate,
    string Article,
    string ExceptionId,
    int SortOrder);

/// <summary>
/// PLAN-64 (P-5, P-7, P-9): the data step of <c>SEP064_SettlementGovernance</c>, in one statement block run inside the migration's
/// transaction. An UPDATE or a read by the migrator matches no row under forced row security (PLAN-43): FORCE is lifted on each table the
/// statements read or write, and put back exactly as it was.
/// <list type="bullet">
/// <item>Every existing legacy (fingerprint v1) version of <c>LAW_50_2004</c> and <c>LAW_53_2021</c>, per tenant, gains the packs' interim
/// end-of-service rules (its fingerprint hashes no rules, so it does not change). A v2 version is never changed.</item>
/// <item>Every existing settlement (none has an inputs' snapshot: typed, or seeded) is marked legacy: read-only from this release.</item>
/// <item>An unapplied <c>AdvanceFinalRecovery</c> a settlement of the same separation covers (PLAN-63's <c>SourceReference</c>), or, for an
/// older one with no such reference, the one settlement of its employee, is marked settled by it; the rest are left for a person to review
/// (<c>scripts/sep064-legacy-settlements-report.ps1</c>).</item>
/// </list>
/// </summary>
public static class Sep064SettlementGovernanceData
{
    public const string LegalSourceId = "LD-EOS-FORMULA";
    public const int LeaveDailyDivisor = 30;
    public const string Law50Exception = "EX-STR2-LAW50-UNCERTIFIED";
    public const string Law53Exception = "EX-STR2-LAW53-UNCERTIFIED";
    private const string Pension = "D-SEP-2 (2026-10-31): نظام يستحق معاشاً — بلا مكافأة؛ راتب الأيام الأخيرة وبدل الإجازات";
    private const string TieredArticle = "D-PAY-7 (2026-10-31): مكافأة متدرجة 0.5 شهر عن كل سنة حتى 5 سنوات ثم 1.0؛ راتب الأيام الأخيرة وبدل الإجازات";
    private const string Estate = " — تُصرف للتركة بعد حصر الإرث";
    private const string Tiers = "[{\"upToYears\":5,\"rate\":0.5},{\"upToYears\":null,\"rate\":1}]";

    /// <summary>The rules the migration gives a legacy version, by its payroll regime (a parity test holds them equal to the packs').</summary>
    public static readonly IReadOnlyList<Sep064InterimRule> InterimRules =
    [
        new("LAW_50_2004", "law50", "*", false, "[]", false, Pension, Law50Exception, 0),
        new("LAW_50_2004", "law50", "Death", false, "[]", true, Pension + Estate, Law50Exception, 1),
        new("LAW_50_2004", "special_banking", "*", false, "[]", false, Pension, Law50Exception, 2),
        new("LAW_50_2004", "special_banking", "Death", false, "[]", true, Pension + Estate, Law50Exception, 3),
        new("LAW_50_2004", "special_judiciary", "*", false, "[]", false, Pension, Law50Exception, 4),
        new("LAW_50_2004", "special_judiciary", "Death", false, "[]", true, Pension + Estate, Law50Exception, 5),
        new("LAW_53_2021", "law53", "*", true, Tiers, false, TieredArticle, Law53Exception, 0),
        new("LAW_53_2021", "law53", "Death", true, Tiers, true, TieredArticle + Estate, Law53Exception, 1),
    ];

    private static readonly string[] Tables = ["PayrollConfigurations", "EndOfServiceSettlements", "DeductionRecords"];

    public static string Up()
    {
        var sql = new StringBuilder();
        sql.AppendLine("DO $$");
        sql.AppendLine("DECLARE");
        for (var i = 0; i < Tables.Length; i++)
            sql.AppendLine(CultureInfo.InvariantCulture, $"    force_{i} boolean;");
        sql.AppendLine("BEGIN");
        for (var i = 0; i < Tables.Length; i++)
        {
            sql.AppendLine(CultureInfo.InvariantCulture, $"    SELECT relforcerowsecurity INTO force_{i} FROM pg_class WHERE oid = '\"{Tables[i]}\"'::regclass;");
            sql.AppendLine(CultureInfo.InvariantCulture, $"    IF force_{i} THEN EXECUTE 'ALTER TABLE \"{Tables[i]}\" NO FORCE ROW LEVEL SECURITY'; END IF;");
        }

        sql.AppendLine();
        sql.AppendLine("    -- The legacy versions' interim end-of-service rules (a v1 fingerprint hashes no rules).");
        sql.AppendLine("    INSERT INTO \"EosRules\" (\"Id\", \"TenantId\", \"PayrollConfigurationId\", \"RegimeCode\", \"SeparationTypeCode\", \"GratuityMode\",");
        sql.AppendLine("        \"GratuityTiersJson\", \"GratuityBase\", \"LeavePayout\", \"LeavePayoutMaxDays\", \"LeaveDailyDivisor\", \"FinalPay\", \"TaxTreatment\",");
        sql.AppendLine("        \"PayeeKind\", \"LegalSourceId\", \"Article\", \"LegalStatus\", \"InterimExceptionId\", \"SortOrder\", \"CreatedAt\", \"UpdatedAt\")");
        sql.AppendLine(CultureInfo.InvariantCulture,
            $"    SELECT gen_random_uuid(), c.\"TenantId\", c.\"Id\", r.regime, r.type, r.mode, r.tiers, 0, true, NULL, {LeaveDailyDivisor}, true, 0,");
        sql.AppendLine(CultureInfo.InvariantCulture, $"        r.payee, '{LegalSourceId}', r.article, 'Interim', r.exception, r.sort, now(), now()");
        sql.AppendLine("    FROM \"PayrollConfigurations\" c");
        sql.AppendLine("    JOIN (VALUES");
        sql.AppendLine(string.Join(",\n", InterimRules.Select(r => string.Create(CultureInfo.InvariantCulture,
            $"        ('{r.PayrollRegimeCode}', '{r.ServiceRegime}', '{r.SeparationType}', {(r.Tiered ? 1 : 0)}, '{r.TiersJson}', {(r.Estate ? 1 : 0)}, '{r.Article}', '{r.ExceptionId}', {r.SortOrder})"))));
        sql.AppendLine("    ) AS r(code, regime, type, mode, tiers, payee, article, exception, sort) ON r.code = c.\"RegimeCode\"");
        sql.AppendLine("    WHERE c.\"HashSchemaVersion\" = 1");
        sql.AppendLine("      AND NOT EXISTS (SELECT 1 FROM \"EosRules\" e WHERE e.\"PayrollConfigurationId\" = c.\"Id\"");
        sql.AppendLine("                      AND e.\"RegimeCode\" = r.regime AND e.\"SeparationTypeCode\" = r.type);");
        sql.AppendLine();
        sql.AppendLine("    -- Every settlement made before this release (typed or seeded, no inputs' snapshot): legacy, read-only.");
        sql.AppendLine("    UPDATE \"EndOfServiceSettlements\"");
        sql.AppendLine("    SET \"IsLegacy\" = true, \"Revision\" = 1, \"ClearanceStatus\" = 'NotStarted',");
        sql.AppendLine("        \"NetPayable\" = GREATEST(\"NetSettlement\", 0), \"ReceivableAmount\" = 0");
        sql.AppendLine("    WHERE \"InputsJson\" IS NULL;");
        sql.AppendLine();
        sql.AppendLine("    -- An older unapplied AdvanceFinalRecovery its separation's settlement covers (PLAN-63's marker) ...");
        sql.AppendLine("    UPDATE \"DeductionRecords\" d SET \"SettledBySettlementId\" = s.\"Id\"");
        sql.AppendLine("    FROM \"EndOfServiceSettlements\" s");
        sql.AppendLine("    WHERE d.\"DeductionType\" = 'AdvanceFinalRecovery' AND d.\"SettledBySettlementId\" IS NULL AND d.\"AppliedInRunId\" IS NULL");
        sql.AppendLine("      AND s.\"SeparationRecordId\" IS NOT NULL AND d.\"EmployeeId\" = s.\"EmployeeId\"");
        sql.AppendLine("      AND d.\"SourceReference\" = 'SeparationRecordId=' || s.\"SeparationRecordId\"::text;");
        sql.AppendLine("    -- ... or, with no such reference, the one settlement of its employee; the rest are left for review.");
        sql.AppendLine("    UPDATE \"DeductionRecords\" d SET \"SettledBySettlementId\" =");
        sql.AppendLine("        (SELECT s.\"Id\" FROM \"EndOfServiceSettlements\" s WHERE s.\"EmployeeId\" = d.\"EmployeeId\")");
        sql.AppendLine("    WHERE d.\"DeductionType\" = 'AdvanceFinalRecovery' AND d.\"SettledBySettlementId\" IS NULL AND d.\"AppliedInRunId\" IS NULL");
        sql.AppendLine("      AND (d.\"SourceReference\" IS NULL OR d.\"SourceReference\" NOT LIKE 'SeparationRecordId=%')");
        sql.AppendLine("      AND (SELECT count(*) FROM \"EndOfServiceSettlements\" s WHERE s.\"EmployeeId\" = d.\"EmployeeId\") = 1;");
        sql.AppendLine();
        for (var i = 0; i < Tables.Length; i++)
            sql.AppendLine(CultureInfo.InvariantCulture, $"    IF force_{i} THEN EXECUTE 'ALTER TABLE \"{Tables[i]}\" FORCE ROW LEVEL SECURITY'; END IF;");
        sql.AppendLine("END $$;");
        return sql.ToString();
    }
}
