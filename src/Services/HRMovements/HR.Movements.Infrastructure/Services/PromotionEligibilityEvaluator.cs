using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Services;
using HRManagement.SharedKernel.Legal;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HR.Movements.Infrastructure.Services;

/// <summary>PLAN-74 (P-5, P-6): HR.Core's facts for a promotion (a failure throws; the facts turn it into «cannot be read»).</summary>
public interface IHrCorePromotionFacts
{
    Task<DateOnly?> ServiceStartAsync(Guid employeeId, CancellationToken ct);

    Task<HRManagement.SharedKernel.Employment.PromotionVacancyAnswer> VacancyAsync(
        Guid employeeId, string gradeCode, DateOnly onDate, Guid promotionRequestId, CancellationToken ct);

    /// <summary>PLAN-76 (P-9): the sanctions in force on the day.</summary>
    Task<ActiveSanctionsAnswer> SanctionsAsync(Guid employeeId, DateOnly onDate, CancellationToken ct);
}

/// <summary>PLAN-74: HR.Core's facts through PLAN-72's eligibility client (its route and its sibling, <c>HrCoreMovementEligibilityS2S</c>).</summary>
public sealed class HrCorePromotionFacts(HrCoreMovementEligibilityClient core) : IHrCorePromotionFacts
{
    public async Task<DateOnly?> ServiceStartAsync(Guid employeeId, CancellationToken ct)
    {
        var answer = await core.GetAsync(employeeId, ct);
        return answer.EmployeeId == employeeId ? answer.ServiceStartDate : throw new InvalidOperationException("HR.Core answered about another employee.");
    }

    public Task<HRManagement.SharedKernel.Employment.PromotionVacancyAnswer> VacancyAsync(
        Guid employeeId, string gradeCode, DateOnly onDate, Guid promotionRequestId, CancellationToken ct) =>
        core.GetVacancyAsync(employeeId, gradeCode, onDate, promotionRequestId, ct);

    public Task<ActiveSanctionsAnswer> SanctionsAsync(Guid employeeId, DateOnly onDate, CancellationToken ct) =>
        core.GetActiveSanctionsAsync(employeeId, onDate, ct);
}

/// <summary>
/// PLAN-74 (P-5): the facts of one promotion, each asked of its owner once and only when a check needs it — the grade's entry from Payroll
/// (through <see cref="PromotionGradeSource"/>, or the read the caller already holds), the service's start and the vacancy from HR.Core
/// (PLAN-72's eligibility route and its sibling). A failure is null: the check fails with its own text.
/// </summary>
public sealed class PromotionEligibilityFacts(
    PromotionRequest request,
    DateOnly today,
    PromotionGradeSource grades,
    IHrCorePromotionFacts core,
    TimeSpan timeout,
    PromotionGradeRead? gradeRead,
    ILogger logger) : IPromotionFacts
{
    private PromotionGradeRead? _grade = gradeRead;
    private (bool Asked, DateOnly? Value) _start;
    private (bool Asked, PromotionVacancyFact? Value) _vacancy;
    private (bool Asked, IReadOnlyList<PromotionSanctionFact>? Value) _sanctions;

    public async Task<PromotionGradeFact?> GradeAsync(CancellationToken ct)
    {
        _grade ??= await grades.ReadAsync(request.EmployeeId, PromotionGradeSource.AsOf(request.EffectiveDate, today), ct);
        return _grade.Usable && _grade.Answer!.GradeEnteredOn is DateOnly entered
            ? new PromotionGradeFact(entered, _grade.Answer.GradeEnteredOnReliable)
            : null;
    }

    public async Task<DateOnly?> ServiceStartAsync(CancellationToken ct)
    {
        if (_start.Asked)
            return _start.Value;
        DateOnly? value = null;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(timeout);
            value = await core.ServiceStartAsync(request.EmployeeId, limit.Token);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Promotion {PromotionRequestId}: HR.Core's service start could not be read.", request.Id);
        }

        _start = (true, value);
        return value;
    }

    public async Task<PromotionVacancyFact?> VacancyAsync(CancellationToken ct)
    {
        if (_vacancy.Asked)
            return _vacancy.Value;
        PromotionVacancyFact? value = null;
        if (!string.IsNullOrWhiteSpace(request.ToGradeCode))
        {
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(timeout);
                var answer = await core.VacancyAsync(request.EmployeeId, request.ToGradeCode, request.EffectiveDate, request.Id, limit.Token);
                value = answer.EmployeeId == request.EmployeeId ? new PromotionVacancyFact(answer.Available, answer.PositionCode) : null;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Promotion {PromotionRequestId}: HR.Core's vacancy could not be read.", request.Id);
            }
        }

        _vacancy = (true, value);
        return value;
    }

    /// <summary>PLAN-76 (P-9): HR.Core's sanctions in force on the promotion's date; a failure (or an answer about another employee) is null.</summary>
    public async Task<IReadOnlyList<PromotionSanctionFact>?> SanctionsAsync(CancellationToken ct)
    {
        if (_sanctions.Asked)
            return _sanctions.Value;
        IReadOnlyList<PromotionSanctionFact>? value = null;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(timeout);
            var answer = await core.SanctionsAsync(request.EmployeeId, request.EffectiveDate, limit.Token);
            value = answer.EmployeeId == request.EmployeeId
                ? answer.Sanctions.Select(s => new PromotionSanctionFact(s.SanctionName, s.EffectFrom, s.PromotionBlockedUntil)).ToList()
                : null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Promotion {PromotionRequestId}: HR.Core's sanctions in force could not be read.", request.Id);
        }

        _sanctions = (true, value);
        return value;
    }
}

