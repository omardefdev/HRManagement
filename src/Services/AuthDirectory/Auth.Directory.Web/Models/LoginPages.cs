using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Services;
using HRManagement.SharedKernel.ViewModels;

namespace Auth.Directory.Web.Models;

/// <summary>PLAN-82 (P-9): «المستخدمون». The failed provisionings are the last ones; the filter shows them all.</summary>
public sealed record LoginListPage(
    LoginFilter Filter,
    PaginatedList<LoginLine> Logins,
    string? UnitName,
    IReadOnlyList<Role> Roles,
    IReadOnlyList<AuthUser> LastFailed,
    int Failed,
    IReadOnlyList<IdentityAttentionItem> NeedsAttention);

public sealed record ProvisioningBatchListPage(ProvisioningBatchFilter Filter, PaginatedList<ProvisioningBatchLine> Batches);

public sealed record ProvisioningBatchPage(ProvisioningBatchLine Batch, LoginFilter Filter, PaginatedList<LoginLine> Logins, string? UnitName);

/// <summary>What is about to be provisioned, said before it starts.</summary>
public sealed record ProvisioningConfirmPage(LoginChoice Choice, int Chosen, int Count, string? UnitName);

public sealed record LoginCardsConfirmPage(IReadOnlyList<LoginLine> Logins);

public sealed record LoginCardsPage(LoginCardsIssued Issued, string? SystemAddress);
