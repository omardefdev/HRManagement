namespace HRManagement.Documents.QuestPdf;

public static class HrOfficialDocumentDefaults
{
    public const string OrganizationNameAr = "شعبة التنظيم والموارد البشرية";

    /// <summary>PLAN-82 (P-12): the name the deployment gives the agency, once the service has registered its documents.</summary>
    public static string OrganizationName { get; internal set; } = OrganizationNameAr;
}
