using HRManagement.ServiceDefaults.Messaging;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using System.Text.Json;
using HR.Core.Infrastructure.Services.Establishment;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Legal;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using EmploymentType = HRManagement.SharedKernel.Enums.EmploymentType;

namespace HR.Core.Infrastructure.Services.Recruitment;

/// <summary>HCM-029: justifications recorded with a hire (audited on the application, never with the national ids).</summary>
public sealed record HireClosureJustification(
    string? NationalIdMismatchReason = null,
    Guid? ActorUserId = null,
    string? EmploymentTypeChangeReason = null);

/// <summary>HCM-005: atomic hire closure — employee, position occupancy, requisition close, offer conversion.</summary>
public sealed class RecruitmentHireClosureService(
    HRCoreDbContext db,
    EstablishmentService establishmentService,
    IFundedPositionVersionService fundedPositionVersions,
    RequisitionCloseService requisitionCloseService,
    RecruitmentLegalSourceValidator legalSourceValidator,
    Legal.ServiceRegimeValidator serviceRegimeValidator,
    Legal.ServiceRegimeExceptionService serviceRegimeExceptionService,
    ReserveListService reserveList,
    IPublishEndpoint publish,
    IConfiguration configuration,
    ILogger<RecruitmentHireClosureService> logger)
{
    public Task<Employee> HireAndCreateEmployeeAsync(
        RecruitmentApplication app,
        string nationalId,
        string firstName,
        string? middleName,
        string lastName,
        DateTime birthDate,
        Gender gender,
        Guid? primaryOrgUnitId,
        DateOnly expectedStartDate,
        string employmentCategory,
        HireClosureJustification? justification = null,
        CancellationToken cancellationToken = default)
    {
        var fullName = $"{firstName} {middleName} {lastName}".Replace("  ", " ").Trim();
        var employee = new Employee
        {
            NationalId = nationalId,
            // HCM-029: set here as well so the duplicate check sees it; the PII interceptor recomputes the same value.
            NationalIdHash = HireNationalIdRules.HashOf(nationalId),
            FirstName = firstName,
            MiddleName = middleName,
            LastName = lastName,
            FullName = fullName,
            BirthDate = birthDate.AsUtc(),
            Gender = gender,
            PrimaryOrgUnitId = primaryOrgUnitId,
            HireDate = expectedStartDate.ToDateTime(TimeOnly.MinValue).AsUtc(),
            CurrentStatus = EmploymentStatus.PendingActivation
        };

        return ExecuteHireClosureAsync(
            app.Id,
            employee,
            linkExistingEmployeeId: null,
            expectedStartDate,
            employmentCategory,
            justification,
            cancellationToken);
    }

    public Task<Employee> HireExistingEmployeeAsync(
        RecruitmentApplication app,
        Guid hiredEmployeeId,
        DateOnly expectedStartDate,
        string employmentCategory,
        HireClosureJustification? justification = null,
        CancellationToken cancellationToken = default) =>
        ExecuteHireClosureAsync(
            app.Id,
            employeePayload: null,
            linkExistingEmployeeId: hiredEmployeeId,
            expectedStartDate,
            employmentCategory,
            justification,
            cancellationToken);

    /// <summary>
    /// HCM-029 (A4): any failure leaves nothing behind — the transaction rolls back on dispose and the change tracker is
    /// cleared, so the employee and the outbox rows added by <see cref="IPublishEndpoint"/> are never saved by a later
    /// <c>SaveChanges</c> in the same scope. Save failures are mapped to <see cref="HireClosureException"/>.
    /// </summary>
    private async Task<Employee> ExecuteHireClosureAsync(
        Guid applicationId,
        Employee? employeePayload,
        Guid? linkExistingEmployeeId,
        DateOnly expectedStartDate,
        string employmentCategory,
        HireClosureJustification? justification,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ExecuteHireClosureCoreAsync(
                applicationId,
                employeePayload,
                linkExistingEmployeeId,
                expectedStartDate,
                employmentCategory,
                justification,
                cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            db.ChangeTracker.Clear();
            var mapped = HireClosureException.FromSaveFailure(ex);
            if (mapped is null)
                throw;
            logger.LogWarning(ex, "Hire closure for application {ApplicationId} failed: {Kind}", applicationId, mapped.Kind);
            throw mapped;
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }

    private async Task<Employee> ExecuteHireClosureCoreAsync(
        Guid applicationId,
        Employee? employeePayload,
        Guid? linkExistingEmployeeId,
        DateOnly expectedStartDate,
        string employmentCategory,
        HireClosureJustification? justification,
        CancellationToken cancellationToken)
    {
        // HCM-029 (B): the category is a domain EmploymentType (legacy codes mapped, INTERNSHIP refused).
        if (!HireEmploymentTypeRules.TryResolve(employmentCategory, out var employmentType, out var employmentTypeError))
            throw new HireClosureException(HireClosureErrorKind.InvalidState, employmentTypeError!);
        var defaultEmploymentType = configuration.GetValue(RecruitmentOptions.DefaultEmploymentTypeKey, EmploymentType.Permanent);
        if (HireEmploymentTypeRules.RequiresChangeReason(employmentType, defaultEmploymentType)
            && !HireEmploymentTypeRules.IsValidChangeReason(justification?.EmploymentTypeChangeReason))
            throw new HireClosureException(HireClosureErrorKind.InvalidState, HireEmploymentTypeRules.ChangeReasonRequiredMessage);

        var legacyWithoutOffer = configuration.GetValue("Recruitment:LegacyHireWithoutOffer", false);
        var rejectSiblings = configuration.GetValue("Recruitment:RejectSiblingApplicationsOnHire", true);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var app = await db.RecruitmentApplications
            .Include(a => a.Requisition)
                .ThenInclude(r => r!.FundedPosition)
                    .ThenInclude(p => p!.JobCatalogEntry)
            .Include(a => a.Requisition)
                .ThenInclude(r => r!.PublicJobPosting)
            .Include(a => a.ActiveOfferLetter)
            .Include(a => a.SourceInternalApplication)
                .ThenInclude(i => i!.Employee)
            .FirstOrDefaultAsync(a => a.Id == applicationId, cancellationToken)
            ?? throw new InvalidOperationException("طلب التوظيف غير موجود.");

        if (app.Status == RecruitmentApplicationStatus.Hired && app.HiredEmployeeId is Guid hiredId)
        {
            if (linkExistingEmployeeId is Guid linkId && linkId == hiredId)
            {
                return await db.Employees.FirstAsync(e => e.Id == hiredId, cancellationToken);
            }

            throw new InvalidOperationException("طلب معيّن مسبقاً.");
        }

        var appealError = await RecruitmentHireAppealGuard.ValidateAsync(
            db,
            app.RequisitionId,
            configuration.GetValue("Recruitment:BlockHireOnPendingAppeal", true),
            cancellationToken);
        if (appealError is not null)
            throw new InvalidOperationException(appealError);

        var offer = app.ActiveOfferLetter;
        // HCM-031 (J10): competition applications always need an accepted offer.
        var requiresOffer = !legacyWithoutOffer || app.RequisitionId is not null || app.CompetitionId is not null;

        if (requiresOffer)
        {
            if (app.Status != RecruitmentApplicationStatus.OfferAccepted)
                throw new InvalidOperationException("يمكن التعيين فقط بعد قبول خطاب العرض.");

            if (offer is null || offer.Status != OfferStatus.Accepted)
                throw new InvalidOperationException("يجب قبول خطاب العرض قبل التعيين.");

            if (offer.IsConvertedToEmployee)
                throw new InvalidOperationException("تم تحويل هذا العرض سابقاً.");

            var legalError = await legalSourceValidator.ValidateRequiredAsync(
                offer.LegalSourceId,
                RecruitmentLegalSourceRules.RequiredOnHireMessage,
                cancellationToken);
            if (legalError is not null)
                throw new InvalidOperationException(legalError);

            if (!RecruitmentLegalSourceRules.LineageMatches(app.Requisition?.LegalSourceId, offer.LegalSourceId))
                throw new InvalidOperationException(RecruitmentLegalSourceRules.LineageMismatchMessage);
        }
        else if (app.Status != RecruitmentApplicationStatus.Shortlisted)
        {
            throw new InvalidOperationException("لا يمكن التعيين في الحالة الحالية.");
        }

        Employee employee;
        Guid? previousOrgUnitId = null;
        EmploymentStatus? rehiredFrom = null;
        var isInternalMobility = app.SourceInternalApplicationId.HasValue;

        if (linkExistingEmployeeId is Guid existingId)
        {
            employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == existingId, cancellationToken)
                ?? throw new InvalidOperationException("الموظف المحدد غير موجود في النواة.");
            RecordNationalIdMismatch(app, HireNationalIdRules.EmployeeHash(employee), "LinkExisting", justification);
            // PLAN-63 (§4, G-SEP-14): a leaver comes back by rule — his eligibility, a review where it is needed — to PendingActivation.
            rehiredFrom = Rehire(employee, app, justification);
        }
        else if (isInternalMobility && app.SourceInternalApplication?.EmployeeId is Guid internalEmployeeId)
        {
            employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == internalEmployeeId, cancellationToken)
                ?? throw new InvalidOperationException("الموظف المتقدّم داخلياً غير موجود.");
        }
        else
        {
            employee = employeePayload
                ?? throw new InvalidOperationException("بيانات الموظف الجديد مطلوبة.");

            // HCM-029 (A3): a person already on file is linked, never re-created (the unique NationalIdHash index
            // would refuse it anyway — that race is mapped in ExecuteHireClosureAsync).
            if (await new HirePersonMatchService(db).FindByNationalIdAsync(employee.NationalId, cancellationToken) is not null)
                throw new HireClosureException(HireClosureErrorKind.DuplicatePerson, HireClosureException.DuplicatePersonMessage);

            RecordNationalIdMismatch(app, HireNationalIdRules.HashOf(employee.NationalId), "CreateNew", justification);
            db.Employees.Add(employee);
            await db.SaveChangesAsync(cancellationToken);
        }

        if (isInternalMobility)
        {
            previousOrgUnitId = employee.PrimaryOrgUnitId;
            var previousPosition = await db.FundedPositions
                .FirstOrDefaultAsync(p => p.OccupantEmployeeId == employee.Id, cancellationToken);
            if (previousPosition is not null)
            {
                var vacate = establishmentService.VacatePosition(previousPosition);
                if (!vacate.Success)
                    throw new InvalidOperationException(vacate.Error ?? "تعذر إخلاء المنصب السابق.");
                await fundedPositionVersions.AppendFromPositionAsync(
                    previousPosition,
                    EstablishmentOperationType.Vacated,
                    DateTime.UtcNow,
                    ct: cancellationToken);
            }
        }

        var requisition = app.Requisition;
        var position = requisition?.FundedPosition;
        var orgUnitId = employee.PrimaryOrgUnitId ?? position?.OrgUnitId;

        if (position is not null)
        {
            if (position.Status != FundedPositionStatus.Vacant)
                throw new HireClosureException(HireClosureErrorKind.PositionNotVacant, HireClosureException.PositionNotVacantMessage);

            var assignResult = establishmentService.AssignEmployee(position, employee.Id);
            if (!assignResult.Success)
                throw new InvalidOperationException(assignResult.Error ?? "تعذر شغل المنصب الممول.");

            await fundedPositionVersions.AppendFromPositionAsync(
                position,
                EstablishmentOperationType.Occupied,
                DateTime.UtcNow,
                ct: cancellationToken);
        }

        if (!employee.PrimaryOrgUnitId.HasValue && orgUnitId is Guid resolvedOrg)
            employee.PrimaryOrgUnitId = resolvedOrg;

        var positionTitle = ResolvePositionTitle(app, position);
        await SeedEmployeeSideEffectsAsync(employee, positionTitle, orgUnitId, offer, employmentType, cancellationToken,
            rehireStart: rehiredFrom is not null ? expectedStartDate : null);
        RecordEmploymentTypeChange(app, employmentType, defaultEmploymentType, justification);

        app.Status = RecruitmentApplicationStatus.Hired;
        app.HiredEmployeeId = employee.Id;
        app.ReviewedAt = DateTime.UtcNow;

        if (offer is not null)
            offer.IsConvertedToEmployee = true;

        // HCM-032 (PLAN-32): a hire that fills the last vacancy closes the requisition → aggregate event on the outbox.
        var requisitionClosed = false;
        if (requisition is not null)
        {
            requisitionCloseService.DecrementVacancy(requisition);
            requisitionClosed = requisitionCloseService.TryClose(requisition);
            requisitionCloseService.UnpublishPosting(requisition.PublicJobPosting);
            requisitionCloseService.CloseInternalVacancy(requisition.InternalVacancy);
            if (requisition.InternalVacancyId is null)
            {
                var linkedVacancy = await db.InternalVacancies
                    .FirstOrDefaultAsync(v => v.RequisitionId == requisition.Id, cancellationToken);
                requisitionCloseService.CloseInternalVacancy(linkedVacancy);
            }
        }

        if (rejectSiblings && app.RequisitionId is Guid requisitionId)
            await RejectSiblingApplicationsAsync(requisitionId, app.Id, cancellationToken);

        await PublishHireEventsAsync(
            employee,
            app,
            requisition,
            position,
            offer,
            expectedStartDate,
            employmentType,
            isInternalMobility,
            previousOrgUnitId,
            orgUnitId,
            cancellationToken,
            rehiredFrom);
        if (requisitionClosed)
            await Analytics.RecruitmentRequisitionClosedEvent.StageAsync(db, publish, requisition!, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return employee;
    }

    /// <summary>
    /// PLAN-63 (§4): the link of an employee in a terminal status is a rehire — refused with its reason (Deceased, ineligible, a review
    /// missing, or the review's approver being the hirer), else the move to PendingActivation (source Rehire) with its history row and an
    /// audit entry. The previous episode (its separation record, its settlement) is never touched here. Null when this is no rehire.
    /// </summary>
    private EmploymentStatus? Rehire(Employee employee, RecruitmentApplication app, HireClosureJustification? justification)
    {
        if (!RehireRules.IsRehire(employee))
            return null;
        var refusal = RehireRules.RefusalFor(employee, justification?.ActorUserId);
        if (refusal is not null)
            throw new HireClosureException(HireClosureErrorKind.InvalidState, refusal);

        var from = employee.CurrentStatus;
        var history = new List<EmploymentStatusHistory>();
        var (ok, error) = EmployeeLifecycleService.Rehire(employee, "إعادة تعيين من طلب توظيف", justification?.ActorUserId, history);
        if (!ok)
            throw new HireClosureException(HireClosureErrorKind.InvalidState, error ?? EmployeeLifecycleService.RehireRefusedMessage(from));
        db.EmploymentStatusHistories.AddRange(history);
        db.AuditLogs.Add(new HRManagement.SharedKernel.Entities.EntityAuditLog
        {
            EntityType = nameof(Employee),
            EntityId = employee.Id,
            Action = "Rehire",
            UserId = justification?.ActorUserId,
            ChangedFields = JsonSerializer.Serialize(new
            {
                from = from.ToString(),
                to = EmploymentStatus.PendingActivation.ToString(),
                eligibility = RehireRules.EffectiveEligibility(employee).ToString(),
                lastSeparationRecordId = employee.LastSeparationRecordId,
                lastSeparationType = employee.LastSeparationType,
                reviewApproverId = employee.RehireApproverId,
                applicationId = app.Id
            })
        });
        logger.LogInformation("Hire closure: employee {EmployeeId} rehired from {Status}.", employee.Id, from);
        return from;
    }

    private static string ResolvePositionTitle(RecruitmentApplication app, FundedPosition? position)
    {
        if (!string.IsNullOrWhiteSpace(app.Requisition?.JobTitle))
            return app.Requisition.JobTitle;

        if (!string.IsNullOrWhiteSpace(position?.JobCatalogEntry?.TitleAr))
            return position.JobCatalogEntry.TitleAr;

        return string.IsNullOrWhiteSpace(app.AppliedPosition) ? "تعيين من التوظيف" : app.AppliedPosition;
    }

    /// <summary>
    /// HCM-029 (A3): the entered (or linked) national id must match the application's, or carry a reason. The audit
    /// entry records the fact, the mode and the reason — never the national ids.
    /// </summary>
    private void RecordNationalIdMismatch(
        RecruitmentApplication app,
        string? hireHash,
        string mode,
        HireClosureJustification? justification)
    {
        if (!HireNationalIdRules.Differs(HireNationalIdRules.ApplicationHash(app), hireHash))
            return;

        var reason = justification?.NationalIdMismatchReason;
        if (!HireNationalIdRules.IsValidMismatchReason(reason))
            throw new HireClosureException(HireClosureErrorKind.InvalidState, HireNationalIdRules.MismatchReasonRequiredMessage);

        db.AuditLogs.Add(new HRManagement.SharedKernel.Entities.EntityAuditLog
        {
            EntityType = nameof(RecruitmentApplication),
            EntityId = app.Id,
            Action = HireNationalIdRules.MismatchAuditAction,
            UserId = justification?.ActorUserId,
            ChangedFields = JsonSerializer.Serialize(new { mode, nationalIdMismatch = true, reason = reason!.Trim() })
        });
    }

    private void RecordEmploymentTypeChange(
        RecruitmentApplication app,
        EmploymentType chosen,
        EmploymentType defaultType,
        HireClosureJustification? justification)
    {
        if (!HireEmploymentTypeRules.RequiresChangeReason(chosen, defaultType))
            return;

        db.AuditLogs.Add(new HRManagement.SharedKernel.Entities.EntityAuditLog
        {
            EntityType = nameof(RecruitmentApplication),
            EntityId = app.Id,
            Action = HireEmploymentTypeRules.ChangeAuditAction,
            UserId = justification?.ActorUserId,
            ChangedFields = JsonSerializer.Serialize(new
            {
                defaultType = defaultType.ToString(),
                chosenType = chosen.ToString(),
                reason = justification!.EmploymentTypeChangeReason!.Trim()
            })
        });
    }

    private async Task SeedEmployeeSideEffectsAsync(
        Employee employee,
        string positionTitle,
        Guid? defaultOrgUnitId,
        OfferLetter? offer,
        EmploymentType employmentType,
        CancellationToken cancellationToken,
        DateOnly? rehireStart = null)
    {
        if (!employee.PrimaryOrgUnitId.HasValue && defaultOrgUnitId.HasValue)
            employee.PrimaryOrgUnitId = defaultOrgUnitId;

        // A rehire wrote its own status row (old → PendingActivation).
        if (rehireStart is null)
        {
            db.EmploymentStatusHistories.Add(new EmploymentStatusHistory
            {
                EmployeeId = employee.Id,
                NewStatus = employee.CurrentStatus.ToString(),
                ChangedAt = DateTime.UtcNow,
                Reason = "تعيين من طلب توظيف"
            });
        }

        // PLAN-63 (§4): a rehire opens a new episode — its own pending record from the new start, which the hire's completion activates
        // (HireCaseCompletedDiwanConsumer) — and leaves the previous episode's records as they are.
        if (rehireStart is not null || !await db.EmploymentRecords.AnyAsync(e => e.EmployeeId == employee.Id, cancellationToken))
        {
            string? legalRegimeId = null;
            if (!string.IsNullOrWhiteSpace(offer?.LegalSourceId))
            {
                legalRegimeId = LegalSourceToRegimeMapper.MapOfferToRegime(offer.LegalSourceId);
                if (legalRegimeId is not null)
                {
                    var regimeError = await serviceRegimeValidator.ValidateAssignableAsync(legalRegimeId, cancellationToken);
                    if (regimeError is not null)
                        throw new HireClosureException(HireClosureErrorKind.Legal, regimeError);
                }
                else
                {
                    logger.LogInformation(
                        "Hire for employee {EmployeeId}: no SYR-003 regime mapping for legal source {LegalSourceId}",
                        employee.Id,
                        offer.LegalSourceId);
                }
            }

            db.EmploymentRecords.Add(new EmploymentRecord
            {
                EmployeeId = employee.Id,
                PositionTitle = string.IsNullOrWhiteSpace(positionTitle) ? "تعيين من التوظيف" : positionTitle,
                StartDate = rehireStart?.ToDateTime(TimeOnly.MinValue).AsUtc() ?? (employee.HireDate ?? DateTime.UtcNow.Date).AsUtc(),
                EmploymentType = employmentType,
                Status = EmploymentStatus.PendingActivation.ToString(),
                Notes = "سجل وظيفي أولي — بانتظار استكمال معالج التعيين",
                LegalRegimeId = legalRegimeId
            });

            var employmentRecord = db.EmploymentRecords.Local
                .LastOrDefault(r => r.EmployeeId == employee.Id);

            if (ServiceRegimeExceptionRules.ShouldEnqueueOnHire(legalRegimeId))
            {
                await serviceRegimeExceptionService.EnqueueIfUnclassifiedAsync(
                    employee,
                    employmentRecord,
                    ServiceRegimeExceptionSource.Hire,
                    offer?.LegalSourceId,
                    legalRegimeId,
                    cancellationToken);
            }
        }
    }

    /// <summary>
    /// HCM-027 (F2): Ranked siblings move to the reserve list (Recruitment:ReserveValidityMonths); other
    /// non-terminal siblings are Rejected; ReserveListed siblings keep their reserve date.
    /// </summary>
    private Task RejectSiblingApplicationsAsync(
        Guid requisitionId,
        Guid winnerApplicationId,
        CancellationToken cancellationToken) =>
        reserveList.MoveSiblingsToReserveAsync(requisitionId, winnerApplicationId, DateTime.UtcNow, cancellationToken);

    [StagesOutboxMessages]
    private async Task PublishHireEventsAsync(
        Employee employee,
        RecruitmentApplication app,
        RecruitmentRequisition? requisition,
        FundedPosition? position,
        OfferLetter? offer,
        DateOnly expectedStartDate,
        EmploymentType employmentType,
        bool isInternalMobility,
        Guid? fromOrgUnitId,
        Guid? toOrgUnitId,
        CancellationToken cancellationToken,
        EmploymentStatus? rehiredFrom = null)
    {
        var correlationId = CorrelationIdFlow.Get() ?? Guid.NewGuid().ToString();

        // PLAN-63 (§4): the rehire's status change — Auth.Directory enables the login a separation disabled, with the default role only.
        if (rehiredFrom is EmploymentStatus from)
        {
            await publish.Publish<IEmployeeStatusChanged>(new
            {
                EmployeeId = employee.Id,
                OldStatus = from.ToString(),
                NewStatus = EmploymentStatus.PendingActivation.ToString(),
                Reason = "إعادة تعيين",
                ChangedAt = DateTime.UtcNow,
                CorrelationId = correlationId,
                TenantId = employee.TenantId
            }, cancellationToken);
        }

        if (!isInternalMobility)
        {
            // HCM-029: the record added by SeedEmployeeSideEffectsAsync is not saved yet, so read the tracked one first
            // (the database query alone returned null for a new hire).
            var legalRegimeId = db.EmploymentRecords.Local
                .Where(r => r.EmployeeId == employee.Id)
                .OrderByDescending(r => r.StartDate)
                .Select(r => r.LegalRegimeId)
                .FirstOrDefault()
                ?? await db.EmploymentRecords.AsNoTracking()
                    .Where(r => r.EmployeeId == employee.Id)
                    .OrderByDescending(r => r.StartDate)
                    .Select(r => r.LegalRegimeId)
                    .FirstOrDefaultAsync(cancellationToken);
            var payrollRegimeCode = ServiceRegimeToPayrollMapper.MapToPayrollCode(legalRegimeId);

            // HCM-029 (C2): v4 carries the approved offer terms (HR.Contracts → contract → IContractActivated → Payroll).
            await publish.Publish<ICandidateAccepted>(new
            {
                EmployeeId = employee.Id,
                EmploymentCategory = employmentType.ToString(),
                ExpectedStartDate = expectedStartDate.ToDateTime(TimeOnly.MinValue),
                FullName = app.ApplicantFullName,
                SourceSystem = "HR.Core",
                CorrelationId = correlationId,
                TenantId = employee.TenantId,
                RecruitmentApplicationId = app.Id,
                RequisitionId = app.RequisitionId ?? requisition?.Id,
                FundedPositionId = position?.Id ?? offer?.FundedPositionId,
                OfferLetterId = offer?.Id,
                OfferedSalary = offer?.OfferedSalary,
                GradeCode = offer?.GradeCode ?? position?.GradeCode,
                LegalRegimeId = legalRegimeId,
                PayrollRegimeCode = payrollRegimeCode,
                EmploymentType = employmentType.ToString(),
                PositionCode = position?.PositionCode,
                OrgUnitId = position?.OrgUnitId ?? employee.PrimaryOrgUnitId,
                IsInternalMobility = false,
                SchemaVersion = 4
            }, cancellationToken);

            await publish.Publish<IEmployeeCreated>(new
            {
                EmployeeId = employee.Id,
                employee.FullName,
                NationalIdHash = PiiMask.Sha256Hex(employee.NationalId),
                EmploymentType = employmentType.ToString(),
                TenantId = employee.TenantId,
                PrimaryOrgUnitId = employee.PrimaryOrgUnitId,
                CorrelationId = correlationId,
                FundedPositionId = position?.Id ?? offer?.FundedPositionId,
                PositionCode = position?.PositionCode,
                LegalRegimeId = legalRegimeId,
                PayrollRegimeCode = payrollRegimeCode,
                // PLAN-71 (schema 7): the appointment's start — a new employee's hire date, and a rehire's new start (his hire date stays
                // the first one).
                ServiceStartDate = expectedStartDate,
                SchemaVersion = 7
            }, cancellationToken);
        }
        else
        {
            // HCM-029 (C2): no ICandidateAccepted for internal mobility — its only consumer (HR.Contracts) opens an
            // Appointment, which is wrong for an existing employee.
            // PLAN-29 session 2: HR.Contracts also ignores IsInternalMobility (defence in depth)
            await publish.Publish<IInternalPlacementCompleted>(new
            {
                EmployeeId = employee.Id,
                RecruitmentApplicationId = app.Id,
                RequisitionId = app.RequisitionId ?? requisition?.Id,
                FundedPositionId = position?.Id ?? offer?.FundedPositionId,
                FromOrgUnitId = fromOrgUnitId,
                ToOrgUnitId = toOrgUnitId ?? employee.PrimaryOrgUnitId ?? position?.OrgUnitId,
                TenantId = employee.TenantId,
                CorrelationId = correlationId
            }, cancellationToken);
        }
    }
}
