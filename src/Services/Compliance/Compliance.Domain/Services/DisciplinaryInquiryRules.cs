using Compliance.Domain.Entities;
using Compliance.Domain.Enums;

namespace Compliance.Domain.Services;

/// <summary>
/// PLAN-75 (P-4, G-ER-01): the inquiry before the decision. The server applies every rule here; the pages only show what they allow.
/// </summary>
public static class DisciplinaryInquiryRules
{
    public const string NoClosedInquiryMessage = "لا يُقدَّم قرار تأديبي بلا تحقيق مغلق بمحضر على الموظف نفسه.";
    public const string InquiryUsedMessage = "هذا التحقيق مسند إليه قرار تأديبي آخر: لكل تحقيق قرار واحد.";
    public const string NoRecordMessage = "لا يُغلق التحقيق بلا محضر سماع الأقوال أو تنازل موثق.";
    public const string ConclusionRequiredMessage = "خلاصة التحقيق مطلوبة لإغلاقه.";
    public const string HearingRequiredMessage = "حدّد سماع أقوال الموظف أو تنازله الخطي عنه.";
    public const string NotTheInvestigatorMessage = "يُغلق التحقيقَ المحققُ المكلّف به وحده.";
    public const string NoEmployeeMessage = "حسابك غير مرتبط بموظف (employee_id): لا يُغلق التحقيقَ إلا المحقق المكلّف به بصفته موظفاً.";
    public const string SubjectCannotInvestigateMessage = "لا يُكلَّف الموظف بالتحقيق في أمره.";
    public const string NotOpenMessage = "التحقيق مغلق: لا يُعاد تكليفه ولا إغلاقه.";

    /// <summary>The investigator is an employee, and never the subject.</summary>
    public static string? CheckAssignment(Guid subjectEmployeeId, Guid investigatorEmployeeId) =>
        investigatorEmployeeId == Guid.Empty || subjectEmployeeId == Guid.Empty
            ? "اختر الموظف المحقَّق معه والمحقق."
            : investigatorEmployeeId == subjectEmployeeId ? SubjectCannotInvestigateMessage : null;

    /// <summary>Who may close: the caller's employee is the inquiry's investigator, and the inquiry is open.</summary>
    public static string? CheckCloser(DisciplinaryInquiry inquiry, Guid? callerEmployeeId)
    {
        if (inquiry.Status != DisciplinaryInquiryStatus.Open)
            return NotOpenMessage;
        if (callerEmployeeId is not Guid employee || employee == Guid.Empty)
            return NoEmployeeMessage;
        return employee == inquiry.InvestigatorEmployeeId ? null : NotTheInvestigatorMessage;
    }

    /// <summary>What a close must carry before File.Storage is asked: the hearing or the waiver, the record's file, a conclusion.</summary>
    public static string? CheckClosing(InquiryHearing? hearing, Guid? recordFileId, string? conclusion)
    {
        if (hearing is null || !Enum.IsDefined(hearing.Value))
            return HearingRequiredMessage;
        if (recordFileId is not Guid file || file == Guid.Empty)
            return NoRecordMessage;
        return string.IsNullOrWhiteSpace(conclusion) ? ConclusionRequiredMessage : null;
    }

    /// <summary>
    /// A decision rests on a closed inquiry, with its record, about the same employee, that backs no other decision
    /// (<paramref name="usedByAnotherDecision"/>: another decision already names it).
    /// </summary>
    public static string? CheckBacksDecision(DisciplinaryInquiry? inquiry, Guid employeeId, bool usedByAnotherDecision)
    {
        if (inquiry is null
            || inquiry.Status != DisciplinaryInquiryStatus.Closed
            || inquiry.RecordFileId is null
            || inquiry.EmployeeId != employeeId)
            return NoClosedInquiryMessage;
        return usedByAnotherDecision ? InquiryUsedMessage : null;
    }
}
