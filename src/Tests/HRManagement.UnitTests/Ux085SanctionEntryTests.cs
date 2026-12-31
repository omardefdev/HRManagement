using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Data;
using Compliance.Infrastructure.Legal;
using Compliance.Infrastructure.Services;
using HRManagement.ServiceDefaults.LegalControl;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace HRManagement.UnitTests;

/// <summary>PLAN-85 (P-7): a sanction type's source and exception are chosen, and what the lists do not offer is refused at the entry.</summary>
public sealed class Ux085SanctionEntryTests
{
    private const string Source = "SYR-LAW-50-2004";
    private static readonly Guid Editor = Guid.Parse("85000000-0000-4000-8000-0000000000f1");
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private static CatalogException Exception(string id, string control, string status, int lastDay) => new()
    {
        ExceptionId = id,
        Title = $"استثناء {id}",
        Status = status,
        ExpiresOn = Today.AddDays(lastDay).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        LinkedRequirementIds = [control]
    };

    private static DisciplinaryLegalSourceValidator Gate() => new(LegislationRegisterPack.Load(), new Er076Sanctions.FakeControls(
        [
            Exception("DISC", "D1", "Active", 10), Exception("PAY", "P1", "Active", 10), Exception("OVER", "D1", "Active", -5), Exception("OFF", "D1", "Closed", 10)
        ],
        [
            new CatalogControl { RequirementId = "D1", Domain = DisciplinaryLegalSourceValidator.DisciplineDomain },
            new CatalogControl { RequirementId = "P1", Domain = "payroll" }
        ]));

    [Fact]
    public void The_lists_offer_what_the_check_accepts_and_nothing_else()
    {
        var gate = Gate();
        var sources = gate.ActiveSources();

        Assert.NotEmpty(sources);
        Assert.All(sources, s => Assert.Null(gate.CheckForEntry(s.LegalSourceId, null, Today)));
        Assert.Equal(["DISC"], gate.ActiveExceptions(Today).Select(e => e.ExceptionId));
        Assert.Null(gate.CheckForEntry(Source, "DISC", Today));
        Assert.All(new[] { "PAY", "OVER", "OFF", "NONE" }, id =>
            Assert.Equal(DisciplinaryLegalSourceValidator.InactiveExceptionMessage, gate.CheckForEntry(Source, id, Today)));
        Assert.All(new[] { null, "", "قانون 50" }, id =>
            Assert.Equal(DisciplinaryLegalSourceValidator.UnknownSourceMessage, gate.CheckForEntry(id, null, Today)));
    }

    [Fact]
    public async Task A_type_is_not_written_on_a_source_or_an_exception_the_lists_do_not_offer()
    {
        await using var db = new ComplianceDbContext(
            new DbContextOptionsBuilder<ComplianceDbContext>().UseInMemoryDatabase($"ux085-{Guid.NewGuid():N}").Options);
        var service = new DisciplinaryCatalogService(db, Gate(), TimeProvider.System, NullLogger<DisciplinaryCatalogService>.Instance);
        var draft = (await service.CreateDraftAsync("law50", 25m, Editor)).Id!.Value;
        SanctionTypeRequest Request(string source, string? exception) =>
            new("T-1", 1, "تنبيه", SanctionCategory.Minor, source, "1", exception, null, null, null, null, null, null, null);

        Assert.Equal(DisciplinaryLegalSourceValidator.UnknownSourceMessage, (await service.AddTypeAsync(draft, Request("نص حر", null), Editor)).Error);
        Assert.Equal(DisciplinaryLegalSourceValidator.InactiveExceptionMessage, (await service.AddTypeAsync(draft, Request(Source, "PAY"), Editor)).Error);
        Assert.Empty(await db.Set<DisciplinarySanctionType>().ToListAsync());

        var added = await service.AddTypeAsync(draft, Request(Source, "DISC"), Editor);
        Assert.True(added.Success, added.Error);
        Assert.Equal(DisciplinaryLegalSourceValidator.UnknownSourceMessage,
            (await service.EditTypeAsync(added.Id!.Value, Request("نص حر", null), Editor)).Error);
        Assert.Equal((Source, "DISC"), await db.Set<DisciplinarySanctionType>().Select(t => new ValueTuple<string, string?>(t.LegalSourceId, t.Str002ExceptionId)).SingleAsync());
    }
}
