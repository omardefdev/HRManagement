namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-61 (P-11, AC-SEP-61h): the second named SQL allowance of <c>AcSep61LegalTypesSingleEntryTests</c>. Before PLAN-61 an approved
/// dismissal closed the employee's pay profile at once and wrote its marker adjustment; the code that did it is gone, so the scenario that
/// proves the report and the restore re-creates such a profile here — the profile closed, and a dismissal marker of its own — exactly as
/// the old <c>HandleDisciplinaryActionHandler</c> left it. Nothing else of Payroll is written.
/// </summary>
internal static class AcceptanceLegacyDeactivation
{
    private const string Payroll = "payroll_db";

    /// <summary>Closes <paramref name="employee"/>'s active pay profile as the old code did; answers the profile's id.</summary>
    public static async Task<Guid> CloseAsTheOldCodeDidAsync(Guid tenant, Guid employee, Guid action)
    {
        var profileText = await AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(Payroll,
            $"SELECT \"Id\" FROM \"EmployeePayProfiles\" WHERE \"EmployeeId\"='{employee:D}' AND \"IsActive\" ORDER BY \"EffectiveFrom\" DESC LIMIT 1;");
        Assert.True(Guid.TryParse(profileText.Trim(), out var profile), $"No active pay profile for {employee:D}: '{profileText}'.");

        // One call, one transaction, one moment: the old handler's save wrote both.
        await AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(Payroll,
            $"UPDATE \"EmployeePayProfiles\" SET \"IsActive\"=false, \"EffectiveTo\"=now(), \"UpdatedAt\"=now() WHERE \"Id\"='{profile:D}'; " +
            "INSERT INTO \"PayrollAdjustments\" (\"Id\",\"TenantId\",\"CreatedAt\",\"UpdatedAt\",\"EmployeeId\",\"Amount\",\"AdjustmentReason\",\"ApprovalStatus\",\"Origin\") " +
            $"VALUES (gen_random_uuid(),'{tenant:D}',now(),now(),'{employee:D}',0," +
            $"'إجراء تأديبي: Dismissal — AC-SEP-61h — DisciplinaryAction-{action:D}','Approved','System');");
        return profile;
    }
}
