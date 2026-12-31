using System.Globalization;
using HR.Core.Infrastructure.Imports;
using HR.Core.Web.Models;
using HRManagement.Documents.QuestPdf;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.Localization;
using HRManagement.SharedKernel.Imports;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HR.Core.Web.Services;

/// <summary>PLAN-82 (P-11): the reconciliation on paper, with the box of the HR director's signature — empty until he signs on the page.</summary>
public static class AgencyReconciliationDocument
{
    public const string Title = "مطابقة استيراد بيانات الجهة";
    public const string SignatureHeading = "توقيع مدير الموارد البشرية";
    public const string NotSigned = "لم توقَّع بعد.";

    public static byte[] Generate(AgencyReconciliationPage page, TimeZoneInfo zone)
    {
        HrQuestPdfBootstrap.EnsureInitialized();
        var batch = page.Batch;
        var numbers = page.Numbers;
        string At(DateTime? time) => time is { } t ? HrLocalTime.FormatDateTime(t, zone) : "—";
        return Document.Create(container => container.Page(sheet =>
        {
            sheet.ConfigureOfficialPage(Title, marginPoints: 32);
            sheet.Content().PaddingVertical(10).Column(col =>
            {
                col.Spacing(10);
                col.Item().AlignCenter().Text($"الدفعة {Text(batch.Number)} — {page.ResultText}").Bold().FontSize(14);
                if (numbers.Silent.Count > 0)
                    col.Item().Text($"لم تُجب: {string.Join("، ", numbers.Silent)}.");
                if (page.Arriving)
                    col.Item().Text($"في الطريق إلى الخدمتين: {Text(numbers.ArrivingCount)} من الموظفين.");
                col.Item().FieldTable(
                [
                    ("الملف", batch.FileName),
                    ("أول البصمة (SHA-256)", page.ShortSha256),
                    ("رفعه", $"{batch.UploadedByName ?? "—"} — {At(batch.CreatedAt)}"),
                    ("طبّقه", $"{batch.AppliedByName ?? "—"} — {At(batch.ApplyStartedAt)}"),
                    ("انتهى التطبيق", At(batch.EndedAt))
                ]);

                Heading(col, "ما حواه الملف");
                Table(col, ["الورقة", "في الملف", "أُضيف", "موجود", "مرفوض"],
                    numbers.Source.Select(t => new[] { EnumDisplayExtensions.GetDisplayName(t.Part), Text(t.Source), Text(t.New + t.Made), Text(t.Existing), Text(t.Refused) }));

                Heading(col, "ما وصل إلى كل خدمة من موظفي الدفعة ووحداتها");
                Table(col, ["الخدمة", "ما وصل", "العدد", "من"],
                    page.Received.Select(l => new[] { l.Service, l.What, Text(l.Count), l.Of is { } whole ? Text(whole) : "—" }));

                Heading(col, "ملفات الخدمتين المطبَّقة");
                Table(col, ["الملف", "تاريخ التطبيق", "الأسطر", "أُضيف", "موجود", "مرفوض", "بانتظار الموظف"],
                    (numbers.Payroll?.Files ?? []).Select(f => new[]
                    {
                        $"{EnumDisplayExtensions.GetDisplayName(f.Kind)} {Text(f.Number)} — {EnumDisplayExtensions.GetDisplayName(f.Part)}", At(f.EndedAt), Text(f.Source), Text(f.Made), Text(f.Existing),
                        Text(f.Refused), Text(f.Waiting)
                    }));
                Table(col, ["الأرصدة الافتتاحية", "تاريخ التطبيق", "الأسطر", "أُنشئت", "عُدّلت"],
                    (numbers.Contracts?.Files ?? []).Select(f => new[] { $"سنة {Text(f.Year)}", At(f.AppliedAt), Text(f.Source), Text(f.Made), Text(f.Adjusted) }));

                if (numbers.LackingCount > 0)
                {
                    Heading(col, $"من ينقصه شيء — {Text(numbers.LackingCount)}، منهم {Text(numbers.NewLackingCount)} أضافتهم الدفعة");
                    if (numbers.LackingCount > numbers.Lacking.Count)
                        col.Item().Text($"أول {Text(numbers.Lacking.Count)} منهم:");
                    Table(col, ["الموظف", "أضافته الدفعة", "ينقصه"],
                        numbers.Lacking.Select(l => new[] { page.NameOf(l.Id), l.IsNew ? "نعم" : "لا", AgencyReconciliationPage.LackText(l.Lack) }));
                }

                col.Item().ShowEntire().Border(1).Padding(10).Column(box =>
                {
                    box.Spacing(6);
                    box.Item().Text(SignatureHeading).Bold();
                    if (page.Signature is { } signature)
                    {
                        box.Item().FieldTable(
                        [
                            ("الاسم", signature.SignerName),
                            ("الصفة", signature.SignerRole),
                            ("التاريخ", At(signature.SignedAt)),
                            ("النتيجة عند التوقيع", page.ResultText),
                            ("الملاحظة", signature.Note ?? "—")
                        ]);
                    }
                    else
                    {
                        box.Item().Text(NotSigned);
                        box.Item().FieldTable([("الاسم", " "), ("الصفة", " "), ("التاريخ", " "), ("الملاحظة", " ")]);
                    }
                });
            });
        })).WithMetadata(new DocumentMetadata { Title = Title, Author = HrOfficialDocumentDefaults.OrganizationName }).GeneratePdf();
    }

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static void Heading(ColumnDescriptor col, string text) => col.Item().Text(text).Bold().FontSize(12);

    private static void Table(ColumnDescriptor col, string[] heads, IEnumerable<string[]> rows)
    {
        var lines = rows.ToList();
        if (lines.Count == 0)
        {
            col.Item().Text($"{heads[0]}: لا يوجد.").FontSize(10);
            return;
        }

        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(2);
                for (var i = 1; i < heads.Length; i++)
                    c.RelativeColumn();
            });
            table.Header(h =>
            {
                foreach (var head in heads)
                    h.Cell().Background(Colors.Grey.Lighten3).Padding(3).Text(head).Bold().FontSize(9);
            });
            foreach (var cell in lines.SelectMany(l => l))
                table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(cell).FontSize(9);
        });
    }
}
