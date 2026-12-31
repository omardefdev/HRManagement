using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Imports;
using HRManagement.SharedKernel.Imports;

namespace HR.Core.Web.Models;

/// <summary>One thing a service received, beside how many it was to receive. No whole: a number that is judged against nothing.</summary>
public sealed record ReceivedLine(string Service, string What, int Count, int? Of)
{
    public bool Short => Of is { } whole && Count < whole;
}

/// <summary>PLAN-82 (P-11): the reconciliation of one batch, on the page and on paper: as the services answer now, or as it was signed.</summary>
public sealed record AgencyReconciliationPage(
    ImportBatch Batch, AgencyReconciliation Numbers, AgencyImportSignature? Signature, IReadOnlyDictionary<Guid, string> Names, bool IsUploader)
{
    public const int RefreshEverySeconds = 15;

    public bool Matched => Signature?.Matched ?? Numbers.Matched;

    public string ResultText => Matched ? "مطابق" : "غير مطابق";

    /// <summary>Some of the employees have not reached a service yet, and there was not enough time to say that they will not.</summary>
    public bool Arriving => Signature is null && Numbers.ArrivingCount > 0 && DateTime.UtcNow - (Batch.EndedAt ?? DateTime.MinValue) < AgencyReconciliations.ArrivalTime;

    public string ShortSha256 => Batch.FileSha256.Length > 12 ? Batch.FileSha256[..12] : Batch.FileSha256;

    /// <summary>What the signer typed, when his signature was refused.</summary>
    public string? Note { get; init; }

    public string NameOf(Guid employee) => Names.GetValueOrDefault(employee) ?? "—";

    public IReadOnlyList<ReceivedLine> Received
    {
        get
        {
            var lines = new List<ReceivedLine>();
            if (Numbers.Payroll is { } pay)
            {
                const string service = "الرواتب";
                lines.Add(new(service, "وحدات الدفعة", pay.Units, Numbers.Units));
                lines.Add(new(service, "له ملف راتب", pay.Profiles, Numbers.Employees));
                lines.Add(new(service, "ملف راتبه نافذ براتب ودرجة", pay.Paid, Numbers.Employees));
                lines.Add(new(service, "حسابه المصرفي متحقق منه", pay.VerifiedAccounts, null));
                lines.Add(new(service, "حسابه المصرفي بانتظار التحقق", pay.PendingAccounts, null));
                lines.Add(new(service, "بلا حساب مصرفي", Numbers.Employees - pay.VerifiedAccounts - pay.PendingAccounts, null));
            }

            if (Numbers.Contracts is { } contracts)
            {
                const string service = "عقود الموارد البشرية";
                lines.Add(new(service, "وحدات الدفعة", contracts.Units, Numbers.Units));
                lines.Add(new(service, "وحدته معروفة", contracts.InUnit, Numbers.Employees));
                lines.Add(new(service, "له رصيد إجازات في السنة الحالية", contracts.WithBalance, Numbers.Employees));
            }

            return lines;
        }
    }

    public static string LackText(AgencyLack lack) => string.Join("، ", new[]
    {
        (AgencyLack.PayProfile, "ملف راتب"), (AgencyLack.Pay, "راتب ودرجة"), (AgencyLack.Unit, "وحدة في العقود"), (AgencyLack.Balance, "رصيد إجازات")
    }.Where(l => lack.HasFlag(l.Item1)).Select(l => l.Item2));
}
