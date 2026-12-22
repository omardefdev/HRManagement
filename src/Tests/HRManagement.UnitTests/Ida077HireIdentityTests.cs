using System.Reflection;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Web.Controllers;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;

namespace HRManagement.UnitTests;

/// <summary>PLAN-77 (P-8, D-77-2): the hire's identity item completed by hand — its rule at its boundaries, and who may press it.</summary>
public sealed class Ida077HireIdentityTests
{
    private static ServiceTransaction Hire(ServiceTransactionState state)
    {
        var txn = new ServiceTransaction { TransactionType = ServiceTransactionType.Appointment };
        typeof(ServiceTransaction).GetProperty(nameof(ServiceTransaction.State))!.SetValue(txn, state);
        return txn;
    }

    private static HireChecklist Item(bool completed = false) => new() { Step = HireStep.IdentityIssued, IsCompleted = completed };

    [Theory]
    [InlineData(null, "سبب")]
    [InlineData("قرار 12", null)]
    [InlineData(" ", "سبب")]
    [InlineData("قرار 12", "  ")]
    public void Evidence_and_reason_are_both_required(string? evidence, string? reason) =>
        Assert.Equal(HireWorkflowRules.IdentityManualFieldsMessage,
            HireWorkflowRules.IdentityManualCompletionRefusal(Hire(ServiceTransactionState.Executing), Item(), evidence, reason));

    [Theory]
    [InlineData(ServiceTransactionState.Cancelled)]
    [InlineData(ServiceTransactionState.Archived)]
    [InlineData(ServiceTransactionState.Rejected)]
    public void A_cancelled_rejected_or_archived_hire_is_refused(ServiceTransactionState state) =>
        Assert.Equal(HireWorkflowRules.IdentityManualClosedHireMessage,
            HireWorkflowRules.IdentityManualCompletionRefusal(Hire(state), Item(), "قرار 12", "لا بطاقة لهذه الفئة"));

    [Fact]
    public void A_completed_item_or_none_is_refused_and_an_open_one_on_an_open_hire_passes()
    {
        var hire = Hire(ServiceTransactionState.InProcess);
        Assert.Equal(HireWorkflowRules.IdentityManualDoneMessage,
            HireWorkflowRules.IdentityManualCompletionRefusal(hire, Item(completed: true), "قرار 12", "سبب"));
        Assert.Equal(HireWorkflowRules.IdentityManualNoItemMessage, HireWorkflowRules.IdentityManualCompletionRefusal(hire, null, "قرار 12", "سبب"));
        Assert.Null(HireWorkflowRules.IdentityManualCompletionRefusal(hire, Item(), "قرار 12", "لا بطاقة لهذه الفئة"));
    }

    [Fact]
    public void Only_a_management_approver_may_press_it_and_the_gateway_names_the_same_policy()
    {
        var action = typeof(HireWizardController).GetMethod(nameof(HireWizardController.CompleteIdentityStep))!;
        Assert.Equal(HrManagementPolicies.HrManagementApprove, action.GetCustomAttribute<AuthorizeAttribute>()?.Policy);

        var gateway = global::System.IO.File.ReadAllText(Path.Combine(HRManagement.TestSupport.RepoPaths.Root,
            "src", "Shared", "HRManagement.ServiceDefaults", "GatewayPathAuthorizationMiddleware.cs"));
        var rule = gateway[gateway.IndexOf("\"/CompleteIdentityStep\"", StringComparison.Ordinal)..];
        Assert.StartsWith("\"/CompleteIdentityStep\", StringComparison.OrdinalIgnoreCase)))\n                policy = HrManagementPolicies.HrManagementApprove;",
            rule.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
    }
}
