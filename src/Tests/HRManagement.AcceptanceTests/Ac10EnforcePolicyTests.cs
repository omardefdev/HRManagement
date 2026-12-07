using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Policy;
using static HRManagement.AcceptanceTests.RecruitmentAcceptance;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-10 (D-V1-4): Enforce on the domain PLAN-49 bound — Core.Recruitment in the pol49 stage — through the domain's call point, with
/// a rule published by two people as PLAN-47 changed it. Agency A's override gets a Deny rule for one requisition's submission (its
/// own pool position, so nothing else is touched); the author cannot publish, a person who edited the draft is refused by the four
/// eyes even holding the approver's role, another approver publishes; the submission is refused and the ledger says Enforce; the
/// override is then restored, and the publication of its successor closes the AC-10 version (EffectiveTo read from hr_core_db).
/// </summary>
[RequiredAcceptance]
[Trait("Plan", "65")]
[Trait("Wave", "1")]
public class Ac10EnforcePolicyTests
{
    private const string Ac = "AC-10";
    private const string Domain = PolicyDomains.CoreRecruitment;

    [SkippableFact]
    public async Task Enforce_denies_rule_and_closes_previous_effective_to()
    {
        AcceptanceEnv.RequireEnabled();
        var s = await StartAsync(Ac, "10", "AC-10 Enforce on Core.Recruitment (pol49): a Deny published by two people refuses the submission; four eyes refuse the editor",
            "central-a", "br1-mgr");
        var mode = await ContainerModeAsync();
        AcceptanceGate.RequireData(s.Recorder, mode == "Enforce",
            "hr-core-web لا يعمل بوضع Enforce لمجال Core.Recruitment: هذا الصنف يعمل في مرحلة pol49 فقط",
            $"hr-core-web runs Core.Recruitment in '{mode}', not Enforce: AC-10 runs in the pol49 stage (docker-compose.acceptance-pol49.yml).");
        s.Steps("""
            Stage pol49: hr-core-web runs PolicyEngine:Core.Recruitment = Enforce (docker inspect).
            1. central-a (author) opens agency A's override draft for Core.Recruitment and adds a Deny rule for SubmitForApproval on one free
               pool position only.
            2. a-directory-checker (hr-admin: author and approver) also edits the draft, then publishes it -> 403 four-eyes (no one publishes
               a draft he edited); central-a's publish -> 403 (the approver's role only).
            3. a-management-approver (another person) publishes it -> 200; hr_core_db: the version Published, its EffectiveFrom set.
            4. central-a creates a requisition on that position and submits it: refused, the requisition stays a Draft with no workflow
               instance; the ledger row: Core.Recruitment, SubmitForApproval, Enforce, not allowed, the AC-10 rule matched.
            5. Restore: central-a's draft without the AC-10 rules (the explicit withdraw-all draft when the override held nothing else),
               published by a-management-approver; hr_core_db: the AC-10 version's
               EffectiveTo is set by that publication. The requisition is cancelled.
            """);

        var (author, authorId) = await PolicyClientAsync("central-a");
        var (editor, editorId) = await PolicyClientAsync("a-directory-checker");
        var (approver, approverId) = await PolicyClientAsync("a-management-approver");
        using var _ = author;
        using var __ = editor;
        using var ___ = approver;

        var position = await FreePoolPositionAsync(s);
        var key = "ACC-V1-AC10-" + new string(Guid.NewGuid().ToString("N").Where(char.IsLetter).Take(6).ToArray()).ToUpperInvariant();
        var when = $$"""{"all":[{"field":"action","operator":"Equals","value":"SubmitForApproval"},{"field":"fundedPositionId","operator":"Equals","value":"{{position}}"}]}""";
        var then = """[{"effect":"Deny","params":{"reason":"AC-10: ممنوع تقديم هذا الطلب"}}]""";

        await DiscardOpenDraftAsync(author);
        var draft = await DraftAsync(author);
        var template = Guid.Parse(await Sql($"SELECT \"PolicyTemplateId\"::text FROM \"PolicyTemplateVersions\" WHERE \"Id\"='{draft:D}';"));
        string? requisition = null;
        try
        {
            await AddRuleAsync(author, draft, key, when, then);
            await AddRuleAsync(editor, draft, key + "-B", when, then);

            var (selfPublish, selfBody) = await SendAsync(editor, HttpMethod.Post, $"api/hr-core/api/policies/templates/{draft:D}/publish", new { evidenceRef = "AC-10 four eyes" });
            var (authorPublish, _) = await SendAsync(author, HttpMethod.Post, $"api/hr-core/api/policies/templates/{draft:D}/publish", new { evidenceRef = "AC-10 author" });
            var afterRefusals = await Sql($"SELECT \"Status\" FROM \"PolicyTemplateVersions\" WHERE \"Id\"='{draft:D}';");
            var (published, publishedBody) = await SendAsync(approver, HttpMethod.Post, $"api/hr-core/api/policies/templates/{draft:D}/publish", new { evidenceRef = "AC-10 approver" });
            var version = await Sql($"SELECT \"Status\" || '|' || COALESCE(\"EffectiveFrom\"::text,'') || '|' || COALESCE(\"EffectiveTo\"::text,'') FROM \"PolicyTemplateVersions\" WHERE \"Id\"='{draft:D}';");

            var clock = await PolicyScopeJourney.ClockAsync();
            requisition = await CreateOnPositionAsync(s, position);
            var submit = await s["central-a"].PostAsync("10-submit", $"ui/hr-core/RecruitmentRequisitions/Submit/{requisition}", ReqDetails(requisition), []);
            var state = (await RequisitionStateAsync(requisition)).Split('|');
            var rows = await PolicyScopeJourney.LedgerAsync($"""l."EntityId" = '{requisition}' AND l."OccurredAt" >= '{clock}'""");

            var closed = await RestoreAsync(author, approver, template, draft, key);

            s.Checks(new
            {
                draft,
                rule = key,
                position,
                editorPublish = new { status = (int)selfPublish, error = Error(selfBody) },
                authorPublish = (int)authorPublish,
                statusAfterRefusals = afterRefusals,
                approverPublish = (int)published,
                version,
                publishers = new { author = authorId, editor = editorId, approver = approverId },
                requisition,
                requisitionStatus = state[0],
                workflowInstance = state[1],
                ledger = rows.Select(r => new { r.Domain, r.Action, r.Mode, allowed = r.Decision.Allowed, matched = r.Decision.MatchedRuleIds, r.Instance }).ToList(),
                restored = closed
            });

            Assert.Equal(HttpStatusCode.Forbidden, selfPublish);
            Assert.Contains("four-eyes", Error(selfBody), StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.Forbidden, authorPublish);
            Assert.Equal("Draft", afterRefusals);
            Assert.True(published == HttpStatusCode.OK, $"publish -> {(int)published} {Error(publishedBody)}");
            Assert.StartsWith("Published|", version, StringComparison.Ordinal);
            Assert.Equal("Draft", state[0]);
            Assert.Equal("", state[1]);
            Assert.DoesNotContain("PendingApproval", submit, StringComparison.Ordinal);
            var row = Assert.Single(rows);
            Assert.Equal(Domain, row.Domain);
            Assert.Equal("SubmitForApproval", row.Action);
            Assert.Equal("Enforce", row.Mode);
            Assert.False(row.Decision.Allowed);
            Assert.Contains(key, row.Decision.MatchedRuleIds);
            Assert.Null(row.Instance);
            Assert.False(string.IsNullOrEmpty(closed.ClosedEffectiveTo), "the AC-10 version was not closed by the publication of its successor");
            Assert.Equal("Published", closed.SuccessorStatus);
            s.Recorder.WriteResult("Pass");
        }
        finally
        {
            // Whatever happened above, agency A's override loses the AC-10 rules and the requisition goes.
            await RestoreAsync(author, approver, template, draft, key, quiet: true);
            if (requisition is not null)
                await Ac09ShadowPolicyTests.CancelAsync(s, requisition);
        }
    }

