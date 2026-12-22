using HRManagement.SharedKernel.Enums;

namespace IDCard.Domain.Services;

/// <summary>PLAN-77 (P-6): what HR.Core's answer means for a card.</summary>
public enum CardHolderStanding
{
    /// <summary>A card may be issued or replaced.</summary>
    InService,

    /// <summary>HR.Core knows the employee and he is not in service, or HR.Core knows no such employee.</summary>
    NotInService,

    /// <summary>HR.Core did not answer, or answered something IDCard cannot read: refused, never passed.</summary>
    CannotRead,
}

/// <summary>
/// PLAN-77 (P-6): a card is issued or replaced only for an employee who is in service — Active, OnLeave or Seconded — and for one whose
/// appointment is still being completed (PendingActivation: a recruitment hire stays so until the hire, whose identity item needs the card,
/// is complete). Suspended, separated in any way, deceased, merged and anonymised employees get no card.
/// </summary>
public static class CardHolderRules
{
    public const string NotInServiceMessage = "لا تُصدر بطاقة لموظف ليس على رأس عمله";
    public const string CannotReadMessage = "تعذّر التحقق من حالة الموظف؛ أعد المحاولة";

    public static bool IsInService(EmploymentStatus status) => status is
        EmploymentStatus.Active or EmploymentStatus.OnLeave or EmploymentStatus.Seconded or EmploymentStatus.PendingActivation;

    /// <summary>HR.Core's status name; a name IDCard does not know cannot be read.</summary>
    public static CardHolderStanding Decide(string? status) =>
        Enum.TryParse<EmploymentStatus>(status, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed) && !int.TryParse(status, out _)
            ? IsInService(parsed) ? CardHolderStanding.InService : CardHolderStanding.NotInService
            : CardHolderStanding.CannotRead;

    public static string? Refusal(CardHolderStanding standing) => standing switch
    {
        CardHolderStanding.InService => null,
        CardHolderStanding.NotInService => NotInServiceMessage,
        _ => CannotReadMessage,
    };
}
