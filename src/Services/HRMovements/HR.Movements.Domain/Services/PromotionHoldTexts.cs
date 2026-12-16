using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;

namespace HR.Movements.Domain.Services;

/// <summary>PLAN-74 (P-6): what an approved promotion's page says about its held position.</summary>
public static class PromotionHoldTexts
{
    public const string Waiting = "بانتظار تأكيد حجز المنصب";
    public const string Refused = "لم يُحجز منصب للترفيع";

    public static string? Of(PromotionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.HoldState switch
        {
            PromotionHoldState.Requested => Waiting,
            PromotionHoldState.Held => $"المنصب المحجوز للترفيع: {request.HeldPositionCode}",
            PromotionHoldState.Refused => $"{Refused}: {request.HoldRefusal}",
            PromotionHoldState.Released => "أُفرج عن المنصب المحجوز",
            PromotionHoldState.Occupied => $"شغل الموظف المنصب {request.HeldPositionCode}",
            _ => null,
        };
    }
}
