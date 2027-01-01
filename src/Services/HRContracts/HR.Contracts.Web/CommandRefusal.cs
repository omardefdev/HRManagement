using FluentValidation;

namespace HR.Contracts.Web;

/// <summary>
/// PLAN-85 (P-12): the sentence of a command that was refused. A refusal's texts are written for the user, by the command's rules or by its
/// validator; <c>SafeClientError.ForUser</c> knows no such exception and used to say «تعذر إتمام العملية» in their place.
/// </summary>
public static class CommandRefusal
{
    public static string Sentence(this ValidationException refusal) =>
        refusal.Errors.Any() ? string.Join(" ", refusal.Errors.Select(e => e.ErrorMessage).Distinct(StringComparer.Ordinal)) : refusal.Message;
}
