using System.ComponentModel.DataAnnotations;
using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.MasterData;
using Microsoft.AspNetCore.Mvc;

namespace HRManagement.ArchitectureTests;

/// <summary>PLAN-85 (P-13): one planted defect for each rule of <see cref="InputFieldScanner"/>, beside the same form put right.</summary>
public sealed partial class GuardSelfTests
{
    public sealed class PlantedInput
    {
        [Display(Name = "الموظف")]
        [HrLookup(HrLookupKind.Employee, InService = true)]
        public Guid? EmployeeId { get; set; }

        [HrReference(CatalogKind.Grade, AsOf = nameof(StartsOn))]
        public string? Level { get; set; }

        public DateOnly? StartsOn { get; set; }

        public string? GradeCode { get; set; }

        [Display(Name = "معرّف الوحدة")]
        public string? Unit { get; set; }

        public string? Note { get; set; }

        public List<PlantedLine> Lines { get; set; } = [];
    }

    public sealed class PlantedLine
    {
        public Guid CourseId { get; set; }
        public int Count { get; set; }
    }

    public sealed class PlantedInputController : Controller
    {
        [HttpGet]
        public IActionResult Index(Guid? unit) => Ok(unit);

        [HttpPost]
        public IActionResult Save(PlantedInput input) => this.FormRefusal() is null ? Ok(input) : View(input);

        [HttpPost]
        public IActionResult Assign(Guid id, [HrLookup(HrLookupKind.Employee, InService = true)] Guid? assignedTo) => Ok((id, assignedTo));

        [HttpPost]
        public IActionResult Approve([Bind(Prefix = "Approve")] PlantedLine line) => Ok(line);

        [HttpPost]
        public IActionResult Narrow([Bind("Note")] PlantedInput input) => Ok(input);
    }

    private const string PlantedFolder = "src/Services/Planted/Planted.Web/Views/PlantedInput";

    private static IReadOnlyList<InputFinding> ScanInput(string view, string? partial = null)
    {
        var files = new Dictionary<string, string?> { [$"{PlantedFolder}/Edit.cshtml"] = view, [$"{PlantedFolder}/_Fields.cshtml"] = partial };
        var (findings, unresolved) = InputFieldScanner.ScanView($"{PlantedFolder}/Edit.cshtml", new InputFieldScanner.Views(files.GetValueOrDefault),
            Read("hr-core", typeof(PlantedInputController)), typeof(PlantedInput));
        Assert.Empty(unresolved);
        return findings;
    }

    private static string Save(string fields) => $"<form asp-action=\"Save\" method=\"post\">{fields}</form>";

    [Theory]
    [InlineData("<input asp-for=\"EmployeeId\" class=\"form-control\" />", InputFieldScanner.TypedId)]
    [InlineData("<input type=\"text\" name=\"employeeId\" />", InputFieldScanner.TypedId)]
    [InlineData("<textarea name=\"WatcherIds\"></textarea>", InputFieldScanner.TypedId)]
    [InlineData("<input asp-for=\"Lines[0].CourseId\" />", InputFieldScanner.TypedId)]
    [InlineData("<input asp-for=\"Level\" />", InputFieldScanner.TypedCode)]
    [InlineData("<input type=\"text\" name=\"PositionCode\" />", InputFieldScanner.UndeclaredCode)]
    [InlineData("<hr-picker name=\"EmployeeId\" lookup=\"Employee\" />", InputFieldScanner.OtherDeclaration)]
    [InlineData("<hr-picker name=\"EmployeeId\" lookup=\"OrgUnit\" in-service=\"true\" />", InputFieldScanner.OtherDeclaration)]
    [InlineData("<hr-picker name=\"Level\" reference=\"Grade\" />", InputFieldScanner.OtherDeclaration)]
    [InlineData("<hr-picker name=\"Note\" lookup=\"Employee\" />", InputFieldScanner.OtherDeclaration)]
    [InlineData("<select name=\"EmployeeId\" data-hr-picker=\"org-unit\"></select>", InputFieldScanner.OtherDeclaration)]
    [InlineData("<input type=\"hidden\" name=\"Model.Note\" />", InputFieldScanner.DeadForm)]
    [InlineData("<label for=\"x\">معرّف الموظف</label>", InputFieldScanner.AsksForAnId)]
    [InlineData("<input asp-for=\"Note\" placeholder=\"أدخل معرف السجل\" />", InputFieldScanner.AsksForAnId)]
    [InlineData("<select asp-for=\"Unit\"></select>", InputFieldScanner.AsksForAnId)]
    public void A_planted_field_is_found_by_its_rule(string field, string rule) =>
        Assert.Equal(rule, Assert.Single(ScanInput(Save(field))).Rule);

    [Theory]
    [InlineData("<hr-picker asp-for=\"EmployeeId\" /><input type=\"hidden\" asp-for=\"EmployeeId\" />")]
    [InlineData("<hr-picker name=\"EmployeeId\" lookup=\"HrLookupKind.Employee\" in-service=\"true\" />")]
    [InlineData("<hr-picker name=\"Level\" reference=\"CatalogKind.Grade\" as-of=\"StartsOn\" />")]
    [InlineData("<select name=\"EmployeeId\" data-hr-picker=\"employee\"></select>")]
    [InlineData("<input asp-for=\"GradeCode\" readonly />")]
    [InlineData("<input type=\"hidden\" name=\"Lines.Index\" value=\"0\" /><input asp-for=\"Lines[0].Count\" /><input name=\"input.Note\" />")]
    [InlineData("<label for=\"x\">المصرف المعرّف</label><input asp-for=\"Note\" /><input asp-for=\"StartsOn\" />")]
    [InlineData("@* <input asp-for=\"EmployeeId\" /> *@")]
    public void The_same_form_put_right_passes(string fields) => Assert.Empty(ScanInput(Save(fields)));

