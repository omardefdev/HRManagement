using System.Text.Json.Nodes;
using Payroll.Application.Features.PayrollConfigurations;
using Payroll.Domain.Constants;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Domain.Services.EndOfService;
using Payroll.Infrastructure.Migrations;
using H = HRManagement.UnitTests.Pay054FrameworkHarness;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-64 (§2, P-5): the end-of-service rules in a framework version — imported from a pack's <c>eosRules[]</c> (each rule's fields,
/// its exception, one rule per key, ascending tiers), carried by a clone, fingerprinted v3 (v2's content plus the rules, a v2 version's
/// text and every «legacy or current» answer unchanged), and the same interim values in the two packs, the seed's legacy versions and the
/// migration that gives them to an installation's legacy versions.
/// </summary>
public sealed class Sep064EosRulePackTests
{
    private static string Law53PackJson() => System.IO.File.ReadAllText(H.Law53PackPath);

    private static PayrollFrameworkPack Pack(string json)
    {
        var (pack, error) = PayrollFrameworkPackReader.Read(json);
        Assert.Null(error);
        return pack!;
    }

    private static string Law50With(Action<JsonArray> change) => H.PackWith(pack => change(pack["eosRules"]!.AsArray()));

    private static (string Regime, string Type, EosGratuityMode Mode, string Tiers, EosPayeeKind Payee, string? Article, string? Exception, string? Source)
        Key(EosRule r) => (r.RegimeCode, r.SeparationTypeCode, r.GratuityMode, r.GratuityTiersJson, r.PayeeKind, r.Article, r.InterimExceptionId, r.LegalSourceId);

