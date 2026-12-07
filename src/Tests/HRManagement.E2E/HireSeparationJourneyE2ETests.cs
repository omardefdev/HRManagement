using Microsoft.Playwright;

namespace HRManagement.E2E;

/// <summary>QA-004-C: Hire journey — happy + ≥3 fail/auth (matrix HIR-*).</summary>
[Collection("Playwright")]
public class HireJourneyE2ETests
{
    private readonly PlaywrightFixture _fx;
    public HireJourneyE2ETests(PlaywrightFixture fx) => _fx = fx;

    private const string HirePath = "/ui/hr-contracts/HireWizard";

    [Trait("Category", "Journey")]
    [SkippableFact]
    public async Task HIR_F1_Anonymous_Is_Challenged()
    {
        E2eEnv.RequireEnabled();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var context = await browser.NewContextAsync();
        var api = context.APIRequest;
        await E2eEnv.EnsureGatewayReachableAsync(api);

        var response = await api.GetAsync($"{E2eEnv.BaseUrl}{HirePath}", new() { MaxRedirects = 0 });
        E2eHttp.EnsureAuthChallengeOrForbidden(response, "HIR-F1 anonymous HireWizard");
    }

    [Trait("Category", "Journey")]
    [SkippableFact]
    public async Task HIR_F2_Outsider_Cannot_Open_Hire_As_Authorized()
    {
        E2eEnv.RequireEnabled();
        E2eSeed.LoadManifest();
        var outsider = E2eSeed.RequirePersona("outsider-tenant-b");
        var password = E2eSeed.ResolvePassword(outsider);

        await _fx.RunTracedAsync(nameof(HIR_F2_Outsider_Cannot_Open_Hire_As_Authorized), async (context, page) =>
        {
            await E2eEnv.EnsureGatewayReachableAsync(context.APIRequest);
            await _fx.LoginAsync(page, outsider.Username, password);

            // HIRE_RBAC_MATRIX: hr-core, the outsider's only role, may view and execute the wizard, so it opens; approving
            // the hire (Step3Approve: hr-management-approver) and completing it (Step4Complete: hr-contracts) are refused
            // by the gateway before HR.Contracts sees the request.
            var wizard = await page.GotoAsync($"{E2eEnv.BaseUrl}{HirePath}",
                new() { WaitUntil = WaitUntilState.DOMContentLoaded });
            Assert.NotNull(wizard);
            E2eHttp.EnsureNotServerError(wizard!, "HIR-F2 HireWizard");
            Assert.True(wizard!.Status == 200, $"HIR-F2: hr-core opens the hire wizard (HrContracts.HireView), got {wizard.Status} at {page.Url}");

            foreach (var action in new[] { "Step3Approve", "Step4Complete" })
            {
                var response = await context.APIRequest.PostAsync(
                    $"{E2eEnv.BaseUrl}{HirePath}/{action}?transactionId={Guid.NewGuid()}",
                    new() { MaxRedirects = 0 });
                await E2eHttp.EnsureRoleForbiddenAsync(response, $"HIR-F2 {action}");
            }
        });
    }

    [Trait("Category", "Journey")]
    [SkippableFact]
    public async Task HIR_F3_Server_Error_Is_Never_Success()
    {
        E2eEnv.RequireEnabled();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var api = (await browser.NewContextAsync()).APIRequest;
        await E2eEnv.EnsureGatewayReachableAsync(api);
        var response = await api.GetAsync($"{E2eEnv.BaseUrl}{HirePath}");
        E2eHttp.EnsureNotServerError(response, "HIR-F3 HireWizard must not return 5xx/503 as success");
    }

