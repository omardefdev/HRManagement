using System.ComponentModel.DataAnnotations;
using Compliance.Domain.Enums;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;

namespace Compliance.Domain.Entities;

/// <summary>
/// PLAN-75 (P-4, G-ER-01): the inquiry a disciplinary decision rests on. Assigned by compliance to an investigator (an employee, never the
/// subject himself) and closed by him alone, with the record of the employee's hearing or his written waiver (a file File.Storage accepted)
/// and a conclusion. A decision is made, edited and submitted only on a closed inquiry about the same employee, and one inquiry backs one
/// decision. None of these fields is ever bound from a form.
/// </summary>
[Display(Name = "تحقيق تأديبي")]
public class DisciplinaryInquiry : AuditableEntity
{
    /// <summary>The employee the inquiry is about.</summary>
    public Guid EmployeeId { get; set; }

    [MaxLength(300)]
    public string Subject { get; set; } = string.Empty;

    /// <summary>The investigator's employee (HR.Core's lookup). His account carries it as its <c>employee_id</c> claim.</summary>
    public Guid InvestigatorEmployeeId { get; set; }

    /// <summary>The complaint that led to it, if any.</summary>
    public Guid? ComplaintId { get; set; }

    /// <summary>Who assigned the current investigator (a user id), and when.</summary>
    public Guid? AssignedBy { get; set; }
    public DateTime AssignedAt { get; set; }

    public DisciplinaryInquiryStatus Status { get; set; }

    public InquiryHearing? Hearing { get; set; }

    /// <summary>The record of the hearing or of the written waiver, registered in File.Storage for this inquiry.</summary>
    public Guid? RecordFileId { get; set; }

    [MaxLength(2000)]
    [AuditRedact]
    public string? Conclusion { get; set; }

    /// <summary>The user who closed it: he joins the creator and the submitter among the excluded approvers of the decision.</summary>
    public Guid? ClosedBy { get; set; }
    public DateTime? ClosedAt { get; set; }
}