/// <summary>
/// PLAN-74 (P-5): a promotion's eligibility, as the creation shows it, the panel shows it, and the approval and the execution decide by it:
/// every registered check (<see cref="IPromotionEligibilityCheck"/>) on the facts of its owners, the regime's rule from the legal pack.
/// </summary>
public sealed class PromotionEligibilityEvaluator(
    PromotionEligibilityService service,
    PromotionGradeSource grades,
    IHrCorePromotionFacts core,
    IOptions<MovementEligibilityOptions> options,
    ILogger<PromotionEligibilityEvaluator>? logger = null)
{
    public Task<PromotionEligibilityResult> EvaluateAsync(
        PromotionRequest request, DateOnly today, PromotionGradeRead? gradeRead, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var facts = new PromotionEligibilityFacts(request, today, grades, core, TimeSpan.FromSeconds(Math.Max(1, options.Value.TimeoutSeconds)),
            gradeRead, logger ?? (ILogger)NullLogger.Instance);
        return service.EvaluateAsync(
            new PromotionEligibilityContext(request, ServiceRegimePromotionRules.GetRules(request.SourceLegalRegimeId), facts), ct);
    }
}

/// <summary>PLAN-74 (P-5): the checks, their service, the switch and the evaluator. PLAN-76 added its check of sanctions.</summary>
public static class PromotionEligibilityRegistration
{
    public static IServiceCollection AddPromotionEligibility(this IServiceCollection services, IConfiguration configuration)
    {
        var promotion = new PromotionOptions();
        configuration.GetSection(PromotionOptions.SectionName).Bind(promotion);
        services.AddSingleton(promotion);
        services.AddSingleton<IPromotionEligibilityCheck, TenureInGradeCheck>();
        services.AddSingleton<IPromotionEligibilityCheck, VacancyCheck>();
        services.AddSingleton<IPromotionEligibilityCheck, EvaluationCheck>();
        // PLAN-76 (P-9): a disciplinary block in force refuses the promotion by name.
        services.AddSingleton<IPromotionEligibilityCheck, ActiveSanctionCheck>();
        services.AddScoped<IHrCorePromotionFacts, HrCorePromotionFacts>();
        services.AddScoped<PromotionEligibilityService>();
        services.AddScoped<PromotionEligibilityEvaluator>();
        return services;
    }
}
