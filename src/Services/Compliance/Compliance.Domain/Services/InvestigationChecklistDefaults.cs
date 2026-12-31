using Compliance.Domain.Entities;
using Compliance.Domain.Enums;

namespace Compliance.Domain.Services;

public static class InvestigationChecklistDefaults
{
    public static (string OwnerRole, int SlaHours, bool Required) GovernanceFor(InvestigationChecklistStep step) => step switch
    {
        InvestigationChecklistStep.Assigned => ("compliance", 48, true),
        InvestigationChecklistStep.EvidenceCollected => ("compliance", 168, true),
        InvestigationChecklistStep.Decision => ("compliance", 72, true),
        InvestigationChecklistStep.Closed => ("compliance", 24, true),
        _ => ("compliance", 48, false)
    };

    public static IEnumerable<InvestigationChecklist> CreateFor(Guid complaintId) =>
        Enum.GetValues<InvestigationChecklistStep>().Select(step =>
        {
            var (owner, sla, required) = GovernanceFor(step);
            return new InvestigationChecklist
            {
                ComplaintId = complaintId,
                Step = step,
                IsRequired = required,
                OwnerRole = owner,
                SlaHours = sla
            };
        });

    public static void Mark(InvestigationChecklist item, Guid? by, string evidence)
    {
        if (string.IsNullOrWhiteSpace(evidence))
            throw new InvalidOperationException("EvidenceRef مطلوب.");
        item.IsCompleted = true;
        item.CompletedAt = DateTime.UtcNow;
        item.CompletedBy = by;
        item.EvidenceRef = evidence.Trim();
    }
}

/// <summary>
/// PLAN-85 (P-8): the two ids one person has here: his login's and, from his <c>employee_id</c> claim, his employee's. The assignee of a
/// complaint and the reporter of an anonymous one are employees; the rows written before hold a login's id.
/// </summary>
public readonly record struct ComplaintActor(Guid? UserId, Guid? EmployeeId)
{
    public bool Is(Guid? personId) => personId is { } id && id != Guid.Empty && (id == UserId || id == EmployeeId);

    /// <summary>What an anonymous complaint keeps of its reporter: his employee's id, or his login's when he has none.</summary>
    public Guid? ReporterId => EmployeeId ?? UserId;
}

public static class ComplaintProtectionRules
{
    public static bool CanSeeReporter(Complaint complaint, ComplaintActor viewer, bool isInvestigatorRole)
    {
        if (!complaint.IsAnonymous) return true;
        if (!isInvestigatorRole) return false;
        if (viewer.Is(complaint.AssignedTo))
            return true;
        // Investigators with role but unassigned: still allow for case management after assign gate
        return isInvestigatorRole && complaint.AssignedTo.HasValue;
    }

    /// <summary>
    /// The protected reporter never investigates his own complaint. <paramref name="investigatorId"/> is an employee. A row that holds the
    /// login's id of its reporter is recognised when he himself names himself: nothing else here links a login to an employee.
    /// </summary>
    public static bool CanAssignInvestigator(Complaint complaint, Guid investigatorId, ComplaintActor actor)
    {
        if (complaint.ReporterProtectedId is not { } reporter || reporter == Guid.Empty)
            return true;
        if (reporter == investigatorId)
            return false;
        return !(actor.Is(reporter) && actor.Is(investigatorId));
    }

    public static void SoftCancel(Complaint complaint, string? reason)
    {
        complaint.IsCancelled = true;
        complaint.CancelledAt = DateTime.UtcNow;
        complaint.CancellationReason = string.IsNullOrWhiteSpace(reason) ? "إلغاء الشكوى" : reason.Trim();
    }
}
