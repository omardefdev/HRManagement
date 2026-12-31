using System.Collections.Concurrent;
using System.Net;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using Auth.Directory.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-82 (P-9): a login card — who gets one (a provisioned login that never had a password of its own), who is refused by name, and that the
/// password is in the answer and nowhere else.
/// </summary>
public sealed class Ops082LoginCardTests : IDisposable
{
    private const string Officer = "officer-82";
    private static readonly Guid Agency = Guid.NewGuid();

    private readonly Sep062FakeKeycloak _kc = new();
    private readonly AuthDirectoryDbContext _db = new(new DbContextOptionsBuilder<AuthDirectoryDbContext>()
        .UseInMemoryDatabase("ops082-cards-" + Guid.NewGuid().ToString("N")).Options);
    private readonly RecordingLogger _log = new();
    private int _number = 1_000_000;

    public void Dispose() => _db.Dispose();

    private sealed class RecordingLogger : ILogger<KeycloakUserProvisioningService>
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Enqueue(formatter(state, exception) + exception);
    }

    private LoginCards Cards(IConfiguration? configuration = null)
    {
        configuration ??= Sep062FakeKeycloak.Configuration();
        return new LoginCards(_db, new KeycloakUserProvisioningService(new HttpClient(_kc, disposeHandler: false), configuration, _log), configuration);
    }

    /// <summary>A provisioned login of an employee, his name and unit in the directory, and his Keycloak user.</summary>
    private async Task<(AuthUser Login, Sep062FakeKeycloak.User User)> PersonAsync(string name)
    {
        var employee = Guid.NewGuid();
        var username = ImportedLoginNames.Format(++_number);
        var user = _kc.Add(username, employee);
        var unit = new HRManagement.SharedKernel.Entities.OrgUnitSnapshot { Id = Guid.NewGuid(), TenantId = Agency, NameAr = "قسم المحاسبة", Code = "ACC", MaterializedPath = "/" };
        var login = new AuthUser
        {
            TenantId = Agency,
            Username = username,
            Email = $"{employee:N}@directory.local",
            EmployeeId = employee,
            KeycloakUserId = user.Id,
            IdpProvisioningStatus = IdpProvisioningStatuses.Succeeded
        };
        _db.AddRange(unit, login, new DirectoryEntry { TenantId = Agency, EmployeeId = employee, DisplayName = name, PrimaryOrgUnitId = unit.Id });
        await _db.SaveChangesAsync();
        return (login, user);
    }

    [Fact]
    public async Task A_login_without_a_password_of_its_own_gets_a_temporary_one_and_only_the_answer_holds_it()
    {
        var (first, firstUser) = await PersonAsync("سامر الأحمد");
        var (second, secondUser) = await PersonAsync("ليلى حسن");

        var (issued, refusal) = await Cards().IssueAsync([first.Id, second.Id, first.Id], Officer, default);

        Assert.Null(refusal);
        Assert.Empty(issued!.Refused);
        Assert.Equal([("سامر الأحمد", "قسم المحاسبة", first.Username), ("ليلى حسن", "قسم المحاسبة", second.Username)],
            issued.Cards.Select(c => (c.PersonName!, c.UnitName!, c.Username)));
        Assert.Equal([firstUser.Password, secondUser.Password], issued.Cards.Select(c => c.Password));
        Assert.All([firstUser, secondUser], u => Assert.Equal(["UPDATE_PASSWORD"], u.RequiredActions));
        Assert.NotEqual(firstUser.Password, secondUser.Password);

        // Who, when and for which logins — and the password in no row, no line and no address.
        var audit = await _db.AuthAuditLogs.AsNoTracking().ToListAsync();
        Assert.Equal(new[] { first.Id, second.Id }.Order(), audit.Select(a => a.EntityId).Order());
        Assert.All(audit, a => Assert.Equal((LoginCards.AuditAction, Officer, null), (a.Action, a.PerformedBy, a.Details)));
        foreach (var password in issued.Cards.Select(c => c.Password))
        {
            Assert.DoesNotContain(_log.Lines, l => l.Contains(password, StringComparison.Ordinal));
            Assert.DoesNotContain(_kc.Calls, c => c.Contains(password, StringComparison.Ordinal));
        }

        Assert.All(issued.Cards, c => Assert.DoesNotContain(c.Password, c.ToString()));
        Assert.DoesNotContain(await _db.AuthUsers.AsNoTracking().ToListAsync(), u => issued.Cards.Any(c => u.PasswordHash == c.Password));
    }

    [Fact]
    public async Task A_card_nobody_used_is_replaced_and_one_whose_owner_chose_a_password_is_refused_by_name()
    {
        var (login, user) = await PersonAsync("سامر الأحمد");
        var (first, _) = await Cards().IssueAsync([login.Id], Officer, default);
        // The page was closed before it was printed: a new card, since Keycloak still waits for his own password.
        var (again, _) = await Cards().IssueAsync([login.Id], Officer, default);
        Assert.NotEqual(first!.Cards[0].Password, again!.Cards[0].Password);
        Assert.Equal(user.Password, again.Cards[0].Password);

        // He signed in and chose his own.
        var own = "own-" + Guid.NewGuid().ToString("N");
        user.Password = own;
        user.RequiredActions.Clear();
        var (none, _) = await Cards().IssueAsync([login.Id], Officer, default);
        Assert.Empty(none!.Cards);
        Assert.Equal(new LoginCardRefusal($"سامر الأحمد ({login.Username})", LoginCards.OwnPasswordReason), Assert.Single(none.Refused));
        Assert.Equal(own, user.Password);
        Assert.Equal(2, await _db.AuthAuditLogs.CountAsync());
    }

    [Theory]
    [InlineData("deferred", LoginCards.NotProvisionedReason)]
    [InlineData("inactive", LoginCards.NotProvisionedReason)]
    [InlineData("cut-off", LoginCards.NotProvisionedReason)]
    [InlineData("disabled", LoginCards.NotHisUserReason)]
    [InlineData("another", LoginCards.NotHisUserReason)]
    public async Task A_login_that_is_not_ready_or_not_his_gets_none(string why, string reason)
    {
        var (login, user) = await PersonAsync("سامر الأحمد");
        switch (why)
        {
            case "deferred": login.IdpProvisioningStatus = IdpProvisioningStatuses.Deferred; break;
            case "inactive": login.IsActive = false; break;
            case "cut-off": login.IdpDisabledAt = DateTime.UtcNow; break;
            case "disabled": user.Enabled = false; break;
            default: user.Attributes["employee_id"] = [Guid.NewGuid().ToString("D")]; break;
        }

        await _db.SaveChangesAsync();
        var (issued, _) = await Cards().IssueAsync([login.Id], Officer, default);
        Assert.Empty(issued!.Cards);
        Assert.Equal(reason, Assert.Single(issued.Refused).Reason);
        Assert.Null(user.Password);
        Assert.Equal(0, await _db.AuthAuditLogs.CountAsync());
    }

    [Fact]
    public async Task What_Keycloak_does_not_say_gives_no_card_and_a_refused_password_leaves_no_audit()
    {
        var (login, user) = await PersonAsync("سامر الأحمد");
        _kc.FailWith["/credentials"] = HttpStatusCode.Forbidden;
        Assert.Contains("تعذّرت قراءة", Assert.Single((await Cards().IssueAsync([login.Id], Officer, default)).Issued!.Refused).Reason);
        _kc.FailWith.Clear();
        _kc.FailWith["/reset-password"] = HttpStatusCode.BadRequest;
        Assert.Contains("لم يقبل Keycloak", Assert.Single((await Cards().IssueAsync([login.Id], Officer, default)).Issued!.Refused).Reason);
        Assert.Null(user.Password);
        Assert.Equal(0, await _db.AuthAuditLogs.CountAsync());
    }

    [Fact]
    public async Task More_than_a_hundred_or_a_sync_that_is_off_issues_nothing()
    {
        var (login, user) = await PersonAsync("سامر الأحمد");
        var many = Enumerable.Range(0, LoginCards.MaxAtOnce).Select(_ => Guid.NewGuid()).Append(login.Id).ToList();
        Assert.Equal((null, LoginCards.TooManyMessage), await Cards().IssueAsync(many, Officer, default));
        Assert.Equal((null, IdentityProvisioningBatches.SyncOffMessage),
            await Cards(Sep062FakeKeycloak.Configuration(enabled: false, required: false)).IssueAsync([login.Id], Officer, default));
        Assert.Null(user.Password);
        Assert.Empty(_kc.Calls);
    }

    [Fact]
    public void A_password_has_fourteen_characters_that_nobody_confuses_on_paper()
    {
        var drawn = Enumerable.Range(0, 500).Select(_ => LoginCards.NewPassword()).ToList();
        Assert.All(drawn, p => Assert.Equal(LoginCards.PasswordLength, p.Length));
        Assert.Equal(drawn.Count, drawn.Distinct().Count());
        Assert.DoesNotContain(drawn.SelectMany(p => p), c => "O0Il1o".Contains(c) || !char.IsAsciiLetterOrDigit(c));
    }
}
