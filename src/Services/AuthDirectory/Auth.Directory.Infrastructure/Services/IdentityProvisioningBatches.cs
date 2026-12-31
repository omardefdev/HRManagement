using System.ComponentModel.DataAnnotations;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.SharedKernel.ViewModels;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Auth.Directory.Infrastructure.Services;

public enum ProvisioningBatchState
{
    [Display(Name = "جارية")]
    Running,

    [Display(Name = "فيها حالات فشل")]
    WithFailures,

    [Display(Name = "اكتملت")]
    Finished
}

public sealed class ProvisioningBatchFilter : SearchFilterBase
{
    [Display(Name = "الحالة")]
    public ProvisioningBatchState? State { get; set; }
}

/// <summary>A batch and where its logins stand now. <see cref="Moved"/>: a later batch asked for them again.</summary>
public sealed record ProvisioningBatchLine(IdentityProvisioningBatch Batch, int Succeeded, int Waiting, int Failed)
{
    public int Moved => Math.Max(0, Batch.Requested - Succeeded - Waiting - Failed);

    public ProvisioningBatchState State =>
        Waiting > 0 ? ProvisioningBatchState.Running : Failed > 0 ? ProvisioningBatchState.WithFailures : ProvisioningBatchState.Finished;
}

/// <summary>A batch that was started, or why it was not.</summary>
public sealed record ProvisioningStart(Guid? BatchId, int Count, string? Refusal);

/// <summary>
/// PLAN-82 (P-9): «تزويد الحسابات» — the logins an officer chose, or all his filter found, get their Keycloak users. One batch row, and one
/// message for each login, in one save. A login goes from deferred or failed to waiting by one statement, so two batches started together
/// share nothing.
/// </summary>
public sealed class IdentityProvisioningBatches(AuthDirectoryDbContext db, IPublishEndpoint publish, IConfiguration configuration)
{
    public const string SyncOffMessage = "المزامنة مع Keycloak معطّلة";
    public const string NobodyMessage = "تعذّر تحديد هوية المستخدم من جلسته.";
    public const string NothingMessage = "لا حساب يحتاج تزويداً في ما اخترت: يُزوَّد الحساب المؤجَّل أو الذي فشل تزويده، النشط غير المقطوع.";

    public static Task<int> CountAsync(IQueryable<AuthUser> chosen, CancellationToken ct) => chosen.CountAsync(LoginDirectory.Provisionable, ct);

    public async Task<ProvisioningStart> StartAsync(IQueryable<AuthUser> chosen, Guid? user, CancellationToken ct)
    {
        if (Refusal(user) is { } refusal)
            return new ProvisioningStart(null, 0, refusal);
        return await OutboxUnitOfWork.ExecuteAsync(db, async token =>
        {
            var batch = new IdentityProvisioningBatch { Id = Guid.NewGuid(), RequestedBy = user!.Value };
            batch.Requested = await AskAsync(chosen, batch.Id, token);
            if (batch.Requested == 0)
                return new ProvisioningStart(null, 0, NothingMessage);
            db.IdentityProvisioningBatches.Add(batch);
            await db.SaveChangesAsync(token);
            return new ProvisioningStart(batch.Id, batch.Requested, null);
        }, ct);
    }

    /// <summary>«إعادة الفاشلة»: the failed logins of a batch, asked for again in the same one.</summary>
    public async Task<ProvisioningStart> RetryFailedAsync(Guid batchId, Guid? user, CancellationToken ct)
    {
        if (Refusal(user) is { } refusal)
            return new ProvisioningStart(batchId, 0, refusal);
        return await OutboxUnitOfWork.ExecuteAsync(db, async token =>
        {
            var asked = await AskAsync(db.AuthUsers.Where(u => u.IdpProvisioningBatchId == batchId
                && u.IdpProvisioningStatus == IdpProvisioningStatuses.Failed), batchId, token);
            await db.SaveChangesAsync(token);
            return new ProvisioningStart(batchId, asked, asked == 0 ? NothingMessage : null);
        }, ct);
    }

