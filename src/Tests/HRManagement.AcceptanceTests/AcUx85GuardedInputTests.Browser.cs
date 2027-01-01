using System.Globalization;
using System.Text.Json;
using HRManagement.E2E;
using Microsoft.Playwright;

namespace HRManagement.AcceptanceTests;

/// <summary>PLAN-85: what only a browser shows — a picker typed into and chosen from with the keyboard, and one that follows another field.</summary>
[Trait("Plan", "85")]
[Trait("Wave", "2A")]
public partial class AcUx85GuardedInputTests
{
    /// <summary>One Chromium per scenario; each person's session state is a temporary file, deleted at the end.</summary>
    private sealed class Chromium : IAsyncDisposable
    {
        private readonly IPlaywright _playwright;
        private readonly IBrowser _browser;
        private readonly Dictionary<string, string> _states = new(StringComparer.Ordinal);

        private Chromium(IPlaywright playwright, IBrowser browser) => (_playwright, _browser) = (playwright, browser);

        public static async Task<Chromium> LaunchAsync()
        {
            var playwright = await Playwright.CreateAsync();
            return new Chromium(playwright, await playwright.Chromium.LaunchAsync(new() { Headless = true }));
        }

        /// <summary>A page of this person, open at <paramref name="path"/>; the caller closes its context.</summary>
        public async Task<IPage> OpenAsync(string personaId, string path)
        {
            if (!_states.TryGetValue(personaId, out var state))
            {
                var persona = AcceptanceHarness.RequirePersona(personaId);
                state = Path.Combine(Path.GetTempPath(), $"ux85-{personaId}-{Guid.NewGuid():N}.json");
                _states[personaId] = state;
                await Ux067PageProbe.SignInAndSaveStateAsync(_browser, BaseUrl, persona.Username, AcceptanceHarness.ResolvePassword(persona), state);
            }

            var context = await Ux067PageProbe.NewContextAsync(_browser, BaseUrl, 1366, 900, state);
            var page = await context.NewPageAsync();
            var (status, _, _, _, violations) = await Ux067PageProbe.OpenAsync(page, "/" + path.TrimStart('/'));
            Assert.True(status == 200, $"{personaId}: {path} answered {status}");
            Assert.True(violations.Count == 0, $"{path}: {violations.Count} violation(s) of the content security policy on opening.");
            return page;
        }

        public async ValueTask DisposeAsync()
        {
            await _browser.DisposeAsync();
            _playwright.Dispose();
            foreach (var state in _states.Values.Where(File.Exists))
                File.Delete(state);
        }
    }

    /// <summary>One picker of a page, driven as a person drives it; what it holds is read from the script's own object.</summary>
    private sealed class Picker(IPage page, string field)
    {
        private readonly string _select = $"select[name=\"{field}\"], select[data-hr-field=\"{field}\"]";

        private Task<T> ReadAsync<T>(string expression, object? argument = null) =>
            page.EvaluateAsync<T>($"([selector, argument]) => {{ const el = document.querySelector(selector); const ts = el && el.tomselect; return {expression}; }}", new[] { _select, argument });

        private async Task UntilAsync(string expression, string what)
        {
            try
            {
                await WaitAsync(page, $"(selector) => {{ const el = document.querySelector(selector); const ts = el && el.tomselect; return !!({expression}); }}", _select, $"{field}: {what}");
            }
            catch (Xunit.Sdk.XunitException failure)
            {
                // The picker's state in numbers: no name, no value.
                var state = await ReadAsync<string>("""
                    JSON.stringify(ts ? { open: ts.isOpen, disabled: !!(ts.isDisabled || el.disabled), loading: ts.loading, waits: !!ts.refreshTimeout, typed: (ts.lastValue || '').length,
                        field: (ts.control_input.value || '').length, options: Object.keys(ts.options).filter(v => v).length, shown: ts.dropdown_content.querySelectorAll('.option[data-value]').length,
                        focus: document.activeElement === ts.control_input, chosen: !!el.value } : { started: false })
                    """);
                throw new Xunit.Sdk.XunitException($"{failure.Message} {state}");
            }
        }

        public Task ReadyAsync() => UntilAsync("ts", "the picker did not start");

        public Task<string> ValueAsync() => ReadAsync<string>("el.value || ''");

        public Task<bool> DisabledAsync() => ReadAsync<bool>("!!(ts.isDisabled || ts.isLocked || el.disabled)");

        /// <summary>Every value the picker holds to choose from.</summary>
        public async Task<IReadOnlyList<string>> OptionsAsync() =>
            JsonSerializer.Deserialize<List<string>>(await ReadAsync<string>("JSON.stringify(Object.keys(ts.options).filter(v => v))"))!;

