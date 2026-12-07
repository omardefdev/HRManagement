using HRManagement.ServiceDefaults;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-16: a message delivered twice (the same MessageId) is processed once: one inbox receipt and one user in Auth.Directory. PLAN-65:
/// the two counts read from auth_directory_db here, polled until the consumer has run and read again after a window (a second
/// delivery processed late would show), never taken from a script's exit code; new ids for each run.
/// </summary>
[Trait("Plan", "65")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class Ac16DuplicateMessageTests
{
    private const string Ac = "AC-16";
    private const string AuthDb = "auth_directory_db";

    [SkippableFact]
    public async Task Duplicate_IEmployeeCreated_single_auth_user_and_receipt()
    {
        AcceptanceEnv.RequireEnabled();
        var correlationId = Guid.NewGuid().ToString("D");
        var persona = AcceptanceHarness.RequirePersona("central-a");
        _ = await AcceptanceHarness.LoginAsync(persona);
        var recorder = new EvidenceRecorder(Ac, correlationId) { ScenarioKey = "16" };
        recorder.WriteMetadata("AC-16 one MessageId delivered twice: one inbox receipt, one Auth.Directory user", persona.Id);
        recorder.WriteScenarioSteps("""
            1. IEmployeeCreated published twice with one MessageId (new ids for this run) to Auth.Directory's queue.
            2. auth_directory_db, polled up to 60 s: IntegrationMessageReceipts of the MessageId and tenant, AuthUsers of the employee and tenant.
            3. Both are 1; read again 15 s later: still 1 (the second delivery made nothing).
            """);

        var messageId = Guid.NewGuid();
        var employeeId = Guid.NewGuid();
        var tenantId = AcceptanceSeedIds.AgencyAId;
        var receiptsSql = $"SELECT count(*) FROM \"IntegrationMessageReceipts\" WHERE \"MessageId\"='{messageId:D}' AND \"TenantId\"='{tenantId:D}';";
        var usersSql = $"SELECT count(*) FROM \"AuthUsers\" WHERE \"EmployeeId\"='{employeeId:D}' AND \"TenantId\"='{tenantId:D}';";
        var before = new { receipts = await V1Evidence.CountAsync(AuthDb, receiptsSql), users = await V1Evidence.CountAsync(AuthDb, usersSql) };
        recorder.WriteBefore(new { messageId, employeeId, tenantId, counts = before });

        await AcceptanceMessagingHelper.PublishEmployeeCreatedAsync(employeeId, tenantId, correlationId, messageId, duplicateCount: 2);

        var started = DateTime.UtcNow;
        long receipts, users;
        do
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            receipts = await V1Evidence.CountAsync(AuthDb, receiptsSql);
            users = await V1Evidence.CountAsync(AuthDb, usersSql);
        }
        while ((receipts == 0 || users == 0) && DateTime.UtcNow - started < TimeSpan.FromSeconds(60));
        var firstSeconds = (int)(DateTime.UtcNow - started).TotalSeconds;

        await Task.Delay(TimeSpan.FromSeconds(15));
        var receiptsLater = await V1Evidence.CountAsync(AuthDb, receiptsSql);
        var usersLater = await V1Evidence.CountAsync(AuthDb, usersSql);

        recorder.WriteScenarioDbChecks(new
        {
            source = "auth_directory_db (IntegrationMessageReceipts, AuthUsers)",
            before,
            afterTwoDeliveries = new { receipts, users, seconds = firstSeconds },
            fifteenSecondsLater = new { receipts = receiptsLater, users = usersLater }
        });

        Assert.Equal(0, before.receipts);
        Assert.Equal(0, before.users);
        Assert.Equal(1, receipts);
        Assert.Equal(1, users);
        Assert.Equal(1, receiptsLater);
        Assert.Equal(1, usersLater);
        recorder.WriteResult("Pass");
    }
}
