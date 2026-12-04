using Auth.Directory.Infrastructure.Consumers;
using Auth.Directory.Infrastructure.Services;
using HRManagement.MessageContracts.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace HRManagement.UnitTests;

public class SeparationCompletedConsumerTests
{
    /// <summary>
    /// The Auth.Directory safety net disables the leaver in Keycloak and locally. PLAN-62: through the cut-off (the user disabled, his
    /// roles taken, the confirmation saved), and only for a login whose cut-off Keycloak has not confirmed; the event is version 3.
    /// </summary>
    [Fact]
    public async Task Consume_disables_user_and_calls_keycloak_disable()
    {
        using var rig = new Sep062IdentityLeaverServiceTests.Rig();
        var employeeId = Guid.NewGuid();
        var kcUser = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(employeeId), employeeId, true, "hr-employee");
        var login = await rig.LoginAsync(employeeId, kcUser.Id);

        var consumer = new SeparationCompletedConsumer(rig.Db, rig.Leaver, Mock.Of<ILogger<SeparationCompletedConsumer>>());

        var message = new Mock<ISeparationCompleted>();
        message.Setup(m => m.EmployeeId).Returns(employeeId);
        message.Setup(m => m.SeparationType).Returns("Resignation");
        message.Setup(m => m.EffectiveDate).Returns(DateTime.UtcNow.Date);
        message.Setup(m => m.SeparationRecordId).Returns(Guid.NewGuid());
        message.Setup(m => m.SchemaVersion).Returns(3);

        var context = Mock.Of<ConsumeContext<ISeparationCompleted>>(c =>
            c.Message == message.Object && c.CancellationToken == CancellationToken.None);

        await consumer.Consume(context);

        var updated = await rig.CommittedAsync(login.Id);
        Assert.False(updated.IsActive);
        Assert.NotNull(updated.IdpDisabledAt);
        Assert.False(kcUser.Enabled);
        Assert.Single(rig.Kc.Calls, c => c.StartsWith($"PUT /admin/realms/hrmanagement/users/{kcUser.Id}", StringComparison.Ordinal));
    }
}