        /// <summary>What the closed field says to a person: its chosen option's text, or the sentence that is seen in its place.</summary>
        public Task<string> SaysAsync() =>
            ReadAsync<string>("[ts.control.innerText || '', ...[...ts.control.querySelectorAll('input')].filter(i => i.getClientRects().length > 0).map(i => i.placeholder)].join(' ').trim()");

        public Task HoldsAsync(string value) => UntilAsync($"el.value === {JsonSerializer.Serialize(value)}", $"did not take {value}");

        public Task HoldsOptionAsync(string value) => UntilAsync($"ts.options[{JsonSerializer.Serialize(value)}]", $"does not offer {value}");

        public Task EnabledAsync() => UntilAsync("!(ts.isDisabled || el.disabled)", "stayed disabled");

        /// <summary>A value set by the script, for the fields a scenario does not look at.</summary>
        public Task SetAsync(string value) =>
            ReadAsync<bool>("(ts.addOption({ value: argument, text: argument, label: argument }), ts.setValue(argument), true)", value);

        /// <summary>
        /// Opens the list, types, goes down to the value and presses Enter. With <paramref name="letters"/> null the first two letters of the
        /// value's own name are typed. Answers what was chosen: <paramref name="wanted"/> when the list holds it, its first line otherwise.
        /// </summary>
        public async Task<string> ChooseAsync(string? letters, string wanted)
        {
            await EnabledAsync();
            // A single option that fits is chosen when the list arrives, and that closes an open list: it is opened once it is there.
            if (letters is null)
                await UntilAsync("!ts.loading && Object.keys(ts.options).some(v => v)", "the list is empty");
            await page.Locator(_select).First.EvaluateAsync("el => el.tomselect.control.scrollIntoView({ block: 'center' })");
            await page.Locator(_select).First.Locator("xpath=following-sibling::div[contains(@class,'ts-wrapper')][1]//div[contains(@class,'ts-control')]").ClickAsync();
            await UntilAsync("ts.isOpen", "the list did not open");
            if (letters is null)
            {
                letters = await ReadAsync<string>("((ts.options[argument] || ts.options[Object.keys(ts.options).filter(v => v)[0]]).text || '').trim().slice(0, 2)", wanted);
            }

            await page.Keyboard.TypeAsync(letters, new() { Delay = 30 });
            await UntilAsync($"ts.lastValue === {JsonSerializer.Serialize(letters)} && !ts.refreshTimeout && !ts.loading && ts.dropdown_content.querySelector('.option[data-value]:not([data-value=\"\"])')", "the search found nothing");
            // The answer replaces the first matches; the list stands still before the arrows are pressed.
            await page.WaitForTimeoutAsync(500);
            var offered = JsonSerializer.Deserialize<List<string>>(await ReadAsync<string>("JSON.stringify([...ts.dropdown_content.querySelectorAll('.option[data-value]')].map(o => o.getAttribute('data-value')).filter(v => v))"))!;
            var target = offered.FirstOrDefault(v => string.Equals(v, wanted, StringComparison.OrdinalIgnoreCase)) ?? offered[0];
            for (var step = 0; step <= offered.Count + 1; step++)
            {
                if (await ReadAsync<string>("(ts.activeOption && ts.activeOption.getAttribute('data-value')) || ''") == target)
                    break;
                await page.Keyboard.PressAsync("ArrowDown");
            }

            await page.Keyboard.PressAsync("Enter");
            await HoldsAsync(target);
            return target;
        }
    }

    private static async Task WaitAsync(IPage page, string function, object argument, string what)
    {
        // Polled from here: WaitForFunction evaluates a string in the page, which the enforced policy refuses (no 'unsafe-eval').
        for (var deadline = DateTime.UtcNow.AddSeconds(15); ; await page.WaitForTimeoutAsync(150))
        {
            if (await page.EvaluateAsync<bool>(function, argument))
                return;
            Assert.True(DateTime.UtcNow < deadline, what);
        }
    }

    private static async Task NoViolationAsync(IPage page, string where)
    {
        var violations = await Ux067PageProbe.ReadViolationsAsync(page);
        Assert.True(violations.Count == 0, $"{where}: {string.Join("; ", violations.Select(v => $"{v.Directive} {v.BlockedUri} {v.Source}"))}");
    }

    private static async Task<string> NameOfAsync(Guid employee)
    {
        var (_, body) = await AskAsync(Central, $"ui/hr-core/api/lookup/employees/{employee:D}");
        return JsonDocument.Parse(body).RootElement.GetProperty("label").GetString()!;
    }

