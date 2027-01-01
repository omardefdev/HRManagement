namespace HRManagement.SharedKernel.Localization;

/// <summary>PLAN-85 (P-9): the Arabic name of a role a page prints (a delegation's); a role without a name here is printed by its code.</summary>
public static class RoleNamesAr
{
    private static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["hr-management-approver"] = "الاعتماد الإداري",
    };

    public static string Get(string? role) =>
        string.IsNullOrWhiteSpace(role) ? "—" : Names.TryGetValue(role.Trim(), out var name) ? name : role.Trim();
}
