using HR.Health.Domain.Entities;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Web.Controllers;

/// <summary>
/// PLAN-78 (P-6, D-TBH-2): the medical committees. The director forms one; a clinician asks to join it from its page (the action checks the
/// clinical role itself: passing the clinical policy as an administrator does not make one); the director confirms each request with the
/// membership's days, names one chair among the confirmed, and may remove a member or change the chair. A removed member's row stays.
/// The pages are open to whoever passes the clinical policy and to the director; each write names its own policy.
/// </summary>
[Authorize(Policy = HrManagementPolicies.HrHealthCommitteeAccess)]
[OrgScopeCentralOnly("PLAN-78: the medical committees are the agency's occupational-health office's, central")]
public class MedicalCommitteesController(HealthDbContext db, TimeProvider clock) : Controller
{
    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(UtcNow, HrLocalTime.Zone));

    public async Task<IActionResult> Index()
    {
        var committees = await db.MedicalCommittees.AsNoTracking()
            .Include(c => c.Members)
            .OrderBy(c => c.ClosedAt != null)
            .ThenByDescending(c => c.FormedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync();
        ViewBag.Today = Today;
        ViewBag.IsDirector = HealthActor.IsDirector(User);
        return View(committees);
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var committee = await db.MedicalCommittees.AsNoTracking().Include(c => c.Members).FirstOrDefaultAsync(c => c.Id == id);
        if (committee is null) return NotFound();
        var me = HealthActor.Id(User);
        ViewBag.Today = Today;
        ViewBag.IsDirector = HealthActor.IsDirector(User);
        ViewBag.CanJoin = MedicalCommitteeRules.CheckJoin(committee, committee.Members, HealthActor.IsClinician(User), me) is null;
        return View(committee);
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthDirector)]
    public IActionResult Create() => View();

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthDirector)]
    public async Task<IActionResult> Create(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            TempData["Error"] = MedicalCommitteeRules.MissingNameMessage;
            return View();
        }

        var committee = new MedicalCommittee
        {
            Name = HealthPrivacyRules.Truncate(name.Trim(), MedicalCommittee.NameMaxLength)!,
            FormedBy = HealthActor.Id(User),
            FormedByName = HealthPrivacyRules.Truncate(HealthActor.Name(User), MedicalCommitteeMember.NameMaxLength),
            FormedAt = UtcNow
        };
        db.MedicalCommittees.Add(committee);
        await db.SaveChangesAsync();
        TempData["Success"] = "شُكّلت اللجنة الطبية: ينضم إليها الأطباء من صفحتها، ثم تثبّتهم وتسمّي رئيسها";
        return RedirectToAction(nameof(Details), new { id = committee.Id });
    }

    /// <summary>A clinician asks to join: his request is what proves he holds the clinical role.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthCommitteeAccess)]
    public async Task<IActionResult> RequestToJoin(Guid id)
    {
        var committee = await db.MedicalCommittees.Include(c => c.Members).FirstOrDefaultAsync(c => c.Id == id);
        if (committee is null) return NotFound();
        var me = HealthActor.Id(User);
        if (MedicalCommitteeRules.CheckJoin(committee, committee.Members, HealthActor.IsClinician(User), me) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        db.MedicalCommitteeMembers.Add(new MedicalCommitteeMember
        {
            TenantId = committee.TenantId,
            CommitteeId = id,
            UserId = me!.Value,
            UserName = HealthPrivacyRules.Truncate(HealthActor.Name(User), MedicalCommitteeMember.NameMaxLength),
            RequestedAt = UtcNow
        });
        return await SaveAsync(id, "سُجّل طلب انضمامك، وينتظر تثبيت المدير", MedicalCommitteeRules.AlreadyMemberMessage);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthDirector)]
    public async Task<IActionResult> Confirm(Guid id, Guid memberId, DateOnly? firstDay, DateOnly? lastDay)
    {
        var member = await db.MedicalCommitteeMembers.Include(m => m.Committee).FirstOrDefaultAsync(m => m.Id == memberId && m.CommitteeId == id);
        if (member is null) return NotFound();
        if (MedicalCommitteeRules.Confirm(member, firstDay ?? Today, lastDay, HealthActor.Id(User), HealthActor.Name(User), UtcNow,
                member.Committee?.ClosedAt is not null) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        return await SaveAsync(id, "ثُبّت العضو في اللجنة", ConcurrencyConflictMessages.StaleWrite);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthDirector)]
    public async Task<IActionResult> SetChair(Guid id, Guid memberId)
    {
        var committee = await db.MedicalCommittees.Include(c => c.Members).FirstOrDefaultAsync(c => c.Id == id);
        var chair = committee?.Members.FirstOrDefault(m => m.Id == memberId);
        if (committee is null || chair is null) return NotFound();
        if (MedicalCommitteeRules.SetChair(committee.Members, chair) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        // The committee's own row changes too, so two changes of its chair at once conflict on its token: one wins.
        committee.UpdatedAt = UtcNow;
        return await SaveAsync(id, "سُمّي رئيس اللجنة", ConcurrencyConflictMessages.StaleWrite);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthDirector)]
    public async Task<IActionResult> RemoveMember(Guid id, Guid memberId)
    {
        var member = await db.MedicalCommitteeMembers.FirstOrDefaultAsync(m => m.Id == memberId && m.CommitteeId == id);
        if (member is null) return NotFound();
        if (MedicalCommitteeRules.Remove(member, HealthActor.Id(User), HealthActor.Name(User), UtcNow) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        return await SaveAsync(id, "أُنهيت العضوية، ويبقى سجلها", ConcurrencyConflictMessages.StaleWrite);
    }

    private async Task<IActionResult> SaveAsync(Guid id, string success, string conflict)
    {
        try
        {
            await db.SaveChangesAsync();
            TempData["Success"] = success;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            TempData["Error"] = conflict;
        }

        return RedirectToAction(nameof(Details), new { id });
    }
}