    /// <summary>The fields a scenario does not look at, as the form takes them: a picker by its script, another by its value.</summary>
    private static async Task FillAsync(IPage page, string besideField, IReadOnlyDictionary<string, string> fields)
    {
        foreach (var (name, value) in fields)
            await page.EvaluateAsync(
                """
                ([beside, name, value]) => {
                    const form = document.querySelector(`[name="${beside}"]`).form;
                    const el = [...form.querySelectorAll(`[name="${name}"]`)].find(e => e.type !== 'hidden' || e.name.endsWith('Id'));
                    if (!el) return;
                    if (el.tomselect) { el.tomselect.addOption({ value, text: value, label: value }); el.tomselect.setValue(value); return; }
                    if (el.type === 'checkbox') { el.checked = value === 'true'; return; }
                    el.value = value;
                    el.dispatchEvent(new Event('input', { bubbles: true }));
                    el.dispatchEvent(new Event('change', { bubbles: true }));
                }
                """, new[] { besideField, name, value });
    }

    /// <summary>One form for each kind of picker: typed into, chosen from with the keyboard, saved; the row holds the choice.</summary>
    private static async Task<IReadOnlyList<object>> KeyboardKindsAsync(Stage stage)
    {
        var done = new List<object>();
        await using var chromium = await Chromium.LaunchAsync();
        foreach (var (kind, key) in new[]
                 {
                     ("employee", "inspection-leader"), ("org-unit", "transfer-target"), ("reference", "competition-line"), ("job-catalog", "plan-goal-job"),
                     ("funded-position", "record-position"), ("contract", "commencement-contract"), ("issued-card", "access-card"), ("regime-transition", "transfer-regime"),
                     ("pay-grade", "pay-change-grade"), ("select", "plan-approval"),
                 })
        {
            var form = Forms.Single(f => f.Key == key);
            var open = await form.Make(stage);
            var page = await chromium.OpenAsync(form.Persona, open.Page);
            try
            {
                var picker = new Picker(page, form.Field);
                await picker.ReadyAsync();
                await FillAsync(page, form.Field, open.Fields);
                if (key == "access-card")
                    await new Picker(page, "HolderId").SetAsync($"{stage.Worker:D}");
                var letters = kind switch
                {
                    "employee" => (await NameOfAsync(stage.Worker))[..2],
                    "org-unit" => (await Core($"SELECT \"NameAr\" FROM \"OrgUnits\" WHERE \"Id\"='{stage.OtherUnit:D}';")).Trim(),
                    _ => null,
                };
                var chosen = await picker.ChooseAsync(letters, open.Chosen);
                await NoViolationAsync(page, open.Page);
                var submit = page.Locator($"form:has([name=\"{form.Field}\"]) button[type='submit']").First;
                var posted = await page.RunAndWaitForResponseAsync(() => submit.ClickAsync(), r => r.Request.Method == "POST", new() { Timeout = 30_000 });
                await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
                var stored = await open.Stored();
                Assert.True(stored.Contains(chosen, StringComparison.OrdinalIgnoreCase), $"{kind}: the row holds «{stored}», not {chosen} (HTTP {posted.Status}): {Refusals(await page.ContentAsync())}");
                if (open.PutBack is not null)
                    await open.PutBack();
                if (open.After is not null)
                    await open.After();
                done.Add(new { kind, form = key, posted = posted.Status });
            }
            finally
            {
                await Ux067PageProbe.CloseQuietlyAsync(page.Context);
            }
        }

        return done;
    }

    /// <summary>What a field of a form says to a person, once the script has read the value's name.</summary>
    private static async Task<string> OldValueInBrowserAsync(Stage stage, string path, string field)
    {
        stage.Scenario.Recorder.CaptureHttp("85f-browser", "GET", path, 200);
        await using var chromium = await Chromium.LaunchAsync();
        var page = await chromium.OpenAsync(Central, path);
        var picker = new Picker(page, field);
        await picker.ReadyAsync();
        var says = "";
        for (var attempt = 0; attempt < 40 && !says.Contains("قيمة قديمة", StringComparison.Ordinal); attempt++)
        {
            says = await picker.SaysAsync();
            await page.WaitForTimeoutAsync(250);
        }

        await NoViolationAsync(page, path);
        return says;
    }

