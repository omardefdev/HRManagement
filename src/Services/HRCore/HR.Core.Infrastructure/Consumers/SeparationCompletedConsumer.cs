using HR.Core.Domain.Enums;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Integration;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Enums;

namespace HR.Core.Infrastructure.Consumers;

/// <summary>
/// The separation's completion in HR.Core: the status of its type (<see cref="StatusChangeSource.SeparationCompleted"/>), an employment
/// record, the CV note. PLAN-63 (§1, §4): the record's employment type is the employee's last one (no longer fixed to Permanent); the
/// rehire eligibility of the type is recorded (D-SEP-7); and a status the employee cannot take is never only a warning — it publishes
/// <see cref="ISeparationPostCompletionFaulted"/> through this consumer's outbox, and HR.Contracts opens a person's intervention.
/// </summary>
public class SeparationCompletedConsumer : IConsumer<ISeparationCompleted>
{
    public const string PostCompletionPrefix = "تعذر تطبيق الحالة في HR.Core";

    private readonly HRCoreDbContext _db;
    private readonly EmployeeIntegrationService _integration;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SeparationCompletedConsumer> _logger;

    public SeparationCompletedConsumer(
        HRCoreDbContext db,
        EmployeeIntegrationService integration,
        IConfiguration configuration,
        ILogger<SeparationCompletedConsumer> logger)
    {
        _db = db;
        _integration = integration;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<ISeparationCompleted> context)
    {
        var m = context.Message;
        _logger.LogInformation("HR.Core: SeparationCompleted EmployeeId={EmployeeId}", m.EmployeeId);

        var employee = await _db.Employees.FirstOrDefaultAsync(e => e.Id == m.EmployeeId, context.CancellationToken);
        if (employee is null)
        {
            _logger.LogWarning("HR.Core: SeparationCompleted — employee {EmployeeId} not found", m.EmployeeId);
            await PublishFaultAsync(context, "الموظف غير موجود في HR.Core");
            return;
        }

        var note = $"SeparationCompleted Type={m.SeparationType} At={m.EffectiveDate:yyyy-MM-dd}";
        await AppendApprovedCvNoteAsync(m.EmployeeId, note, context.CancellationToken);

        // PLAN-63 (§1): the employment type the employee had (his last record), Permanent only when he has none.
        var employmentType = await _db.EmploymentRecords.AsNoTracking()
            .Where(r => r.EmployeeId == m.EmployeeId)
            .OrderByDescending(r => r.StartDate)
            .ThenByDescending(r => r.CreatedAt)
            .Select(r => (EmploymentType?)r.EmploymentType)
            .FirstOrDefaultAsync(context.CancellationToken) ?? EmploymentType.Permanent;
        _db.EmploymentRecords.Add(new EmploymentRecord
        {
            EmployeeId = m.EmployeeId,
            PositionTitle = "إنهاء خدمة",
            StartDate = m.EffectiveDate,
            EmploymentType = employmentType,
            Notes = note
        });

        // PLAN-63 (§4, D-SEP-7): the rehire eligibility of this separation's type.
        employee.RehireEligibility = RehireEligibilityRules.For(m.SeparationType, ConfiguredEligibility());
        employee.LastSeparationRecordId = m.SeparationRecordId;
        employee.LastSeparationType = m.SeparationType?.Length > 50 ? m.SeparationType[..50] : m.SeparationType;

        var targetStatus = EmploymentStatusRules.MapSeparationType(m.SeparationType);
        var oldStatus = employee.CurrentStatus;
        var history = new List<EmploymentStatusHistory>();
        var (ok, error) = EmployeeLifecycleService.TryChangeStatus(
            employee,
            targetStatus,
            note,
            changedBy: null,
            history,
            StatusChangeSource.SeparationCompleted);

        if (!ok)
        {
            _logger.LogError(
                "HR.Core: SeparationCompleted status transition refused EmployeeId={EmployeeId}; an intervention is requested.",
                m.EmployeeId);
            await PublishFaultAsync(context, error ?? $"لا يمكن الانتقال إلى {targetStatus}.");
        }
        else
        {
            foreach (var h in history)
                _db.EmploymentStatusHistories.Add(h);

            await _integration.PublishStatusChangedIfNeededAsync(
                employee,
                oldStatus,
                targetStatus,
                note,
                context.CancellationToken);
        }

        await _db.SaveChangesAsync(context.CancellationToken);
    }

    private IReadOnlyDictionary<string, string> ConfiguredEligibility() =>
        _configuration.GetSection(RehireEligibilityRules.SettingsSection).GetChildren()
            .Where(c => !string.IsNullOrWhiteSpace(c.Value))
            .ToDictionary(c => c.Key, c => c.Value!, StringComparer.OrdinalIgnoreCase);

    private static Task PublishFaultAsync(ConsumeContext<ISeparationCompleted> context, string error)
    {
        var m = context.Message;
        var reason = $"{PostCompletionPrefix}: {error}";
        return context.Publish<ISeparationPostCompletionFaulted>(new
        {
            SeparationRecordId = m.SeparationRecordId ?? Guid.Empty,
            m.EmployeeId,
            Reason = reason.Length <= 190 ? reason : reason[..190],
            m.CorrelationId,
            TenantId = m.TenantId,
            SchemaVersion = 1
        });
    }

    internal static async Task AppendApprovedCvNoteAsync(HRCoreDbContext db, Guid employeeId, string note, CancellationToken ct)
    {
        var cv = await db.ApprovedCVs
            .Where(c => c.EmployeeId == employeeId)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (cv is null) return;
        cv.Notes = string.IsNullOrWhiteSpace(cv.Notes)
            ? note
            : $"{cv.Notes} | {note}";
    }

    private Task AppendApprovedCvNoteAsync(Guid employeeId, string note, CancellationToken ct) =>
        AppendApprovedCvNoteAsync(_db, employeeId, note, ct);
}
