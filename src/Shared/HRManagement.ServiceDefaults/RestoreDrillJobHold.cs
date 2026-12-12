using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace HRManagement.ServiceDefaults;

/// <summary>
/// PLAN-70 (P-8, AC-OPS-70f): a restored system (a restore drill) must not let its time-driven jobs act on the restored data
/// before the operator declares it ready. The jobs that already have their own switch are turned off by the drill's compose
/// overlay (docker-compose.restore-drill.yml); the jobs that had none read this one shared switch:
/// <c>Deployment:RestoreDrill:HoldJobsUntilUtc</c> = a UTC time (<c>2026-12-11T18:00:00Z</c>). While "now" is before it,
/// a held job skips its cycle and logs why. It can never stay on by mistake: the production configuration guard stops the
/// start, naming the key, when its value is not a UTC time or holds longer than <see cref="MaxHold"/> from the start; once
/// the time passes the jobs run again. No production or demo file sets it.
/// </summary>
public static class RestoreDrillJobHold
{
    public const string HoldUntilKey = "Deployment:RestoreDrill:HoldJobsUntilUtc";

    /// <summary>The longest hold the guard accepts, counted from the process start.</summary>
    public static readonly TimeSpan MaxHold = TimeSpan.FromHours(24);

    /// <summary>A UTC time in the round-trip or <c>yyyy-MM-ddTHH:mm:ssZ</c> form; anything else is not a hold.</summary>
    public static bool TryParse(string? value, out DateTimeOffset until)
    {
        until = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;
        var text = value.Trim();
        if (!text.EndsWith('Z'))
            return false;
        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out until);
    }

    /// <summary>
    /// True while the configured hold lies after <paramref name="now"/> and no further than <see cref="MaxHold"/> ahead: a
    /// longer value is no hold at all (the production guard refuses it at start; elsewhere it is ignored).
    /// </summary>
    public static bool IsHeld(IConfiguration configuration, DateTimeOffset now, out DateTimeOffset until) =>
        TryParse(configuration[HoldUntilKey], out until) && now < until && until - now <= MaxHold;

    /// <summary>
    /// The guard's rule: null when the key is empty or a valid hold; otherwise the reason (Arabic and English), never the
    /// value.
    /// </summary>
    public static (string Ar, string En)? Problem(string? value, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        if (!TryParse(value, out var until))
            return ("ليست وقتاً بتوقيت UTC (مثل 2026-12-11T18:00:00Z)", "is not a UTC time (for example 2026-12-11T18:00:00Z)");
        if (until - now > MaxHold)
            return ("تعلّق المهام أكثر من 24 ساعة: لا تُضبط إلا لتمرين استعادة", "holds the jobs more than 24 hours: it is set only for a restore drill");
        return null;
    }

    /// <summary>
    /// For a job's cycle: true (and one log line) when the cycle must be skipped. A job without its own switch calls it before
    /// it acts.
    /// </summary>
    public static bool SkipCycle(IConfiguration? configuration, TimeProvider? clock, ILogger logger, string job)
    {
        if (configuration is null)
            return false;
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        if (!IsHeld(configuration, now, out var until))
            return false;
        logger.LogInformation(
            "{Job}: held by the restore drill until {Until:O} ({Key}); the cycle is skipped until the drill is declared ready.",
            job, until, HoldUntilKey);
        return true;
    }
}