    private sealed record Restored(Guid? Successor, string SuccessorStatus, string ClosedEffectiveTo);

    /// <summary>
    /// The override without the AC-10 rules: a draft of the effective version with those rules removed, published by the approver.
    /// Nothing to do when no published version holds them (quiet: the clean-up after a failure).
    /// </summary>
    private static async Task<Restored> RestoreAsync(HttpClient author, HttpClient approver, Guid template, Guid ac10Version, string key, bool quiet = false)
    {
        var holding = await Sql($"""
            SELECT count(*) FROM "PolicyRules" r JOIN "PolicyTemplateVersions" v ON v."Id" = r."PolicyTemplateVersionId"
            WHERE v."PolicyTemplateId" = '{template:D}' AND v."Status" = 'Published' AND v."EffectiveTo" IS NULL AND r."RuleKey" LIKE '{key}%';
            """);
        if (holding == "0")
        {
            await DiscardOpenDraftAsync(author);
            return new Restored(null, "", await Sql($"SELECT COALESCE(\"EffectiveTo\"::text,'') FROM \"PolicyTemplateVersions\" WHERE \"Id\"='{ac10Version:D}';"));
        }

        // The override's other rules: on a fresh stack agency A's Core.Recruitment override exists only for AC-10, so removing its
        // rules would leave an empty version, which publish refuses (PolicyPublishService). The product's way back is then the
        // explicit withdraw-all draft (PLAN-47, CreatePolicyDraftRequest.WithdrawAllRules).
        var others = await Sql($"""
            SELECT count(*) FROM "PolicyRules" r JOIN "PolicyTemplateVersions" v ON v."Id" = r."PolicyTemplateVersionId"
            WHERE v."PolicyTemplateId" = '{template:D}' AND v."Status" = 'Published' AND v."EffectiveTo" IS NULL AND r."RuleKey" NOT LIKE '{key}%';
            """);
        await DiscardOpenDraftAsync(author);
        Guid successor;
        if (others == "0")
        {
            var (created, createdBody) = await SendAsync(author, HttpMethod.Post, $"api/hr-core/api/policies/templates/{template:D}/drafts",
                new { withdrawAllRules = true, reason = "AC-10 restore: the override held only the AC-10 rules" });
            if (!quiet)
                Assert.True(created == HttpStatusCode.OK, $"withdraw-all draft -> {(int)created} {Error(createdBody)}");
            if (created != HttpStatusCode.OK)
                return new Restored(null, "", await Sql($"SELECT COALESCE(\"EffectiveTo\"::text,'') FROM \"PolicyTemplateVersions\" WHERE \"Id\"='{ac10Version:D}';"));
            successor = createdBody.GetProperty("id").GetGuid();
        }
        else
        {
            successor = await DraftAsync(author);
            var rules = (await Sql($"SELECT string_agg(\"Id\"::text, ',') FROM \"PolicyRules\" WHERE \"PolicyTemplateVersionId\"='{successor:D}' AND \"RuleKey\" LIKE '{key}%';"))
                .Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var rule in rules)
            {
                var (removed, body) = await SendAsync(author, HttpMethod.Delete, $"api/hr-core/api/policies/versions/{successor:D}/rules/{rule}");
                if (!quiet)
                    Assert.True(removed == HttpStatusCode.OK, $"remove {rule} -> {(int)removed} {Error(body)}");
            }
        }
        var (published, publishedBody) = await SendAsync(approver, HttpMethod.Post, $"api/hr-core/api/policies/templates/{successor:D}/publish", new { evidenceRef = "AC-10 restore" });
        if (!quiet)
            Assert.True(published == HttpStatusCode.OK, $"publish the restore -> {(int)published} {Error(publishedBody)}");
        return new Restored(successor,
            await Sql($"SELECT \"Status\" FROM \"PolicyTemplateVersions\" WHERE \"Id\"='{successor:D}';"),
            await Sql($"SELECT COALESCE(\"EffectiveTo\"::text,'') FROM \"PolicyTemplateVersions\" WHERE \"Id\"='{ac10Version:D}';"));
    }

    /// <summary>A draft left open by an earlier, failed run is discarded by the author (one draft per template).</summary>
    private static async Task DiscardOpenDraftAsync(HttpClient author)
    {
        var open = await Sql($"""
            SELECT COALESCE(string_agg(v."Id"::text, ','), '') FROM "PolicyTemplateVersions" v JOIN "PolicyTemplates" t ON t."Id" = v."PolicyTemplateId"
            WHERE t."Domain" = '{Domain}' AND t."Scope" = 'TenantOverride' AND t."TenantId" = '{AcceptanceSeedIds.AgencyAId:D}' AND v."Status" = 'Draft';
            """);
        foreach (var id in open.Split(',', StringSplitOptions.RemoveEmptyEntries))
            await SendAsync(author, HttpMethod.Post, $"api/hr-core/api/policies/versions/{id}/discard");
    }

    private static async Task<Guid> DraftAsync(HttpClient author)
    {
        var (status, body) = await SendAsync(author, HttpMethod.Post, "api/hr-core/api/policies/drafts",
            new { domain = Domain, subjectType = "RecruitmentRequisition", name = "AC-10", scope = (string?)null });
        Assert.True(status == HttpStatusCode.OK, $"draft -> {(int)status} {Error(body)}");
        return body.GetProperty("id").GetGuid();
    }

    private static async Task AddRuleAsync(HttpClient author, Guid draft, string key, string when, string then)
    {
        var (status, body) = await SendAsync(author, HttpMethod.Post, $"api/hr-core/api/policies/versions/{draft:D}/rules",
            new { ruleKey = key, name = "AC-10 " + key, priority = 1, whenJson = when, thenJson = then });
        Assert.True(status == HttpStatusCode.OK, $"add rule {key} -> {(int)status} {Error(body)}");
    }

    /// <summary>A requisition on the named pool position (central-a's form).</summary>
    private static async Task<string> CreateOnPositionAsync(RecruitmentSession s, string position)
    {
        await s["central-a"].PostAsync("10-create", "ui/hr-core/RecruitmentRequisitions/Create", "ui/hr-core/RecruitmentRequisitions/Create",
        [
            new("ScopeOrgUnitId", Br1Scope), new("FundedPositionId", position), new("JobTitle", "وظيفة AC-10"),
            new("JustificationNotes", "AC-10 acceptance"), new("LegalSourceId", HRManagement.SharedKernel.Legal.Syr001LegislationIds.Law50_2004),
            new("BudgetYear", DateTime.UtcNow.Year.ToString(CultureInfo.InvariantCulture)), new("PublishingChannel", "PublicOnly")
        ]);
        var id = await Sql($"SELECT \"Id\" FROM \"RecruitmentRequisitions\" WHERE \"FundedPositionId\"='{position}' AND \"Status\"='Draft';");
        Assert.True(Guid.TryParse(id, out _), $"the requisition was not created on pool position {position}");
        return id;
    }

    private static async Task<string> ContainerModeAsync()
    {
        var container = await AcceptanceMessagingHelper.ResolveAcceptanceContainerAsync("hr-core-web");
        var (_, env) = await AcceptanceMessagingHelper.RunProcessAsync("docker", "inspect", "-f", "{{range .Config.Env}}{{println .}}{{end}}", container);
        return env.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("PolicyEngine__Core.Recruitment=", StringComparison.Ordinal))?
            .Split('=', 2)[1] ?? "";
    }

    private static Task<string> Sql(string sql) => V1Evidence.TextAsync(V1Evidence.CoreDb, sql);

    private static async Task<(HttpClient Http, Guid UserId)> PolicyClientAsync(string personaId)
    {
        var persona = AcceptanceHarness.RequirePersona(personaId);
        var (token, correlation) = await AcceptanceHarness.LoginAsync(persona);
        var http = await AcceptanceHarness.CreatePolicyLifecycleClientAsync(persona, correlation);
        return (http, Guid.Parse(AcceptanceHarness.ParseJwt(token).Subject));
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpClient http, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        using var response = await http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        JsonElement json = default;
        if (!string.IsNullOrWhiteSpace(text) && (text.TrimStart().StartsWith('{') || text.TrimStart().StartsWith('[')))
            json = JsonDocument.Parse(text).RootElement.Clone();
        return (response.StatusCode, json);
    }

    private static string Error(JsonElement body) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty("error", out var e) ? e.GetString() ?? "" : body.ValueKind == JsonValueKind.Undefined ? "" : body.ToString();
}