    // ------------------------------------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task Ac85d_A_field_that_follows_another_waits_for_it_offers_its_own_and_is_emptied_when_it_changes()
    {
        var s = await StartAsync("85d", "In Chromium: the contract and the card follow the employee, the position follows the unit, a transfer's source fills in and its target does not offer it, the regime offers what the present one allows; no violation of the content security policy",
            ContractsMaker, Central, Movements, CardOfficer);
        using var stage = await Stage.OpenAsync(s);
        s.Before(new { persons = 2 });
        var (worker, colleague) = (await NameOfAsync(stage.Worker), await NameOfAsync(stage.Colleague));
        var checks = new Dictionary<string, object>(StringComparer.Ordinal);
        await using var chromium = await Chromium.LaunchAsync();

        async Task OnAsync(string persona, string path, Func<IPage, Task<object>> look)
        {
            var page = await chromium.OpenAsync(persona, path);
            try
            {
                checks[path.Split('?')[0]] = await look(page);
                await NoViolationAsync(page, path);
            }
            finally
            {
                await Ux067PageProbe.CloseQuietlyAsync(page.Context);
            }
        }

        static async Task<IReadOnlyList<string>> IdsAsync(string persona, string path)
        {
            var (_, body) = await AskAsync(persona, path);
            return JsonDocument.Parse(body).RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString()!).ToList();
        }

        // A list that follows the employee: closed before he is chosen, his own after, and nothing of his once he is changed.
        async Task<object> FollowsEmployeeAsync(IPage page, string persona, string parentField, string childField, Func<Guid, string> address)
        {
            var (parent, child) = (new Picker(page, parentField), new Picker(page, childField));
            await parent.ReadyAsync();
            await child.ReadyAsync();
            var (closed, sentence) = (await child.DisabledAsync(), await child.SaysAsync());
            Assert.True(closed && sentence.Contains("اختر الموظف أولاً", StringComparison.Ordinal), $"{childField} does not wait for the employee: {closed}, «{sentence}»");

            var (his, others) = (await IdsAsync(persona, address(stage.Worker)), await IdsAsync(persona, address(stage.Colleague)));
            Assert.Equal($"{stage.Worker:D}", await parent.ChooseAsync(worker, $"{stage.Worker:D}"));
            await child.EnabledAsync();
            await child.HoldsOptionAsync(his[0]);
            var offered = await child.OptionsAsync();
            Assert.True(offered.Count > 0 && offered.All(his.Contains), $"{childField} offers what is not his: {string.Join(", ", offered.Except(his))}");
            if (his.Count == 1)
                await child.HoldsAsync(his[0]);
            else
                await child.SetAsync(his[0]);

            Assert.Equal($"{stage.Colleague:D}", await parent.ChooseAsync(colleague, $"{stage.Colleague:D}"));
            await child.HoldsOptionAsync(others[0]);
            var (after, value) = (await child.OptionsAsync(), await child.ValueAsync());
            Assert.True(!after.Intersect(his).Any() && !his.Contains(value), $"{childField} kept the first employee's: {value}");
            return new { waits = closed, his = his.Count, chosenAtOnce = his.Count == 1, emptiedOnChange = true };
        }

        await OnAsync(ContractsMaker, "ui/hr-contracts/CommencementRecords/Create", page => FollowsEmployeeAsync(page, ContractsMaker, "EmployeeId", "ContractId", ContractsOf));
        await OnAsync(ContractsMaker, "ui/hr-contracts/ProbationRecords/Create", page => FollowsEmployeeAsync(page, ContractsMaker, "EmployeeId", "ContractId", ContractsOf));
        await OnAsync(CardOfficer, "ui/idcard/AccessPermissions/Create", page => FollowsEmployeeAsync(page, CardOfficer, "HolderId", "IssuedCardId", CardsOf));

