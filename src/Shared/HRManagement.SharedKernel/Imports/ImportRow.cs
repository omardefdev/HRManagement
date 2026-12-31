using System.ComponentModel.DataAnnotations;
using System.Text.Encodings.Web;
using System.Text.Json;
using HRManagement.SharedKernel.Entities;

namespace HRManagement.SharedKernel.Imports;

/// <summary>The part of a file a row stands in. A line of the pay sheet is two rows: the pay's and the account's.</summary>
public enum ImportRowPart
{
    [Display(Name = "الوحدات")]
    Units = 0,

    [Display(Name = "الموظفون")]
    Employees = 1,

    [Display(Name = "الراتب")]
    Pay = 2,

    [Display(Name = "الحساب المصرفي")]
    Account = 3,

    [Display(Name = "تأكيد المصرف")]
    BankConfirmation = 4
}

public enum ImportRowResult
{
    [Display(Name = "لم يُفحص")]
    Unchecked = 0,

    /// <summary>The application will make it.</summary>
    [Display(Name = "جديد")]
    New = 1,

    [Display(Name = "موجود")]
    Existing = 2,

    [Display(Name = "مرفوض")]
    Refused = 3,

    /// <summary>Its employee is not known here yet: no fault, and «إعادة الفحص» looks again.</summary>
    [Display(Name = "بانتظار الموظف")]
    Waiting = 4,

    [Display(Name = "أُضيف")]
    Made = 5
}

/// <summary>One thing the check says of a row: the column, one Arabic sentence, and whether it only warns. It never repeats a personal value.</summary>
public sealed record ImportRowNote(string? Column, string Text, bool Warning = false);

/// <summary>What a row holds until its batch ends: its values by the column's key, and what the reader could not read.</summary>
public sealed record ImportRowContent(IReadOnlyDictionary<string, string> Values, IReadOnlyList<ImportRowNote> Faults)
{
    public string? this[string key] => Values.TryGetValue(key, out var value) ? value : null;

    /// <summary>The same row with what a check found out beside its cells; a value that is none is taken away.</summary>
    public ImportRowContent With(params (string Key, string? Value)[] found)
    {
        var values = new Dictionary<string, string>(Values);
        foreach (var (key, value) in found)
        {
            if (value is null)
                values.Remove(key);
            else
                values[key] = value;
        }

        return this with { Values = values };
    }

    public string ToJson() => JsonSerializer.Serialize(this, ImportRow.Json);

    public static ImportRowContent FromJson(string json) => JsonSerializer.Deserialize<ImportRowContent>(json, ImportRow.Json)!;
}

/// <summary>PLAN-82 (P-5): one row of a batch, its result and why.</summary>
public class ImportRow : BaseEntity
{
    internal static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public Guid BatchId { get; set; }

    public ImportRowPart Part { get; set; }

    /// <summary>The row's number in Excel.</summary>
    public int Number { get; set; }

    /// <summary>A unit's code, or a national number's SHA-256. None where the cell could not be read, and for a bank account's number, of which
    /// nothing is kept but <see cref="KeyShown"/>.</summary>
    [MaxLength(64)]
    public string? Key { get; set; }

    /// <summary>The key as a page shows it: a unit's code, or a number's last four digits (a national number's or an account's).</summary>
    [MaxLength(64)]
    public string? KeyShown { get; set; }

    /// <summary>The unit's code: the unit's own, or the employee's. Not personal, so a search can name it.</summary>
    [MaxLength(50)]
    public string? UnitCode { get; set; }

    /// <summary>The row's values as protected text (<see cref="ImportRowContent"/>), emptied when the batch ends.</summary>
    [AuditRedact]
    public string? Content { get; set; }

    public ImportRowResult Result { get; set; }

    /// <summary><see cref="ImportRowNote"/>s as text; read them with <see cref="GetNotes"/>.</summary>
    public string? Notes { get; set; }

    /// <summary>The unit or the employee the row is about: the one that existed, or the one it made.</summary>
    public Guid? SubjectId { get; set; }

    /// <summary>What the row made: the unit, the employee, the change of pay, the account, or the account it verified.</summary>
    public Guid? MadeId { get; set; }

    public IReadOnlyList<ImportRowNote> GetNotes() =>
        string.IsNullOrEmpty(Notes) ? [] : JsonSerializer.Deserialize<List<ImportRowNote>>(Notes, Json)!;

    public void Conclude(ImportRowResult result, IReadOnlyList<ImportRowNote>? notes = null)
    {
        Result = result;
        Notes = notes is { Count: > 0 } ? JsonSerializer.Serialize(notes, Json) : null;
    }
}