    [Fact]
    public void A_field_is_found_in_a_filter_in_a_part_and_outside_a_form_and_a_small_form_is_held_to_its_parameter()
    {
        Assert.Equal(InputFieldScanner.TypedId, Assert.Single(ScanInput("<form method=\"get\" asp-action=\"Index\"><input name=\"unit\" /></form>")).Rule);
        var inPart = Assert.Single(ScanInput(Save("<partial name=\"_Fields\" />"), "<input name=\"EmployeeId\" />"));
        Assert.Equal((InputFieldScanner.TypedId, $"{PlantedFolder}/_Fields.cshtml"), (inPart.Rule, inPart.Place));
        Assert.Equal(InputFieldScanner.TypedId, Assert.Single(ScanInput("<input form=\"elsewhere\" asp-for=\"EmployeeId\" />")).Rule);

        const string small = "<form asp-action=\"Assign\" asp-route-id=\"1\" method=\"post\">{0}</form>";
        Assert.Equal(InputFieldScanner.OtherDeclaration, Assert.Single(ScanInput(small.Replace("{0}", "<hr-picker name=\"assignedTo\" lookup=\"Employee\" />"))).Rule);
        Assert.Empty(ScanInput(small.Replace("{0}", "<hr-picker name=\"assignedTo\" lookup=\"Employee\" in-service=\"true\" />")));

        const string approve = "<form asp-action=\"Approve\" method=\"post\"><input name=\"{0}.Count\" /></form>";
        Assert.Equal(InputFieldScanner.DeadForm, Assert.Single(ScanInput(approve.Replace("{0}", "Approval"))).Rule);
        Assert.Empty(ScanInput(approve.Replace("{0}", "Approve")));
    }

    [Fact]
    public void A_form_whose_action_is_not_there_is_listed()
    {
        var (_, unresolved) = InputFieldScanner.ScanView($"{PlantedFolder}/Edit.cshtml",
            new InputFieldScanner.Views(_ => "<form asp-action=\"Gone\" method=\"post\"></form>\n<form asp-action=\"@(true ? \"Save\" : \"Assign\")\" method=\"post\"></form>"),
            Read("hr-core", typeof(PlantedInputController)), typeof(PlantedInput));
        Assert.Equal("Gone", Assert.Single(unresolved).Action);
    }

    [Fact]
    public void A_posted_code_without_a_declaration_is_found_and_one_the_action_does_not_take_is_not()
    {
        var found = InputFieldScanner.UndeclaredCodes(Read("hr-core", typeof(PlantedInputController))).ToList();
        Assert.Equal(["PlantedInput.GradeCode"], found.Select(f => f.Place));
        Assert.Empty(InputFieldScanner.UndeclaredCodes(Read("hr-core", typeof(PlantedInputController)).Where(a => a.Method.Name == nameof(PlantedInputController.Narrow))));
    }

    [Fact]
    public void A_refusal_that_no_action_reads_is_found_also_through_a_method_of_the_class()
    {
        const string source = """
            public IActionResult Save(PlantedInput input) => this.FormRefusal() is null ? Ok(input) : View(input);
            public IActionResult Assign(Guid id, Guid? assignedTo) { {0} }
            private IActionResult Keep(Guid id) { if (!ModelState.IsValid) return BadRequest(); return Ok(); }
            """;
        IReadOnlyList<InputFinding> Unread(string body) =>
            [.. InputFieldScanner.UnreadRefusals(Read("hr-core", typeof(PlantedInputController)).Where(a => a.Method.Name != nameof(PlantedInputController.Narrow)), _ => source.Replace("{0}", body))];
        var found = Unread("return Ok(\"ModelState\"); ");
        Assert.Equal((InputFieldScanner.UnreadRefusal, "PlantedInput.Assign", "assignedTo"), (Assert.Single(found).Rule, found[0].Place, found[0].Field));
        Assert.Empty(Unread("if (this.FormRefusal() is { } refusal) return BadRequest(refusal); return Ok();"));
        Assert.Empty(Unread("return Keep(id);"));
    }

    [Theory]
    [InlineData("ViewBag.Units = new SelectList(await db.Units.OrderBy(u => u.Name).Take(50).ToListAsync(), \"Id\", \"Name\");")]
    [InlineData("var units = await db.Units.Take(SearchFilterBase.MaxPageSize).ToListAsync(); ViewBag.Units = new SelectList(units, \"Id\", \"Name\");")]
    [InlineData("var units = await db.Units.Take(50).ToListAsync(); ViewBag.Units = units.Select(u => new SelectListItem(u.Name, u.Code)).ToList();")]
    [InlineData("var rows = await db.Rows.Take(SearchFilterBase.LookupMaxPageSize).ToListAsync();")]
    public void A_list_cut_in_silence_is_found(string statement) =>
        Assert.Equal(InputFieldScanner.CutList, Assert.Single(InputFieldScanner.CutLists("src/X.Web/Controllers/UnitsController.cs", $"class C {{ void M() {{ {statement} }} }}")).Rule);

    [Theory]
    [InlineData("ViewBag.Units = await HrOptionList.ReadAsync(db.Units.OrderBy(u => u.Name), u => u.Id, u => u.Name);")]
    [InlineData("var rows = await db.Rows.Take(SearchFilterBase.MaxPageSize).ToListAsync(); return View(rows);")]
    [InlineData("// new SelectList(units.Take(50))")]
    public void A_list_read_whole_or_a_page_of_rows_passes(string statement) =>
        Assert.Empty(InputFieldScanner.CutLists("src/X.Web/Controllers/UnitsController.cs", $"class C {{ void M() {{ {statement}\n }} }}"));
}