        await OnAsync(Central, $"ui/hr-core/EmploymentRecords/Create?employeeId={stage.Worker:D}", async page =>
        {
            var units = (await Core($"SELECT string_agg(x.u, ',') FROM (SELECT DISTINCT p.\"OrgUnitId\"::text AS u FROM \"FundedPositions\" p WHERE p.\"TenantId\"='{TenantA}' AND p.\"OrgUnitId\" IS NOT NULL ORDER BY 1 LIMIT 2) x;")).Split(',');
            AcceptanceGate.RequireData(s.Recorder, units.Length == 2, "لا وحدتان لكل منهما مناصب", "The seed holds no two units with positions.");
            async Task<HashSet<string>> CodesAsync(string unit) =>
                [.. (await Core($"SELECT string_agg(\"PositionCode\", ',') FROM \"FundedPositions\" WHERE \"OrgUnitId\"='{unit}';")).Split(',')];
            var (first, second) = (await CodesAsync(units[0]), await CodesAsync(units[1]));
            var (unit, position) = (new Picker(page, "OrgUnitId"), new Picker(page, "PositionCode"));
            await unit.ReadyAsync();
            await position.ReadyAsync();
            await unit.SetAsync(units[0]);
            await position.EnabledAsync();
            await WaitAsync(page, "(field) => Object.keys(document.querySelector(`select[name=\"${field}\"]`).tomselect.options).some(v => v)", "PositionCode", "No position of the unit is offered.");
            var offered = await position.OptionsAsync();
            Assert.True(offered.All(first.Contains), $"Positions of another unit are offered: {string.Join(", ", offered.Except(first))}");
            await position.SetAsync(offered[0]);
            await unit.SetAsync(units[1]);
            await position.HoldsAsync("");
            await WaitAsync(page, "(field) => Object.keys(document.querySelector(`select[name=\"${field}\"]`).tomselect.options).some(v => v)", "PositionCode", "No position of the second unit is offered.");
            var after = await position.OptionsAsync();
            Assert.True(after.All(second.Contains), $"Positions of the first unit are still offered: {string.Join(", ", after.Except(second))}");
            return new { first = offered.Count, second = after.Count, emptiedOnChange = true };
        });

        await OnAsync(Movements, "ui/hr-movements/TransferRequests/Create", async page =>
        {
            var (employee, from, to, regime) = (new Picker(page, "EmployeeId"), new Picker(page, "FromOrgUnitId"), new Picker(page, "ToOrgUnitId"), new Picker(page, "TargetLegalRegimeId"));
            await employee.ReadyAsync();
            await regime.ReadyAsync();
            var waits = await from.DisabledAsync() && await regime.DisabledAsync();
            Assert.True(waits, "The source unit or the regime does not wait for the employee.");
            Assert.Equal($"{stage.Worker:D}", await employee.ChooseAsync(worker, $"{stage.Worker:D}"));
            await from.HoldsAsync($"{stage.WorkerUnit:D}");

            var own = await Core($"SELECT \"NameAr\" FROM \"OrgUnits\" WHERE \"Id\"='{stage.WorkerUnit:D}';");
            var (_, found) = await AskAsync(Movements, $"ui/hr-core/api/lookup/org-units?q={Uri.EscapeDataString(own)}");
            Assert.Contains($"{stage.WorkerUnit:D}", found, StringComparison.OrdinalIgnoreCase);
            await to.ChooseAsync(null, $"{stage.OtherUnit:D}");
            Assert.DoesNotContain($"{stage.WorkerUnit:D}", await to.OptionsAsync());

            var allowed = await IdsAsync(Movements, RegimesOf(stage.Worker));
            if (allowed.Count > 0)
                await regime.HoldsOptionAsync(allowed[0]);
            var offered = await regime.OptionsAsync();
            Assert.Equal(allowed.Order(StringComparer.Ordinal), offered.Order(StringComparer.Ordinal));
            return new { waits, sourceFilled = true, targetOffersSource = false, regimes = allowed.Count };
        });

        await OnAsync(Movements, "ui/hr-movements/LoanAssignmentRequests/Create", async page =>
        {
            var (employee, lender, borrower) = (new Picker(page, "EmployeeId"), new Picker(page, "LendingOrgUnitId"), new Picker(page, "BorrowingOrgUnitId"));
            await employee.ReadyAsync();
            await lender.ReadyAsync();
            Assert.True(await lender.DisabledAsync(), "The lending unit does not wait for the employee.");
            await employee.ChooseAsync(worker, $"{stage.Worker:D}");
            await lender.HoldsAsync($"{stage.WorkerUnit:D}");
            await borrower.ChooseAsync(null, $"{stage.OtherUnit:D}");
            Assert.DoesNotContain($"{stage.WorkerUnit:D}", await borrower.OptionsAsync());
            return new { sourceFilled = true, targetOffersSource = false };
        });

        s.Checks(checks);
        s.Steps(string.Create(CultureInfo.InvariantCulture, $"""
            1. The contract (commencement, probation) and the card (access permission): closed with «اختر الموظف أولاً», then his own, chosen at once when there is one; with another employee nothing of the first is left.
            2. The position of an employment record: only the chosen unit's, emptied when the unit changes.
            3. A transfer and a loan: the source unit fills in with the employee's own and the target does not offer it; the target regime offers exactly what the present one allows.
            4. {checks.Count} pages, no violation of the content security policy.
            """));
        s.Recorder.WriteResult("Pass");
    }
}
