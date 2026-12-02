namespace HRManagement.AcceptanceTests;

/// <summary>
/// DEMO-PAY: what the demo's payroll preparation (<see cref="DemoPayrollPreparation"/>) writes, in one place, so that the server checks
/// can tell its data from their own as they tell theirs by the <c>CHK55</c> marker:
/// <list type="bullet">
/// <item>every account it registers is a test IBAN whose BBAN starts with <see cref="Marker"/> (<c>SY__DPAY…</c>), with check digits
/// computed here from a digest of the whole employee id (<see cref="AcceptancePayrollAccounts.UniqueIban"/>): never a real account,
/// never written out, never logged;</item>
/// <item>every reference, note and reason it writes says it is the demo's, so that nobody takes it for a bank's or an agency's.</item>
/// </list>
/// </summary>
internal static class DemoPayData
{
    /// <summary>The demo's agency (the realm's <c>tenant_id</c> of every demo user).</summary>
    public const string TenantId = "00000000-0000-4000-8000-000000000001";

    /// <summary>The start of the BBAN of every account the preparation registers.</summary>
    public const string Marker = "DPAY";

    /// <summary>An account of the preparation, in SQL over <c>EmployeeBankAccounts</c> (ASCII: it goes over ssh).</summary>
    public const string Mine = "\"AccountNumber\" like 'SY__" + Marker + "%'";

    public const string BankNameAr = "المصرف التجاري السوري";

    public const string HolderNameAr = "موظف بيئة العرض (بيانات اصطناعية)";

    /// <summary>The bank reference of every verification: the demo's, never a bank's letter.</summary>
    public const string VerificationReference = "DEMO-PAY: مرجع تحقق تجريبي لبيئة العرض، ليس كتاب مصرف";

    /// <summary>The employee's account in force, as the preparation registers it.</summary>
    public static string Iban(string employee) => AcceptancePayrollAccounts.UniqueIban(employee, Marker);

    /// <summary>
    /// The new account of the held employee X, registered when his account in force is retired so that the next demo shows the hold
    /// again: another number for each day it is done (still a <see cref="Marker"/> account).
    /// </summary>
    public static string HeldIban(string employee, DateOnly day) =>
        AcceptancePayrollAccounts.UniqueIban(employee, Marker + "X" + day.ToString("yyMMdd", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>An MD5 in lower-case hex: how a number is compared in SQL without sending it.</summary>
    public static string Md5(string text) =>
        Convert.ToHexString(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}
