using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HRManagement.SharedKernel.Enums;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-72 (P-3 0.3, P-4): the whole table of employee movements — D-72-1 (what is open) and D-72-2 (what conflicts with
/// what), for the five kinds, in both orders, on periods that touch, overlap, contain and follow, in every state. The first
/// case reproduces G-MOV-03: the old gate refused a second transfer to an employee whose first one was executed.
/// </summary>
public class Mov072ConflictRulesTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly Guid Employee = Guid.NewGuid();

    private static readonly MovementKind[] AllKinds =
        [MovementKind.Transfer, MovementKind.Secondment, MovementKind.Loan, MovementKind.Delegation, MovementKind.Promotion];

    private static OpenMovement Transfer(MovementState state, DateOnly effective, string? source = "law50", string? target = null) =>
        new(MovementKind.Transfer, Guid.NewGuid(), Employee, state, effective, null, source, target);

    private static OpenMovement Temporary(MovementKind kind, MovementState state, DateOnly first, DateOnly last) =>
        new(kind, Guid.NewGuid(), Employee, state, first, last.AddDays(1));

    private static OpenMovement Promotion(MovementState state, DateOnly effective) =>
        new(MovementKind.Promotion, Guid.NewGuid(), Employee, state, effective, null, "law50");

    /// <summary>A movement of <paramref name="kind"/> open today, whose period covers today and the next 90 days.</summary>
    private static OpenMovement OpenOf(MovementKind kind, bool crossRegime = false) => kind switch
    {
        MovementKind.Transfer => Transfer(MovementState.Approved, Today, "law50", crossRegime ? "law1" : null),
        MovementKind.Promotion => Promotion(MovementState.Pending, Today),
        _ => Temporary(kind, MovementState.Approved, Today, Today.AddDays(90)),
    };

    private static IReadOnlyList<MovementConflict> Find(OpenMovement candidate, params OpenMovement[] others) =>
        MovementConflictRules.FindConflicts(candidate, others, MovementConflictRules.DecisionDate(candidate, Today));

    [Fact]
    public void An_executed_transfer_does_not_block_a_second_transfer_of_the_same_employee()
    {
        // G-MOV-03 as the baseline reproduced it (P-3 0.3): the old rule answered «conflict» here.
        var executed = new TransferRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = Employee,
            FromOrgUnitId = Guid.NewGuid(),
            ToOrgUnitId = Guid.NewGuid(),
            Status = ApprovalStatus.Executed,
            EffectiveDate = Today.AddDays(-30)
        };
        var second = new TransferRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = Employee,
            FromOrgUnitId = executed.ToOrgUnitId,
            ToOrgUnitId = Guid.NewGuid(),
            Status = ApprovalStatus.Approved,
            EffectiveDate = Today
        };

        Assert.Empty(Find(OpenMovement.From(second), OpenMovement.From(executed)));
    }

    public static TheoryData<MovementKind, MovementState, int, bool> OpenStates()
    {
        // kind, state, last day relative to today (temporaries), open today?
        var data = new TheoryData<MovementKind, MovementState, int, bool>
        {
            { MovementKind.Transfer, MovementState.Pending, 0, false },
            { MovementKind.Transfer, MovementState.Approved, 0, true },
            { MovementKind.Transfer, MovementState.Executed, 0, false },
            { MovementKind.Transfer, MovementState.Rejected, 0, false },
            { MovementKind.Transfer, MovementState.Cancelled, 0, false },
            { MovementKind.Promotion, MovementState.Pending, 0, true },
            { MovementKind.Promotion, MovementState.Approved, 0, true },
            { MovementKind.Promotion, MovementState.Executed, 0, false },
            { MovementKind.Promotion, MovementState.Cancelled, 0, false },
        };
        foreach (var kind in new[] { MovementKind.Secondment, MovementKind.Loan, MovementKind.Delegation })
        {
            data.Add(kind, MovementState.Pending, 30, false);
            data.Add(kind, MovementState.Approved, 30, true);
            data.Add(kind, MovementState.Active, 30, true);
            data.Add(kind, MovementState.Active, 0, true);       // its last day is today
            data.Add(kind, MovementState.Active, -1, false);     // ended yesterday, nobody closed it
            data.Add(kind, MovementState.Approved, -1, false);
            data.Add(kind, MovementState.Closed, 30, false);
            data.Add(kind, MovementState.Cancelled, 30, false);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(OpenStates))]
    public void Open_follows_D72_1(MovementKind kind, MovementState state, int lastDayFromToday, bool open)
    {
        var movement = kind switch
        {
            MovementKind.Transfer => Transfer(state, Today.AddDays(-10)),
            MovementKind.Promotion => Promotion(state, Today.AddDays(-10)),
            _ => Temporary(kind, state, Today.AddDays(-60), Today.AddDays(lastDayFromToday)),
        };

        Assert.Equal(open, MovementConflictRules.IsOpen(movement, Today));
    }

    public static TheoryData<MovementKind, MovementKind, bool, MovementConflictRule?> EveryPair()
    {
        // candidate, other, cross-regime transfer?, the rule (null: no conflict) — every ordered pair of the five kinds.
        var data = new TheoryData<MovementKind, MovementKind, bool, MovementConflictRule?>();
        foreach (var candidate in AllKinds)
        {
            foreach (var other in AllKinds)
            {
                foreach (var cross in new[] { false, true })
                {
                    if (cross && candidate != MovementKind.Transfer && other != MovementKind.Transfer)
                        continue;
                    data.Add(candidate, other, cross, Expected(candidate, other, cross));
                }
            }
        }

        return data;

        static MovementConflictRule? Expected(MovementKind a, MovementKind b, bool cross)
        {
            bool temporary(MovementKind k) => k is MovementKind.Secondment or MovementKind.Loan or MovementKind.Delegation;
            if (a == MovementKind.Transfer && b == MovementKind.Transfer) return MovementConflictRule.TwoOpenTransfers;
            if (temporary(a) && temporary(b)) return MovementConflictRule.OverlappingTemporaryPeriods;
            if ((a == MovementKind.Transfer && temporary(b)) || (temporary(a) && b == MovementKind.Transfer))
                return MovementConflictRule.TransferMeetsTemporary;
            if (cross && ((a == MovementKind.Promotion && b == MovementKind.Transfer) || (a == MovementKind.Transfer && b == MovementKind.Promotion)))
                return MovementConflictRule.PromotionMeetsCrossRegimeTransfer;
            return null;
        }
    }

    [Theory]
    [MemberData(nameof(EveryPair))]
    public void Every_pair_of_kinds_in_both_orders(MovementKind candidate, MovementKind other, bool crossRegime, MovementConflictRule? rule)
    {
        var conflicts = Find(OpenOf(candidate, crossRegime), OpenOf(other, crossRegime));

        if (rule is null)
        {
            Assert.Empty(conflicts);
        }
        else
        {
            var conflict = Assert.Single(conflicts);
            Assert.Equal(rule, conflict.Rule);
        }
    }

    public static TheoryData<MovementKind, MovementKind> TemporaryPairs()
    {
        var data = new TheoryData<MovementKind, MovementKind>();
        foreach (var a in new[] { MovementKind.Secondment, MovementKind.Loan, MovementKind.Delegation })
            foreach (var b in new[] { MovementKind.Secondment, MovementKind.Loan, MovementKind.Delegation })
                data.Add(a, b);
        return data;
    }

    [Theory]
    [MemberData(nameof(TemporaryPairs))]
    public void Two_temporary_periods_conflict_only_when_they_overlap(MovementKind a, MovementKind b)
    {
        var start = Today.AddDays(10);
        var first = Temporary(b, MovementState.Approved, start, start.AddDays(29));                  // days 10..39

        // Touching: one ends on D, the next starts on D + 1, in both orders.
        Assert.Empty(Find(Temporary(a, MovementState.Approved, start.AddDays(30), start.AddDays(60)), first));
        Assert.Empty(Find(Temporary(a, MovementState.Approved, start.AddDays(-20), start.AddDays(-1)), first));
        // Following, with a gap.
        Assert.Empty(Find(Temporary(a, MovementState.Approved, start.AddDays(45), start.AddDays(80)), first));
        // Sharing one day, overlapping, contained, containing.
        Assert.Single(Find(Temporary(a, MovementState.Approved, start.AddDays(29), start.AddDays(60)), first));
        Assert.Single(Find(Temporary(a, MovementState.Approved, start.AddDays(-5), start.AddDays(5)), first));
        Assert.Single(Find(Temporary(a, MovementState.Approved, start.AddDays(5), start.AddDays(6)), first));
        Assert.Single(Find(Temporary(a, MovementState.Approved, start.AddDays(-5), start.AddDays(90)), first));
        // An active one is as open as an approved one.
        var active = Temporary(b, MovementState.Active, Today.AddDays(-5), Today.AddDays(20));
        Assert.Single(Find(Temporary(a, MovementState.Approved, Today.AddDays(20), Today.AddDays(30)), active));
        Assert.Empty(Find(Temporary(a, MovementState.Approved, Today.AddDays(21), Today.AddDays(30)), active));
    }

    [Theory]
    [InlineData(MovementKind.Secondment)]
    [InlineData(MovementKind.Loan)]
    [InlineData(MovementKind.Delegation)]
    public void A_transfer_meets_a_temporary_movement_from_its_effective_date_while_it_is_open(MovementKind kind)
    {
        var first = Today.AddDays(10);
        var last = Today.AddDays(40);
        var temporary = Temporary(kind, MovementState.Approved, first, last);

        // AC-MOV-72b: effective the day after the temporary movement ends → no conflict, in both orders.
        var dayAfter = Transfer(MovementState.Approved, last.AddDays(1));
        Assert.Empty(Find(dayAfter, temporary));
        Assert.Empty(Find(temporary, dayAfter));

        // Effective inside the period (its first day, a middle day, its last day) → conflict, in both orders.
        foreach (var effective in new[] { first, first.AddDays(15), last })
        {
            var inside = Transfer(MovementState.Approved, effective);
            var conflict = Assert.Single(Find(inside, temporary));
            Assert.Equal(MovementConflictRule.TransferMeetsTemporary, conflict.Rule);
            Assert.Contains(temporary.Reference, conflict.Message, StringComparison.Ordinal);
            Assert.Contains(MovementConflictRules.KindName(kind), conflict.Message, StringComparison.Ordinal);
            Assert.Single(Find(temporary, inside));
        }

        // Effective before the period starts: the transfer stays open past it, so they meet — until it is executed.
        var before = Transfer(MovementState.Approved, first.AddDays(-5));
        Assert.Single(Find(before, temporary));
        Assert.Single(Find(temporary, before));
        Assert.Empty(Find(temporary, before with { State = MovementState.Executed }));
    }

    [Fact]
    public void Cancelled_rejected_closed_and_executed_movements_block_nothing()
    {
        var transfer = OpenOf(MovementKind.Transfer);
        var secondment = OpenOf(MovementKind.Secondment);
        var promotion = OpenOf(MovementKind.Promotion);

        Assert.Empty(Find(transfer,
            Transfer(MovementState.Executed, Today.AddDays(-1)),
            Transfer(MovementState.Rejected, Today),
            Transfer(MovementState.Cancelled, Today),
            Transfer(MovementState.Pending, Today),
            Temporary(MovementKind.Secondment, MovementState.Closed, Today, Today.AddDays(30)),
            Temporary(MovementKind.Loan, MovementState.Cancelled, Today, Today.AddDays(30)),
            Temporary(MovementKind.Delegation, MovementState.Pending, Today, Today.AddDays(30))));
        Assert.Empty(Find(secondment,
            Temporary(MovementKind.Loan, MovementState.Closed, Today, Today.AddDays(30)),
            Temporary(MovementKind.Delegation, MovementState.Cancelled, Today, Today.AddDays(30)),
            Transfer(MovementState.Executed, Today)));
        Assert.Empty(Find(transfer with { TargetRegimeId = "law1" },
            Promotion(MovementState.Executed, Today), Promotion(MovementState.Cancelled, Today)));
        Assert.Empty(Find(promotion, Transfer(MovementState.Executed, Today, "law50", "law1")));
    }

    [Fact]
    public void An_expired_temporary_movement_nobody_closed_blocks_only_a_period_that_reaches_back_into_its_own()
    {
        var expired = Temporary(MovementKind.Secondment, MovementState.Active, Today.AddDays(-90), Today.AddDays(-10));

        Assert.False(MovementConflictRules.IsOpen(expired, Today));
        Assert.Empty(Find(Transfer(MovementState.Approved, Today), expired));
        Assert.Empty(Find(Temporary(MovementKind.Loan, MovementState.Approved, Today, Today.AddDays(30)), expired));
        Assert.Empty(Find(Temporary(MovementKind.Secondment, MovementState.Approved, Today.AddDays(-9), Today.AddDays(30)), expired));

        // Recorded for a past start that overlaps it: the decision meets what was open then (DecisionDate).
        var retroactive = Temporary(MovementKind.Secondment, MovementState.Approved, Today.AddDays(-20), Today.AddDays(30));
        Assert.Equal(Today.AddDays(-20), MovementConflictRules.DecisionDate(retroactive, Today));
        Assert.Single(Find(retroactive, expired));
    }

    [Fact]
    public void A_pending_promotion_stops_a_transfer_between_two_regimes_only_and_never_a_temporary_movement()
    {
        var promotion = Promotion(MovementState.Pending, Today.AddDays(30));
        var sameRegime = Transfer(MovementState.Approved, Today, "law50", "law50");
        var noTarget = Transfer(MovementState.Approved, Today, "law50", null);
        var crossRegime = Transfer(MovementState.Approved, Today, "law50", "law1");

        Assert.Empty(Find(sameRegime, promotion));
        Assert.Empty(Find(noTarget, promotion));
        Assert.Empty(Find(promotion, sameRegime));
        Assert.Equal(MovementConflictRule.PromotionMeetsCrossRegimeTransfer, Assert.Single(Find(crossRegime, promotion)).Rule);
        Assert.Equal(MovementConflictRule.PromotionMeetsCrossRegimeTransfer, Assert.Single(Find(promotion, crossRegime)).Rule);
        Assert.Single(Find(crossRegime, promotion with { State = MovementState.Approved }));

        foreach (var kind in new[] { MovementKind.Secondment, MovementKind.Loan, MovementKind.Delegation })
        {
            var temporary = Temporary(kind, MovementState.Approved, Today, Today.AddDays(60));
            Assert.Empty(Find(temporary, promotion));
            Assert.Empty(Find(promotion, temporary));
        }

        // The table's one switch (Movements:Conflicts:PromotionBlocksCrossRegimeTransfer).
        var off = new MovementConflictOptions { PromotionBlocksCrossRegimeTransfer = false };
        Assert.Empty(MovementConflictRules.FindConflicts(crossRegime, [promotion], Today, off));
        Assert.True(new MovementConflictOptions().PromotionBlocksCrossRegimeTransfer);
    }

    [Fact]
    public void The_answer_is_a_list_that_names_every_other_movement_and_ignores_the_candidate_and_other_employees()
    {
        var candidate = Transfer(MovementState.Pending, Today);
        var open = Transfer(MovementState.Approved, Today.AddDays(5));
        var secondment = Temporary(MovementKind.Secondment, MovementState.Active, Today.AddDays(-5), Today.AddDays(20));
        var otherEmployee = open with { Id = Guid.NewGuid(), EmployeeId = Guid.NewGuid() };

        var conflicts = Find(candidate, candidate with { State = MovementState.Approved }, open, secondment, otherEmployee);

        Assert.Equal(2, conflicts.Count);
        Assert.Contains(conflicts, c => c.Other.Id == open.Id && c.Rule == MovementConflictRule.TwoOpenTransfers
                                        && c.Message.Contains(open.Reference, StringComparison.Ordinal)
                                        && c.Message.Contains("طلب النقل", StringComparison.Ordinal));
        Assert.Contains(conflicts, c => c.Other.Id == secondment.Id && c.Message.Contains("طلب الانتداب", StringComparison.Ordinal)
                                        && c.Message.Contains(secondment.Reference, StringComparison.Ordinal));
        Assert.Equal(8, open.Reference.Length);
    }

    [Fact]
    public void The_entities_map_to_one_vocabulary()
    {
        var secondment = new SecondmentRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = Employee,
            HostOrg = "x",
            StartDate = Today,
            EndDate = Today.AddDays(9),
            Status = SecondmentStatus.Active
        };
        var mapped = OpenMovement.From(secondment);
        Assert.Equal((MovementKind.Secondment, MovementState.Active, Today, Today.AddDays(10)),
            (mapped.Kind, mapped.State, mapped.PeriodStart, mapped.PeriodEnd));
        Assert.Equal(Today.AddDays(9), mapped.LastDay);

        secondment.IsCancelled = true;
        Assert.Equal(MovementState.Cancelled, OpenMovement.From(secondment).State);
        Assert.Equal(MovementState.Closed, OpenMovement.From(new LoanAssignmentRequest { Status = LoanAssignmentStatus.Closed }).State);
        Assert.Equal(MovementState.Approved, OpenMovement.From(new DelegationRequest { Status = DelegationRequestStatus.Approved }).State);
        Assert.Equal(MovementState.Pending, OpenMovement.From(new PromotionRequest { Status = PromotionRequestStatus.Pending }).State);
        Assert.Equal(MovementState.Executed, OpenMovement.From(new TransferRequest { Status = ApprovalStatus.Executed }).State);
        Assert.True(OpenMovement.From(new TransferRequest { SourceLegalRegimeId = "law50", TargetLegalRegimeId = "law1" }).IsCrossRegimeTransfer);
    }

    [Fact]
    public void A_period_that_ends_before_it_starts_is_refused()
    {
        Assert.NotNull(MovementConflictRules.PeriodError(Temporary(MovementKind.Loan, MovementState.Pending, Today, Today.AddDays(-1))));
        Assert.Null(MovementConflictRules.PeriodError(Temporary(MovementKind.Loan, MovementState.Pending, Today, Today)));
        Assert.Null(MovementConflictRules.PeriodError(Transfer(MovementState.Pending, Today)));
    }
}
