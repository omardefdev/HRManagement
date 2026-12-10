using HRManagement.SharedKernel.Entities;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.ServiceDefaults;

/// <summary>
/// INT-002: an inbox on a service's own DbContext. PLAN-69 (P-8): a receipt is read and written inside its message's agency (under
/// row-level security an empty agency sees and writes nothing), and only a unique violation counts as a duplicate — a refused row
/// is an error, never swallowed.
/// </summary>
public class DbContextIntegrationMessageInbox(DbContext db) : IIntegrationMessageInbox
{
    public async Task<bool> HasProcessedAsync(string messageId, string consumerType, CancellationToken cancellationToken = default)
    {
        var tenantId = IntegrationMessageInboxExtensions.ResolveInboxTenantId();
        return await db.HasReceiptAsync(messageId, consumerType, tenantId, cancellationToken);
    }

    public async Task TryRecordAsync(string messageId, string consumerType, CancellationToken cancellationToken = default)
    {
        var tenantId = IntegrationMessageInboxExtensions.ResolveInboxTenantId();
        db.StageReceipt(messageId, consumerType, tenantId);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IntegrationMessageInboxExtensions.IsUniqueViolation(ex))
        {
            // Duplicate race on redelivery.
        }
    }
}
