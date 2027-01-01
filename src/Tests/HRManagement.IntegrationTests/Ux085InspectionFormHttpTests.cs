using System.Net;
using System.Text.RegularExpressions;
using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.Web.Shared.TagHelpers;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-85 (P1, P-4, P-6): one form end to end — the inspection's lead inspector — in HR.Core's own host: the picker the declaration writes, the
/// save of a person the list offers, and the refusals of one who has left, of another branch's and of nobody, each under the field, by its
/// name, with everything typed kept.
/// </summary>
public sealed partial class Ux085InspectionFormHttpTests(Iam052HrCoreScopeHost host) : IClassFixture<Iam052HrCoreScopeHost>
{
    private const string Page = "/FieldInspectionVisits/Create";
    private const string Field = "قائد التفتيش";

    [GeneratedRegex("<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex Token();

    [GeneratedRegex("<select[^>]*name=\"LeadInspectorId\"[^>]*>.*?</select>", RegexOptions.Singleline)]
    private static partial Regex Picker();

    private static async Task<(HttpStatusCode Status, string Page)> PostAsync(HttpClient client, Guid inspector, string mark)
    {
        var token = Token().Match(await client.GetStringAsync(Page)).Groups[1].Value;
        using var response = await client.PostAsync(Page, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["LeadInspectorId"] = inspector.ToString("D"),
            ["Title"] = "زيارة",
            ["VisitDate"] = "2026-12-01",
            ["Summary"] = mark,
            ["__RequestVerificationToken"] = token
        }));
        return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    private Task<List<FieldInspectionVisit>> SavedAsync(string mark) =>
        host.WithDbAsync(async db => await ((HRCoreDbContext)db).FieldInspectionVisits.AsNoTracking().Where(v => v.Summary == mark).ToListAsync());

    [Fact]
    public async Task The_page_writes_the_picker_its_field_declares()
    {
        using var client = host.Central();

        var page = await client.GetStringAsync(Page);
        var select = WebUtility.HtmlDecode(Picker().Match(page).Value);

        Assert.Contains("data-hr-picker=\"employee\"", select, StringComparison.Ordinal);
        Assert.Contains("data-hr-in-service=\"true\"", select, StringComparison.Ordinal);
        Assert.Contains("id=\"LeadInspectorId\"", select, StringComparison.Ordinal);
        Assert.Contains("data-valmsg-for=\"LeadInspectorId\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("selected", select, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_person_the_list_offers_is_saved_by_a_central_and_by_a_branch_user()
    {
        var (own, foreign) = host.Records[typeof(Employee)];
        foreach (var (client, inspector) in new[] { (host.Central(), foreign), (host.Restricted(), own) })
        {
            using (client)
            {
                var mark = Guid.NewGuid().ToString("N");
                var (status, _) = await PostAsync(client, inspector, mark);
                Assert.Equal(HttpStatusCode.Redirect, status);
                Assert.Equal(inspector, Assert.Single(await SavedAsync(mark)).LeadInspectorId);
            }
        }
    }

    [Fact]
    public async Task One_who_has_left_and_nobody_are_refused_under_the_field_and_the_form_keeps_what_was_typed()
    {
        var left = await host.WithDbAsync(async db =>
        {
            var employee = new Employee
            {
                TenantId = TenantDefaults.DefaultTenantId,
                FirstName = "مغادر",
                LastName = "الاختبار",
                FullName = "مغادر الاختبار",
                NationalId = $"8{Random.Shared.NextInt64(1_000_000_000, 9_999_999_999)}",
                BirthDate = new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                CurrentStatus = EmploymentStatus.Resigned,
                PrimaryOrgUnitId = host.OwnUnit
            };
            db.Add(employee);
            await db.SaveChangesAsync();
            return employee.Id;
        });
        using var client = host.Central();

        foreach (var (inspector, sentence) in new[]
                 {
                     (left, PickedValueFilter.LeftMessage(Field)),
                     (Guid.NewGuid(), $"{Field}: القيمة المختارة غير موجودة أو غير نافذة في ")
                 })
        {
            var mark = Guid.NewGuid().ToString("N");
            var (status, page) = await PostAsync(client, inspector, mark);

            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Contains(sentence, page, StringComparison.Ordinal);
            Assert.Contains(mark, page, StringComparison.Ordinal);
            var select = Picker().Match(page).Value;
            Assert.Contains($"value=\"{inspector:D}\"", select, StringComparison.Ordinal);
            Assert.Contains(HrPickerTagHelper.StoredValue, select, StringComparison.Ordinal);
            Assert.Empty(await SavedAsync(mark));
        }
    }

    [Fact]
    public async Task Another_branchs_person_is_like_nobody_to_a_branch_user()
    {
        var foreign = host.Records[typeof(Employee)].Foreign;
        using var client = host.Restricted();
        var mark = Guid.NewGuid().ToString("N");

        var (another, _) = await PostAsync(client, foreign, mark);
        var (nobody, _) = await PostAsync(client, Guid.NewGuid(), mark);

        Assert.Equal(nobody, another);
        Assert.NotEqual(HttpStatusCode.Redirect, another);
        Assert.Empty(await SavedAsync(mark));
    }
}