    [Fact]
    public async Task A_pack_with_rules_becomes_a_v3_draft_with_its_rules_and_the_cycle_publishes_it()
    {
        using var h = new H();
        var result = await h.ImportAsync();
        Assert.True(result.Success, result.Error + " " + string.Join(" | ", result.Errors));
        var draft = await h.VersionAsync(result.FrameworkId!.Value);
        Assert.Equal(PayrollConfiguration.RulesHashSchemaVersion, draft.HashSchemaVersion);
        Assert.False(draft.IsLegacyFramework);
        Assert.Equal(6, draft.EosRules.Count);
        Assert.All(draft.EosRules, r =>
        {
            Assert.Equal(PayrollLegalValueStatus.Interim, r.LegalStatus);
            Assert.Equal(EosInterimRules.Law50ExceptionId, r.InterimExceptionId);
            Assert.Equal(draft.TenantId, r.TenantId);
        });

        var published = await h.PublishedAsync();
        var version = await h.VersionAsync(published);
        Assert.Equal(PayrollConfigurationHashService.ComputeContentHash(version), version.ContentHash);
        Assert.StartsWith(PayrollConfigurationHashService.BuildV2Canonical(version) + "\n", PayrollConfigurationHashService.BuildV3Canonical(version), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_law53_pack_imports_its_tiered_rules()
    {
        using var h = new H();
        var result = await h.ImportAsync(Law53PackJson());
        Assert.True(result.Success, result.Error + " " + string.Join(" | ", result.Errors));
        var draft = await h.VersionAsync(result.FrameworkId!.Value);
        Assert.Equal(LegalRegimeCodes.Law53_2021, draft.RegimeCode);
        Assert.Equal(2, draft.EosRules.Count);
        var any = Assert.Single(draft.EosRules, r => r.SeparationTypeCode == EosRule.AnyType);
        Assert.Equal(EosGratuityMode.Tiered, any.GratuityMode);
        Assert.Equal([new EosGratuityTier(5m, 0.5m), new EosGratuityTier(null, 1m)], any.Tiers);
    }

    public static TheoryData<string, string, Action<JsonArray>> Defects() => new()
    {
        { "second rule for one key", "$.eosRules[1].separationType", rules => rules[1]!["separationType"] = "*" },
        { "unknown service regime", "$.eosRules[0].regimeCode", rules => rules[0]!["regimeCode"] = "law99" },
        { "unknown separation type", "$.eosRules[0].separationType", rules => rules[0]!["separationType"] = "Promotion" },
        { "tiered without tiers", "$.eosRules[0].tiers", rules => rules[0]!["gratuityMode"] = "Tiered" },
        { "tiers that do not ascend", "$.eosRules[0].tiers", rules =>
            {
                rules[0]!["gratuityMode"] = "Tiered";
                rules[0]!["tiers"] = JsonNode.Parse("[{\"upToYears\":5,\"rate\":0.5},{\"upToYears\":3,\"rate\":1},{\"rate\":1.5}]");
            } },
        { "tiers on a rule with no gratuity", "$.eosRules[0].tiers", rules => rules[0]!["tiers"] = JsonNode.Parse("[{\"rate\":1}]") },
        { "interim without its exception", "$.eosRules[0].interimExceptionId", rules => rules[0]!.AsObject().Remove("interimExceptionId") },
        { "no leave divisor", "$.eosRules[0].leaveDailyDivisor", rules => rules[0]!.AsObject().Remove("leaveDailyDivisor") },
        { "unknown payee", "$.eosRules[0].payeeKind", rules => rules[0]!["payeeKind"] = "Heirs" },
    };

    [Theory]
    [MemberData(nameof(Defects))]
    public async Task A_malformed_rule_is_refused_with_its_field_named_and_writes_nothing(string what, string path, Action<JsonArray> change)
    {
        using var h = new H();
        var result = await h.ImportAsync(Law50With(change));
        Assert.False(result.Success, what);
        Assert.Contains(result.Errors, e => e.Path.StartsWith(path, StringComparison.Ordinal));
        await using var db = h.Db();
        Assert.Empty(db.PayrollConfigurations);
        Assert.Empty(db.EosRules);
    }

    [Fact]
    public async Task A_clone_carries_the_rules_and_is_v3_and_an_export_imports_with_the_same_fingerprint()
    {
        using var h = new H();
        var published = await h.PublishedAsync();
        var clone = await h.CreateAsync(cloneFromId: published, effectiveFrom: new DateOnly(2030, 1, 1));
        Assert.True(clone.Success, clone.Error);
        var source = await h.VersionAsync(published);
        var draft = await h.VersionAsync(clone.FrameworkId!.Value);
        Assert.Equal(PayrollConfiguration.RulesHashSchemaVersion, draft.HashSchemaVersion);
        Assert.Equal(source.EosRules.Select(Key).OrderBy(k => k.Regime).ThenBy(k => k.Type),
            draft.EosRules.Select(Key).OrderBy(k => k.Regime).ThenBy(k => k.Type));

        var export = await h.ExportAsync(published);
        Assert.NotNull(export);
        var reimported = await h.ImportAsync(export!.Json, code: "LAW_50_2004_RT", effectiveFrom: DateOnly.FromDateTime(source.EffectiveFrom));
        Assert.True(reimported.Success, reimported.Error + " " + string.Join(" | ", reimported.Errors));
        var copy = await h.VersionAsync(reimported.FrameworkId!.Value);
        copy.Code = source.Code;
        Assert.Equal(PayrollConfigurationHashService.BuildV3Canonical(source), PayrollConfigurationHashService.BuildV3Canonical(copy));
    }

    [Fact]
    public void A_legacy_version_with_rules_keeps_its_v1_fingerprint_and_its_clone_is_v3()
    {
        var seed = PayrollRegimeSeed.CreateLaw50Configuration();
        Assert.Equal(PayrollConfiguration.LegacyHashSchemaVersion, seed.HashSchemaVersion);
        Assert.True(seed.IsLegacyFramework);
        Assert.Equal(6, seed.EosRules.Count);
        var hash = PayrollConfigurationHashService.ComputeContentHash(seed);
        seed.EosRules.Clear();
        Assert.Equal(hash, PayrollConfigurationHashService.ComputeContentHash(seed));

        var clone = PayrollConfigurationVersioning.CloneAsDraft(PayrollRegimeSeed.CreateLaw50Configuration(), 2, new DateTime(2030, 1, 1));
        Assert.Equal(PayrollConfiguration.RulesHashSchemaVersion, clone.HashSchemaVersion);
        Assert.Equal(6, clone.EosRules.Count);
        Assert.Equal(PayrollConfiguration.CurrentHashSchemaVersion,
            PayrollConfigurationVersioning.CloneAsDraft(PayrollRegimeSeed.CreateCivilServiceConfiguration(), 2, new DateTime(2030, 1, 1)).HashSchemaVersion);
    }

    [Fact]
    public void A_v2_version_answers_as_before_and_its_fingerprint_ignores_no_rule_it_does_not_have()
    {
        var v2 = PayrollConfigurationVersioning.CloneAsDraft(PayrollRegimeSeed.CreateCivilServiceConfiguration(), 2, new DateTime(2030, 1, 1));
        Assert.Equal(PayrollConfiguration.CurrentHashSchemaVersion, v2.HashSchemaVersion);
        Assert.False(v2.IsLegacyFramework);
        Assert.Equal(PayrollConfigurationHashService.ComputeContentHash(v2),
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
                PayrollConfigurationHashService.BuildV2Canonical(v2)))).ToLowerInvariant());
        Assert.Contains("\"schema\":2", PayrollConfigurationHashService.BuildV2Canonical(v2), StringComparison.Ordinal);

