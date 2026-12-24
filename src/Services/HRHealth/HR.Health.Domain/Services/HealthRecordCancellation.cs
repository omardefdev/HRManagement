namespace HR.Health.Domain.Services;

/// <summary>A health record that is cancelled with its reason instead of deleted (PLAN-79, P-6).</summary>
public interface ICancellableHealthRecord
{
    bool IsCancelled { get; set; }

    DateTime? CancelledAt { get; set; }

    string? CancellationReason { get; set; }
}

/// <summary>
/// PLAN-79 (P-6, G-TBH-10): a periodic check, a workplace accident and an insurance contract are never deleted. A cancellation with a
/// required reason replaces the delete, as a medical record's does: the row stays in its list, marked «ملغى», and takes no further edit.
/// </summary>
public static class HealthRecordCancellation
{
    public const int ReasonMaxLength = 500;

    public const string ReasonRequiredMessage = "سبب الإلغاء مطلوب";
    public const string AlreadyCancelledMessage = "السجل ملغى مسبقاً";
    public const string CancelledRecordMessage = "السجل ملغى، فلا يُعدَّل";
    public const string CancelledMark = "ملغى";

    /// <summary>Cancels the record with its reason; returns the refusal's message, or null when it was cancelled.</summary>
    public static string? Cancel(ICancellableHealthRecord record, string? reason, DateTime utcNow)
    {
        if (record.IsCancelled)
            return AlreadyCancelledMessage;
        var text = reason?.Trim();
        if (string.IsNullOrEmpty(text))
            return ReasonRequiredMessage;
        record.IsCancelled = true;
        record.CancelledAt = utcNow;
        record.CancellationReason = text.Length <= ReasonMaxLength ? text : text[..ReasonMaxLength];
        return null;
    }
}
