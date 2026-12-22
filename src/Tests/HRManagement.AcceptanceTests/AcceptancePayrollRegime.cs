namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-54 (found by the pull request's Acceptance run): a stated test precondition of the acceptance classes that calculate a
/// Regular payroll run of agency A on a stack other classes share.
/// <para>
/// A run is refused while any employee of the agency has a current employment record without a service regime, or an open
/// regime exception (PLAN-53 §12: the gate is the product's, on purpose). The acceptance seed classifies its own employees
/// (<c>AcceptancePayrollRegimePatch</c>), but a class that runs earlier on the same stack may add an employment record after the
/// seed (AC-IAM-50b adds one through the form), and the classes of a group run in an order that changes from run to run. So a
/// payroll class applies the seed's classification again, to the records added since: the same regime, the same resolution of
/// the «unclassified» exceptions those records opened. Exceptions of any other type are left as they are and still block. The
/// gate itself is not what these classes prove.
/// </para>
/// </summary>
internal static class AcceptancePayrollRegime
{
    private const string Core = "hr_core_db";
    private const string Regime = "law50";

    /// <summary>Classifies the agency's current employment records that have no regime; returns how many, and how many exceptions it resolved.</summary>
    public static async Task<(long Records, long Exceptions)> ClassifyRecordsAddedSinceTheSeedAsync(string tenantId)
    {
        var late =
            $"SELECT r.\"Id\" FROM \"EmploymentRecords\" r WHERE r.\"TenantId\"='{tenantId}' AND r.\"EndDate\" IS NULL AND r.\"LegalRegimeId\" IS NULL";
        var records = await AcceptanceMessagingHelper.QueryAcceptancePostgresScalarAsync(Core, $"SELECT count(*) FROM ({late}) x;");
        if (records == 0)
            return (0, 0);

        var openOfThem =
            $"e.\"TenantId\"='{tenantId}' AND e.\"Status\"=0 AND e.\"ExceptionType\"=0 AND " +
            $"(e.\"EmploymentRecordId\" IN ({late}) OR (e.\"EmploymentRecordId\" IS NULL AND e.\"EmployeeId\" IN " +
            $"(SELECT r.\"EmployeeId\" FROM \"EmploymentRecords\" r WHERE r.\"TenantId\"='{tenantId}' AND r.\"EndDate\" IS NULL AND r.\"LegalRegimeId\" IS NULL)))";
        var exceptions = await AcceptanceMessagingHelper.QueryAcceptancePostgresScalarAsync(Core, $"SELECT count(*) FROM \"ServiceRegimeExceptions\" e WHERE {openOfThem};");
        // One call, one transaction: the exceptions first (they are found through the records that still have no regime).
        await AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(Core,
            $"UPDATE \"ServiceRegimeExceptions\" e SET \"Status\"=1, \"ResolvedRegimeId\"='{Regime}', \"Resolution\"='تصنيف بذرة القبول: القانون 50/2004', " +
            $"\"ResolvedAt\"=now(), \"UpdatedAt\"=now() WHERE {openOfThem}; " +
            $"UPDATE \"EmploymentRecords\" SET \"LegalRegimeId\"='{Regime}', \"UpdatedAt\"=now() " +
            $"WHERE \"TenantId\"='{tenantId}' AND \"EndDate\" IS NULL AND \"LegalRegimeId\" IS NULL;");
        return (records, exceptions);
    }

    /// <summary>
    /// PLAN-61 (P-10): the second named SQL allowance of <c>AcceptanceLeaverFixture</c> — one copy's own current employment record classified
    /// <paramref name="regime"/>, as the seed classifies a record (<c>AcceptancePayrollRegimePatch</c>): the append-only transition row, the
    /// copy's open «unclassified» exceptions resolved, then the record's regime. No screen classified a new employee's regime
    /// before PLAN-76 (<c>Employees/Create</c> opened no exception; it now opens one, as a hire does, which DisciplineJourney resolves on
    /// the regimes screen; <c>ServiceRegimeExceptions/Resolve</c> resolves only open ones), and the tenant-wide
    /// precondition above writes law50. Returns how many records it classified (one, or none when the copy's record already has one).
    /// </summary>
    public static async Task<long> ClassifyEmployeeRecordAsync(string tenantId, Guid employee, string regime)
    {
        var record =
            $"SELECT r.\"Id\" FROM \"EmploymentRecords\" r WHERE r.\"TenantId\"='{tenantId}' AND r.\"EmployeeId\"='{employee:D}' " +
            "AND r.\"EndDate\" IS NULL AND r.\"LegalRegimeId\" IS NULL";
        var records = await AcceptanceMessagingHelper.QueryAcceptancePostgresScalarAsync(Core, $"SELECT count(*) FROM ({record}) x;");
        if (records == 0)
            return 0;

        // One call, one transaction: the history row and the exceptions first (they are found through the record that still has none).
        await AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(Core,
            "INSERT INTO \"EmploymentRegimeTransitions\" (\"Id\",\"TenantId\",\"CreatedAt\",\"UpdatedAt\",\"EmployeeId\",\"EmploymentRecordId\"," +
            "\"FromRegimeId\",\"ToRegimeId\",\"EffectiveFrom\",\"TransitionDecisionRef\",\"AppliedAt\") " +
            $"SELECT gen_random_uuid(), r.\"TenantId\", now(), now(), r.\"EmployeeId\", r.\"Id\", NULL, '{regime}', r.\"StartDate\", " +
            $"'تصنيف نسخة اختبار القبول', now() FROM \"EmploymentRecords\" r WHERE r.\"Id\" IN ({record}); " +
            $"UPDATE \"ServiceRegimeExceptions\" e SET \"Status\"=1, \"ResolvedRegimeId\"='{regime}', \"Resolution\"='تصنيف نسخة اختبار القبول', " +
            $"\"ResolvedAt\"=now(), \"UpdatedAt\"=now() WHERE e.\"TenantId\"='{tenantId}' AND e.\"EmployeeId\"='{employee:D}' AND e.\"Status\"=0 " +
            "AND e.\"ExceptionType\"=0; " +
            $"UPDATE \"EmploymentRecords\" SET \"LegalRegimeId\"='{regime}', \"UpdatedAt\"=now() WHERE \"Id\" IN ({record});");
        return records;
    }
}