        // v3: a rule's change changes the fingerprint.
        var v3 = PayrollConfigurationVersioning.CloneAsDraft(PayrollRegimeSeed.CreateLaw53Configuration(), 2, new DateTime(2030, 1, 1));
        var before = PayrollConfigurationHashService.ComputeContentHash(v3);
        v3.EosRules.First().LeavePayoutMaxDays = 30;
        Assert.NotEqual(before, PayrollConfigurationHashService.ComputeContentHash(v3));
    }

    [Fact]
    public void The_packs_the_seed_and_the_migration_hold_the_same_interim_rules()
    {
        foreach (var (code, json) in new[] { (LegalRegimeCodes.Law50_2004, H.InterimPackJson()), (LegalRegimeCodes.Law53_2021, Law53PackJson()) })
        {
            var pack = Pack(json);
            Assert.Empty(PayrollFrameworkPackValidator.Validate(pack));
            var fromPack = new PayrollConfiguration { Code = code };
            PayrollFrameworkPackMapper.ApplyContent(pack, fromPack);
            var seed = code == LegalRegimeCodes.Law50_2004 ? PayrollRegimeSeed.CreateLaw50Configuration() : PayrollRegimeSeed.CreateLaw53Configuration();

            static object Values(EosRule r) => (r.RegimeCode, r.SeparationTypeCode, r.GratuityMode, r.GratuityTiersJson, r.GratuityBase, r.LeavePayout,
                r.LeavePayoutMaxDays, r.LeaveDailyDivisor, r.FinalPay, r.TaxTreatment, r.PayeeKind, r.LegalSourceId, r.Article, r.LegalStatus,
                r.InterimExceptionId, r.SortOrder);
            Assert.Equal(seed.EosRules.Select(Values), fromPack.EosRules.Select(Values));
            Assert.Equal(EosInterimRules.For(code).Select(Values), seed.EosRules.Select(Values));

            var migration = Sep064SettlementGovernanceData.InterimRules.Where(r => r.PayrollRegimeCode == code).ToList();
            Assert.Equal(seed.EosRules.Select(r => (r.RegimeCode, r.SeparationTypeCode, r.GratuityMode == EosGratuityMode.Tiered, r.GratuityTiersJson,
                    r.PayeeKind == EosPayeeKind.Estate, r.Article, r.InterimExceptionId, r.SortOrder)),
                migration.Select(r => (r.ServiceRegime, r.SeparationType, r.Tiered, r.TiersJson, r.Estate, (string?)r.Article, (string?)r.ExceptionId, r.SortOrder)));
            Assert.All(migration, _ => Assert.True(
                EosInterimRules.LegalSourceId == Sep064SettlementGovernanceData.LegalSourceId
                && EosInterimRules.LeaveDailyDivisor == Sep064SettlementGovernanceData.LeaveDailyDivisor));
        }
    }

    [Fact]
    public void Every_interim_rule_of_the_packs_cites_an_exception_the_catalog_holds()
    {
        var catalog = System.IO.File.ReadAllText(Path.Combine(H.RepoRoot, "docs", "str-legal", "control-catalog.json"));
        foreach (var json in new[] { H.InterimPackJson(), Law53PackJson() })
        {
            foreach (var rule in Pack(json).EosRules!)
            {
                Assert.Equal("Interim", rule.LegalStatus);
                Assert.Contains($"\"exceptionId\": \"{rule.InterimExceptionId}\"", catalog, StringComparison.Ordinal);
            }
        }
    }
}
