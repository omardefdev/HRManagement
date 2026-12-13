using System.ComponentModel.DataAnnotations;
using HR.Contracts.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Contracts.Domain.Entities;

/// <summary>
/// PLAN-71 (P-5, P-6): one run of a leave year's step in one agency — the daily job's or a person's from the page — with what it made,
/// what it skipped (a balance already there, a service that starts after the year), what it refused and why (an employee with no hire
/// date, named), and how it ended. A run that could not read HR.Core ends Failed and marks nothing done; the next run tries again.
/// </summary>
[Display(Name = "تشغيل سنة الإجازات")]
public class LeaveYearRun : BaseEntity
{
    public const int DetailsMaxLength = 4000;

    [Display(Name = "السنة")]
    public int Year { get; set; }

    [Display(Name = "الخطوة")]
    public LeaveYearStep Step { get; set; }

    [Display(Name = "النتيجة")]
    public LeaveYearRunOutcome Outcome { get; set; }

    [Display(Name = "أُنشئ")]
    public int Made { get; set; }

    [Display(Name = "تُرك")]
    public int Skipped { get; set; }

    [Display(Name = "رُفض")]
    public int Refused { get; set; }

    /// <summary>The refused employees and the reasons, one line each (Arabic), cut to <see cref="DetailsMaxLength"/>.</summary>
    [Display(Name = "التفاصيل")]
    [MaxLength(DetailsMaxLength)]
    public string? Details { get; set; }

    /// <summary>The person who ran it from the page; empty for the daily job.</summary>
    [Display(Name = "المنفّذ")]
    public Guid? ActorId { get; set; }

    [Display(Name = "بدأ")]
    public DateTime StartedAt { get; set; }

    [Display(Name = "انتهى")]
    public DateTime FinishedAt { get; set; }
}