    [Trait("Category", "Journey")]
    [SkippableFact]
    public async Task HIR_H1_Authorized_Maker_Reaches_Hire_Surface()
    {
        E2eEnv.RequireEnabled();
        E2eSeed.LoadManifest();
        var maker = E2eSeed.RequirePersona("maker-contracts");
        var password = E2eSeed.ResolvePassword(maker);

        await _fx.RunTracedAsync(nameof(HIR_H1_Authorized_Maker_Reaches_Hire_Surface), async (context, page) =>
        {
            await E2eEnv.EnsureGatewayReachableAsync(context.APIRequest);
            await _fx.LoginAsync(page, maker.Username, password);
            var response = await page.GotoAsync($"{E2eEnv.BaseUrl}{HirePath}",
                new() { WaitUntil = WaitUntilState.DOMContentLoaded });
            Assert.NotNull(response);
            E2eHttp.EnsureNotServerError(response!, "HIR-H1");
            // FUN-001 surface check (QA-H turns it into a real journey): the authorized maker opens the hire page itself.
            Assert.Contains("hr-contracts", page.Url, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(200, response!.Status);
        });
    }
}

/// <summary>QA-004-C: Separation journey — matrix SEP-*.</summary>
[Collection("Playwright")]
public class SeparationJourneyE2ETests
{
    private readonly PlaywrightFixture _fx;
    public SeparationJourneyE2ETests(PlaywrightFixture fx) => _fx = fx;

    // The wizard opens at Step1 (its menu link); the controller has no Index, so the bare path is 404.
    private const string SepPath = "/ui/hr-contracts/SeparationWizard/Step1";

    [Trait("Category", "Journey")]
    [SkippableFact]
    public async Task SEP_F1_Anonymous_Is_Challenged()
    {
        E2eEnv.RequireEnabled();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var api = (await browser.NewContextAsync()).APIRequest;
        await E2eEnv.EnsureGatewayReachableAsync(api);
        var response = await api.GetAsync($"{E2eEnv.BaseUrl}{SepPath}", new() { MaxRedirects = 0 });
        E2eHttp.EnsureAuthChallengeOrForbidden(response, "SEP-F1");
    }

    [Trait("Category", "Journey")]
    [SkippableFact]
    public async Task SEP_F2_Unauthorized_Persona_Denied_Or_Challenged()
    {
        E2eEnv.RequireEnabled();
        var outsider = E2eSeed.RequirePersona("outsider-tenant-b");
        var password = E2eSeed.ResolvePassword(outsider);
        await _fx.RunTracedAsync(nameof(SEP_F2_Unauthorized_Persona_Denied_Or_Challenged), async (context, page) =>
        {
            await E2eEnv.EnsureGatewayReachableAsync(context.APIRequest);
            await _fx.LoginAsync(page, outsider.Username, password);
            // Signed in with hr-core only; Module.HrContracts admits hr-admin, hr-contracts and hr-management-approver.
            var response = await page.GotoAsync($"{E2eEnv.BaseUrl}{SepPath}");
            Assert.NotNull(response);
            await E2eHttp.EnsureRoleForbiddenAsync(response!, "SEP-F2");
        });
    }

    [Trait("Category", "Journey")]
    [SkippableFact]
    public async Task SEP_F3_No_Silent_Server_Error()
    {
        E2eEnv.RequireEnabled();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var api = (await browser.NewContextAsync()).APIRequest;
        await E2eEnv.EnsureGatewayReachableAsync(api);
        var response = await api.GetAsync($"{E2eEnv.BaseUrl}{SepPath}");
        E2eHttp.EnsureNotServerError(response, "SEP-F3");
    }

    [Trait("Category", "Journey")]
    [SkippableFact]
    public async Task SEP_H1_Authorized_Opens_Separation_Surface()
    {
        E2eEnv.RequireEnabled();
        var maker = E2eSeed.RequirePersona("maker-contracts");
        var password = E2eSeed.ResolvePassword(maker);
        await _fx.RunTracedAsync(nameof(SEP_H1_Authorized_Opens_Separation_Surface), async (context, page) =>
        {
            await E2eEnv.EnsureGatewayReachableAsync(context.APIRequest);
            await _fx.LoginAsync(page, maker.Username, password);
            var response = await page.GotoAsync($"{E2eEnv.BaseUrl}{SepPath}");
            Assert.NotNull(response);
            E2eHttp.EnsureNotServerError(response!, "SEP-H1");
            // FUN-002 surface check (QA-H turns it into a real journey): the authorized maker opens the separation page itself.
            Assert.Contains("hr-contracts", page.Url, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(200, response!.Status);
        });
    }
}
