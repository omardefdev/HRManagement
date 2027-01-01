using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Web.Controllers;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Legal;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-85 (P-12): the real pages of HR.Core. The employee's form says what the agency's file says; a refusal that has no place on a page is
/// said above it, in Arabic and by the field's name; a limit of the model stands at its field.
/// </summary>
public sealed partial class Ux085RefusalHttpTests(Iam052HrCoreScopeHost host) : IClassFixture<Iam052HrCoreScopeHost>
{
    private const string Create = "/Employees/Create";
    private const string Box = "data-hr-unsaid";
    private const string Regime = "ux085-regime";

    [GeneratedRegex("<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex Token();

    private static async Task<string> OpenAsync(HttpClient client, string page) => WebUtility.HtmlDecode(await client.GetStringAsync(page));

    private static async Task<(HttpStatusCode Status, string Page)> PostAsync(HttpClient client, string page, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = Token().Match(await OpenAsync(client, page)).Groups[1].Value;
        using var response = await client.PostAsync(page, new FormUrlEncodedContent(fields));
        return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    /// <summary>What stands beside one field.</summary>
    private static string At(string page, string field) =>
        Regex.Match(page, $"<span[^>]*data-valmsg-for=\"{field}\"[^>]*>(.*?)</span>", RegexOptions.Singleline).Groups[1].Value.Trim();

    private static string NewNumber() => "85" + Random.Shared.NextInt64(100_000_000, 999_999_999).ToString(CultureInfo.InvariantCulture);

    private static string Arabic(string digits) => string.Concat(digits.Select(c => (char)('\u0660' + (c - '0'))));

    private Dictionary<string, string> Person(string number, string birth = "1990-03-15", string? hire = "2020-01-01") => new()
    {
        ["NationalId"] = number,
        ["FirstName"] = "سامر",
        ["LastName"] = "الأحمد",
        ["BirthDate"] = birth,
        ["HireDate"] = hire ?? "",
        ["Gender"] = "Male",
        ["MaritalStatus"] = "Single",
        ["Cadre"] = "Executive",
        ["PrimaryOrgUnitId"] = host.OwnUnit.ToString("D"),
        ["LegalRegimeId"] = Regime
    };

    /// <summary>A regime a person may be given today: the host seeds none.</summary>
    private Task<int> OpenRegimeAsync() => host.WithDbAsync(async db =>
    {
        if (!await db.Set<LegalRegime>().AnyAsync(r => r.LegalRegimeId == Regime))
            db.Add(new LegalRegime { LegalRegimeId = Regime, RegimeName = "نظام الاختبار", IsActive = true, EffectiveFrom = new DateTime(2004, 4, 1, 0, 0, 0, DateTimeKind.Utc) });
        return await db.SaveChangesAsync();
    });

    private Task<Employee?> ByNumberAsync(string number)
    {
        var hash = ImportNationalId.Hash(number);
        return host.WithDbAsync(db => ((HRCoreDbContext)db).Employees.AsNoTracking().SingleOrDefaultAsync(e => e.NationalIdHash == hash));
    }

    [Fact]
    public async Task The_employees_form_says_what_the_agencys_file_says()
    {
        using var client = host.Central();
        await OpenRegimeAsync();
        var number = NewNumber();

        // Typed in Arabic figures: kept as the file keeps it.
        var (status, page) = await PostAsync(client, Create, Person(Arabic(number)));
        Assert.True(status == HttpStatusCode.Redirect, page);
        var saved = (await ByNumberAsync(number))!;
        Assert.Equal(number, saved.NationalId);

        foreach (var (typed, sentence) in new[]
                 {
                     (number[1..], ImportNationalId.TenDigitsMessage),
                     ("85A" + number[3..], ImportNationalId.NotElevenDigitsMessage),
                     (Arabic(number), EmployeesController.NationalIdTaken)
                 })
        {
            (status, page) = await PostAsync(client, Create, Person(typed));
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal(sentence, At(page, "NationalId"));
            // The form comes back with what was typed, and nothing is said twice.
            Assert.Matches($"<input[^>]*name=\"NationalId\"[^>]*value=\"{typed}\"", page);
            Assert.DoesNotContain(Box, page, StringComparison.Ordinal);
        }

        var tomorrow = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        (_, page) = await PostAsync(client, Create, Person(NewNumber(), birth: tomorrow, hire: null));
        Assert.Equal(EmployeeDateRules.BirthInFuture, At(page, "BirthDate"));
        (_, page) = await PostAsync(client, Create, Person(NewNumber(), birth: "2010-01-01", hire: "2024-12-31"));
        Assert.Equal(EmployeeDateRules.HireTooEarly, At(page, "HireDate"));

        // A hire that is still to come is the form's to accept.
        var coming = NewNumber();
        (status, page) = await PostAsync(client, Create, Person(coming, hire: DateTime.UtcNow.AddMonths(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        Assert.True(status == HttpStatusCode.Redirect, page);
        Assert.NotNull(await ByNumberAsync(coming));
    }

    [Fact]
    public async Task An_old_number_stays_while_nobody_changes_it_and_is_not_changed_for_another_wrong_one()
    {
        using var client = host.Central();
        await OpenRegimeAsync();
        var taken = NewNumber();
        var (status, page) = await PostAsync(client, Create, Person(taken));
        Assert.True(status == HttpStatusCode.Redirect, page);
        var old = await host.WithDbAsync(async db =>
        {
            var employee = new Employee
            {
                TenantId = TenantDefaults.DefaultTenantId,
                NationalId = "1234567",
                FirstName = "رنا",
                LastName = "قديم",
                FullName = "رنا قديم",
                BirthDate = new DateTime(2012, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                HireDate = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                PrimaryOrgUnitId = host.OwnUnit
            };
            db.Add(employee);
            await db.SaveChangesAsync();
            return employee.Id;
        });
        var edit = $"/Employees/Edit/{old:D}";
        Dictionary<string, string> Fields(string number, string marital)
        {
            var fields = Person(number, "2012-01-01");
            (fields["Id"], fields["FirstName"], fields["LastName"], fields["MaritalStatus"], fields["CurrentStatus"]) = (old.ToString("D"), "رنا", "قديم", marital, "Active");
            return fields;
        }

        // Neither the number nor the dates, all refused on a new person, stop another change.
        (status, page) = await PostAsync(client, edit, Fields("1234567", "Married"));
        Assert.True(status == HttpStatusCode.Redirect, page);
        Assert.Equal("Married", (await host.WithDbAsync(db => ((HRCoreDbContext)db).Employees.AsNoTracking().SingleAsync(e => e.Id == old))).MaritalStatus.ToString());

        (status, page) = await PostAsync(client, edit, Fields("12345678", "Married"));
        Assert.Equal((HttpStatusCode.OK, ImportNationalId.NotElevenDigitsMessage), (status, At(page, "NationalId")));
        (status, page) = await PostAsync(client, edit, Fields(Arabic(taken), "Married"));
        Assert.Equal((HttpStatusCode.OK, EmployeesController.NationalIdTaken), (status, At(page, "NationalId")));
    }

    [Fact]
    public async Task A_refusal_without_a_place_on_the_page_is_said_above_it_once_and_by_its_name()
    {
        using var client = host.Central();
        Assert.DoesNotContain(Box, await OpenAsync(client, Create), StringComparison.Ordinal);

        // The form shows nothing beside the marital status: the page came back without a word.
        var fields = Person(NewNumber());
        fields["MaritalStatus"] = "nobody";
        fields["NationalId"] = "";
        var (status, page) = await PostAsync(client, Create, fields);
        Assert.Equal(HttpStatusCode.OK, status);
        var box = Regex.Match(page, $"<div[^>]*role=\"alert\"[^>]*{Box}[^>]*>(.*?)</div>", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("لم يُحفظ النموذج:", box, StringComparison.Ordinal);
        Assert.Equal(["الحالة الاجتماعية: القيمة المكتوبة غير مقروءة"], Regex.Matches(box, "<li>(.*?)</li>").Select(m => m.Groups[1].Value));
        // What the page says beside its field is not said again above it.
        Assert.Equal("الرقم الوطني مطلوب", At(page, "NationalId"));
        Assert.DoesNotContain("The value", page, StringComparison.Ordinal);
        Assert.DoesNotContain("field is required", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_limits_and_the_sentences_of_the_model_stand_at_the_fields()
    {
        using var client = host.Central();
        var employee = host.Records[typeof(Employee)].Own;

        var record = await OpenAsync(client, $"/EmploymentRecords/Create?employeeId={employee:D}");
        Assert.Matches("<input[^>]*data-hr-min-from=\"StartDate\"[^>]*name=\"EndDate\"|<input[^>]*name=\"EndDate\"[^>]*data-hr-min-from=\"StartDate\"", record);
        var plan = Regex.Match(await OpenAsync(client, "/WorkforcePlans/Create"), "<input[^>]*name=\"FiscalYear\"[^>]*>").Value;
        Assert.Contains("min=\"2000\"", plan, StringComparison.Ordinal);
        Assert.Contains($"max=\"{DateTime.UtcNow.Year + 5}\"", plan, StringComparison.Ordinal);

        foreach (var address in new[] { Create, $"/EmploymentRecords/Create?employeeId={employee:D}", "/WorkforcePlans/Create", "/FundedPositions/Create", "/RecruitmentRequisitions/Create", "/Evaluations/Create" })
        {
            using var response = await client.GetAsync(address);
            if (response.StatusCode == HttpStatusCode.NotFound)
                continue;
            var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
            // The browser reads the server's sentences: none of them is the framework's English one.
            var english = Regex.Matches(html, "data-val-[a-z]+=\"([^\"]*)\"").Select(m => m.Groups[1].Value)
                .Where(v => Regex.IsMatch(v, "^The (field|value)|must be|is required")).Distinct().ToList();
            Assert.True(english.Count == 0, $"{address}: {string.Join(" | ", english)}");
        }
    }
}
