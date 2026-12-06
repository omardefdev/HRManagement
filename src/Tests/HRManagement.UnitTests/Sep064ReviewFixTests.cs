using Payroll.Application.Services;
using Payroll.Domain.Entities;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-64's independent review: an installment a final settlement took is refused by a run's write even when the run loaded it before
/// the settlement committed (it is recovered once); a tiered rule's last tier is open, or the service past its last threshold would earn
/// nothing.
/// </summary>
public sealed class Sep064ReviewFixTests
{
    [Fact]
    public void A_run_s_write_refuses_an_installment_a_settlement_took_after_the_run_loaded_it()
    {
        var run = Guid.NewGuid();
        var free = new DeductionRecord { DeductionType = "AdvanceRecovery", Amount = 5_000m };
        PayrollInputTakenException.ThrowIfTaken(free, run);

        var settled = new DeductionRecord { DeductionType = "AdvanceRecovery", Amount = 5_000m, SettledBySettlementId = Guid.NewGuid() };
        Assert.Throws<PayrollInputTakenException>(() => PayrollInputTakenException.ThrowIfTaken(settled, run));

        var otherRun = new DeductionRecord { DeductionType = "AdvanceRecovery", Amount = 5_000m, AppliedInRunId = Guid.NewGuid() };
        Assert.Throws<PayrollInputTakenException>(() => PayrollInputTakenException.ThrowIfTaken(otherRun, run));
        PayrollInputTakenException.ThrowIfTaken(new DeductionRecord { AppliedInRunId = run }, run);
    }

    [Fact]
    public void A_tiered_rule_s_last_tier_is_open()
    {
        Assert.Null(EosGratuityTiers.Problem([new EosGratuityTier(5, 0.5m), new EosGratuityTier(null, 1m)]));
        Assert.NotNull(EosGratuityTiers.Problem([new EosGratuityTier(5, 0.5m), new EosGratuityTier(10, 1m)]));
        Assert.NotNull(EosGratuityTiers.Problem([new EosGratuityTier(null, 1m), new EosGratuityTier(null, 1m)]));
    }
}
