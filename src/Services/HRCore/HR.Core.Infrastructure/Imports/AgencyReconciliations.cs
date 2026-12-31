using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Integration;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.SharedKernel.Imports;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Imports;

/// <summary>Why a signature is not taken. <paramref name="Field"/>: the field of the form it stands beside, empty for the whole form.</summary>
public sealed record SignatureRefusal(string Field, string Text);

/// <summary>PLAN-82 (P-11): the reconciliation of an applied import, asked of the two services now, or as it was signed; and the signature.</summary>
public sealed class AgencyReconciliations(HRCoreDbContext db, ImportBatches batches, IAgencyPresenceClient services)
{
    /// <summary>For this long after a batch was applied, what is missing is taken to be on its way.</summary>
    public static readonly TimeSpan ArrivalTime = TimeSpan.FromHours(1);

    public const string OwnActOnly = "توقيع المطابقة لمدير الموارد البشرية نفسه، لا لمن فوّضه.";
    public const string NotApplied = "لا مطابقة لدفعة لم تُطبَّق.";
    public const string OwnFile = "من رفع الملف لا يوقّع مطابقته.";
    public const string SignedBefore = "وُقّعت هذه المطابقة من قبل، ولا تُوقَّع مرتين.";
    public const string Changed = "تغيّرت الأرقام منذ فُتحت الصفحة. راجعها من جديد ثم وقّع.";
    public const string NoteNeeded = "اكتب ملاحظتك: النتيجة غير مطابقة.";
    public const string NoteTooLong = "الملاحظة أطول من ألف حرف.";

    public static string NotAnswered(IReadOnlyList<string> silent) => $"لم تُجب {string.Join(" ولا ", silent)}، فلا توقَّع المطابقة قبل أن تجيب.";

    public Task<AgencyImportSignature?> SignatureAsync(Guid batchId, CancellationToken ct) =>
        db.AgencyImportSignatures.AsNoTracking().FirstOrDefaultAsync(s => s.BatchId == batchId, ct);

    public async Task<AgencyReconciliation> AskAsync(Guid batchId, CancellationToken ct)
    {
        var subjects = await batches.Rows.AsNoTracking()
            .Where(r => r.BatchId == batchId && r.SubjectId != null && (r.Result == ImportRowResult.Made || r.Result == ImportRowResult.Existing))
            .Select(r => new { r.Part, r.Result, Id = r.SubjectId!.Value }).ToListAsync(ct);
        var units = subjects.Where(s => s.Part == ImportRowPart.Units).Select(s => s.Id).Distinct().Order().ToList();
        var people = subjects.Where(s => s.Part == ImportRowPart.Employees).ToList();
        var added = people.Where(s => s.Result == ImportRowResult.Made).Select(s => s.Id).ToHashSet();
        var existing = people.Select(s => s.Id).Where(id => !added.Contains(id)).ToHashSet();
        var questions = Questions([.. added.Concat(existing).Order()], units);

        var payroll = AskEachAsync(questions, services.AskPayrollAsync, ct);
        var contracts = AskEachAsync(questions, services.AskContractsAsync, ct);
        await Task.WhenAll(payroll, contracts);
        return AgencyReconciliation.Of(
            await batches.TotalsAsync(batchId, ct), added, existing, units.Count,
            await payroll is { } p
                ? new PayrollPresence(
                    [.. p.SelectMany(a => a.WithoutProfile)], [.. p.SelectMany(a => a.WithoutPay)], p.Sum(a => a.VerifiedAccounts),
                    p.Sum(a => a.PendingAccounts), p.Sum(a => a.Units), p[0].Files)
                : null,
            await contracts is { } c
                ? new ContractsPresence(
                    [.. c.SelectMany(a => a.WithoutUnit)], [.. c.SelectMany(a => a.WithoutBalance)], c.Sum(a => a.Units), c[0].Files)
                : null);
    }

    /// <summary>
    /// The signature of who holds the role himself: a delegate decides for another, but signs nothing in his name. The caller gives the role from
    /// the session, or none.
    /// </summary>
    public async Task<SignatureRefusal?> SignAsync(
        ImportBatch batch, ImportActor? signer, string? role, string? note, string? mark, CancellationToken ct)
    {
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (batch.Status != ImportBatchStatus.Applied)
            return new SignatureRefusal(string.Empty, NotApplied);
        if (signer is null)
            return new SignatureRefusal(string.Empty, ImportBatches.NobodyMessage);
        if (role is null)
            return new SignatureRefusal(string.Empty, OwnActOnly);
        if (signer.Id == batch.UploadedBy)
            return new SignatureRefusal(string.Empty, OwnFile);
        if (note is { Length: > AgencyImportSignature.NoteMaxLength })
            return new SignatureRefusal(nameof(AgencyImportSignature.Note), NoteTooLong);
        if (await db.AgencyImportSignatures.AnyAsync(s => s.BatchId == batch.Id, ct))
            return new SignatureRefusal(string.Empty, SignedBefore);
        var numbers = await AskAsync(batch.Id, ct);
        if (!numbers.Answered)
            return new SignatureRefusal(string.Empty, NotAnswered(numbers.Silent));
        if (numbers.Mark() != mark)
            return new SignatureRefusal(string.Empty, Changed);
        if (!numbers.Matched && note is null)
            return new SignatureRefusal(nameof(AgencyImportSignature.Note), NoteNeeded);

        db.AgencyImportSignatures.Add(new AgencyImportSignature
        {
            BatchId = batch.Id,
            SignedBy = signer.Id,
            SignerName = signer.Name ?? signer.Id.ToString("D"),
            SignerRole = role,
            SignedAt = DateTime.UtcNow,
            Note = note,
            Matched = numbers.Matched,
            Numbers = numbers.ToJson()
        });
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateException ex) when (ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            return new SignatureRefusal(string.Empty, SignedBefore);
        }
    }

    /// <summary>The ids, five hundred at a time; the first question asks for the files too, and there is always one.</summary>
    private static List<AgencyPresenceQuestion> Questions(IReadOnlyList<Guid> employees, IReadOnlyList<Guid> units)
    {
        const int size = AgencyPresenceQuestion.MaxIds;
        var count = Math.Max(1, (Math.Max(employees.Count, units.Count) + size - 1) / size);
        return [.. Enumerable.Range(0, count).Select(i =>
            new AgencyPresenceQuestion([.. employees.Skip(i * size).Take(size)], [.. units.Skip(i * size).Take(size)], WithFiles: i == 0))];
    }

    /// <summary>One service's answers in order; none at all when it leaves one question without an answer.</summary>
    private static async Task<List<TAnswer>?> AskEachAsync<TAnswer>(
        List<AgencyPresenceQuestion> questions, Func<AgencyPresenceQuestion, CancellationToken, Task<TAnswer?>> ask, CancellationToken ct)
        where TAnswer : class
    {
        var answers = new List<TAnswer>();
        foreach (var question in questions)
        {
            if (await ask(question, ct) is not { } answer)
                return null;
            answers.Add(answer);
        }

        return answers;
    }
}
