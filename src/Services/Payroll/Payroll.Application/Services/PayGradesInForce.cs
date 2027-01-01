using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Domain.Entities;
using Payroll.Domain.Services;

namespace Payroll.Application.Services;

/// <summary>
/// The grades of the active scales in force on a day, one per code: the latest scale's. The movements' planner reads it, and since PLAN-85
/// (P-10) the pay change's list and its command: what the list offers is what the command accepts.
/// </summary>
public static class PayGradesInForce
{
    public static async Task<IReadOnlyList<PayGrade>> ListAsync(IPayrollRepository repository, DateOnly date, CancellationToken ct)
    {
        var day = EmployeePayProfileVersioning.ToStoredDate(date);
        var grades = await repository.PayGrades.AsNoTracking()
            .Include(g => g.SalaryScale)
            .Where(g => g.SalaryScale != null
                        && g.SalaryScale.IsActive
                        && g.SalaryScale.EffectiveFrom <= day
                        && (g.SalaryScale.EffectiveTo == null || g.SalaryScale.EffectiveTo >= day))
            .OrderByDescending(g => g.SalaryScale!.EffectiveFrom)
            .ToListAsync(ct);
        return grades.GroupBy(g => g.GradeCode, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderByDescending(g => g.BaseSalary).ThenBy(g => g.GradeCode, StringComparer.Ordinal).ToList();
    }

    /// <summary>How a list names a grade: «الدرجة — السلّم».</summary>
    public static string Label(PayGrade grade) =>
        $"{grade.GradeNameAr} ({grade.GradeCode}) — {grade.SalaryScale?.NameAr}";
}