    public async Task<PaginatedList<ProvisioningBatchLine>> ListAsync(ProvisioningBatchFilter filter, CancellationToken ct)
    {
        var batches = db.IdentityProvisioningBatches.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
        {
            var found = await new LoginDirectory(db).FindAsync(new LoginFilter { SearchTerm = filter.SearchTerm }, ct);
            batches = batches.Where(b => found.Any(u => u.IdpProvisioningBatchId == b.Id));
        }

        const string waiting = IdpProvisioningStatuses.Pending, failed = IdpProvisioningStatuses.Failed;
        batches = filter.State switch
        {
            ProvisioningBatchState.Running => batches.Where(b => db.AuthUsers.Any(u => u.IdpProvisioningBatchId == b.Id && u.IdpProvisioningStatus == waiting)),
            ProvisioningBatchState.WithFailures => batches.Where(b => db.AuthUsers.Any(u => u.IdpProvisioningBatchId == b.Id && u.IdpProvisioningStatus == failed)
                && !db.AuthUsers.Any(u => u.IdpProvisioningBatchId == b.Id && u.IdpProvisioningStatus == waiting)),
            ProvisioningBatchState.Finished => batches.Where(b => !db.AuthUsers.Any(u => u.IdpProvisioningBatchId == b.Id
                && (u.IdpProvisioningStatus == waiting || u.IdpProvisioningStatus == failed))),
            _ => batches
        };
        var page = await batches.OrderByDescending(b => b.CreatedAt).ThenBy(b => b.Id).ToPaginatedListAsync(filter, ct);
        return new PaginatedList<ProvisioningBatchLine>(await CountedAsync(page.Items, ct), page.TotalCount, page.PageIndex, page.PageSize);
    }

    public async Task<ProvisioningBatchLine?> FindAsync(Guid id, CancellationToken ct) =>
        (await CountedAsync(await db.IdentityProvisioningBatches.AsNoTracking().Where(b => b.Id == id).ToListAsync(ct), ct)).SingleOrDefault();

    private string? Refusal(Guid? user) =>
        user is null ? NobodyMessage : DirectorySyncSettings.Enabled(configuration) ? null : SyncOffMessage;

    /// <summary>The chosen logins that need it start to wait, and a message is staged for each. The caller saves.</summary>
    [StagesOutboxMessages]
    private async Task<int> AskAsync(IQueryable<AuthUser> chosen, Guid batchId, CancellationToken ct)
    {
        await chosen.Where(LoginDirectory.Provisionable).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.IdpProvisioningStatus, IdpProvisioningStatuses.Pending)
            .SetProperty(u => u.IdpProvisioningError, (string?)null)
            .SetProperty(u => u.IdpProvisioningBatchId, batchId)
            .SetProperty(u => u.UpdatedAt, DateTime.UtcNow), ct);
        var asked = await db.AuthUsers.AsNoTracking()
            .Where(u => u.IdpProvisioningBatchId == batchId && u.IdpProvisioningStatus == IdpProvisioningStatuses.Pending)
            .OrderBy(u => u.Username).Select(u => new { u.Id, u.TenantId }).ToListAsync(ct);
        foreach (var login in asked)
            await publish.Publish<IIdentityProvisionRequested>(new { LoginId = login.Id, BatchId = (Guid?)batchId, TenantId = (Guid?)login.TenantId }, ct);
        return asked.Count;
    }

    private async Task<IReadOnlyList<ProvisioningBatchLine>> CountedAsync(IReadOnlyList<IdentityProvisioningBatch> batches, CancellationToken ct)
    {
        var ids = batches.Select(b => (Guid?)b.Id).ToArray();
        var counts = (await db.AuthUsers.AsNoTracking().Where(u => ids.Contains(u.IdpProvisioningBatchId))
                .GroupBy(u => new { u.IdpProvisioningBatchId, u.IdpProvisioningStatus })
                .Select(g => new { g.Key.IdpProvisioningBatchId, g.Key.IdpProvisioningStatus, Count = g.Count() }).ToListAsync(ct))
            .ToLookup(c => c.IdpProvisioningBatchId);
        int Of(Guid batch, string status) => counts[batch].Where(c => c.IdpProvisioningStatus == status).Sum(c => c.Count);
        return [.. batches.Select(b => new ProvisioningBatchLine(b, Of(b.Id, IdpProvisioningStatuses.Succeeded),
            Of(b.Id, IdpProvisioningStatuses.Pending), Of(b.Id, IdpProvisioningStatuses.Failed)))];
    }
}
