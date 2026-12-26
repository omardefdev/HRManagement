using HR.Training.Domain.Services;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-80 (P-4, G-TBH-05): who decides is not who made the thing decided. Each of the three same-person rules with the maker, another
/// person, a row from before this plan (whose maker is empty, or an employee's id that is no user of the platform), and an unknown actor.
/// </summary>
public class Tbh080SodTests
{
    private static readonly Guid Maker = Guid.NewGuid();
    private static readonly Guid Editor = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    [Fact]
    public void A_nomination_is_decided_by_another_person_only()
    {
        Assert.False(TrainingSeparationOfDuties.MayDecideNomination(Maker, Maker));
        Assert.True(TrainingSeparationOfDuties.MayDecideNomination(Other, Maker));
        // Before PLAN-80: no nominator, or an employee's id posted by the form — no user of the platform.
        Assert.True(TrainingSeparationOfDuties.MayDecideNomination(Other, null));
        Assert.True(TrainingSeparationOfDuties.MayDecideNomination(Other, Guid.NewGuid()));
        Assert.False(TrainingSeparationOfDuties.MayDecideNomination(null, Maker));
        Assert.False(TrainingSeparationOfDuties.MayDecideNomination(Guid.Empty, null));
    }

    [Fact]
    public void A_plan_is_approved_by_neither_its_creator_nor_its_last_editor()
    {
        Assert.False(TrainingSeparationOfDuties.MayApprovePlan(Maker, Maker, Editor));
        Assert.False(TrainingSeparationOfDuties.MayApprovePlan(Editor, Maker, Editor));
        Assert.False(TrainingSeparationOfDuties.MayApprovePlan(Maker, Maker, Maker));
        Assert.True(TrainingSeparationOfDuties.MayApprovePlan(Other, Maker, Editor));
        // Before PLAN-80: the plan names no maker.
        Assert.True(TrainingSeparationOfDuties.MayApprovePlan(Other, null, null));
        Assert.False(TrainingSeparationOfDuties.MayApprovePlan(null, null, null));
    }

    [Fact]
    public void A_mission_is_decided_by_neither_its_creator_its_last_editor_nor_its_reviewer()
    {
        var reviewer = Guid.NewGuid();
        Assert.False(TrainingSeparationOfDuties.MayDecideMission(Maker, Maker, Maker, reviewer));
        Assert.False(TrainingSeparationOfDuties.MayDecideMission(reviewer, Maker, Maker, reviewer));
        // An edit in between: the editor does not decide what he wrote, though he neither created nor reviewed it.
        Assert.False(TrainingSeparationOfDuties.MayDecideMission(Editor, Maker, Editor, reviewer));
        // The creator may review his own mission; he still does not decide it.
        Assert.False(TrainingSeparationOfDuties.MayDecideMission(Maker, Maker, Maker, Maker));
        Assert.True(TrainingSeparationOfDuties.MayDecideMission(Other, Maker, Editor, reviewer));
        Assert.True(TrainingSeparationOfDuties.MayDecideMission(Other, null, null, null));
        Assert.False(TrainingSeparationOfDuties.MayDecideMission(null, Maker, Editor, reviewer));
    }

    [Fact]
    public void A_row_from_before_the_plan_takes_its_audits_last_editor()
    {
        Assert.Equal(Editor, TrainingSeparationOfDuties.LastEditor(null, Editor));
        Assert.Equal(Maker, TrainingSeparationOfDuties.LastEditor(Maker, Editor));
        Assert.False(TrainingSeparationOfDuties.MayApprovePlan(Editor, Maker, TrainingSeparationOfDuties.LastEditor(null, Editor)));
    }

    [Fact]
    public void The_refusals_are_the_plan_s_texts()
    {
        Assert.Equal("لا يبتّ في الترشيح من قدّمه", TrainingSeparationOfDuties.NominationSameActor);
        Assert.Equal("لا يعتمد الخطة من أعدّها", TrainingSeparationOfDuties.PlanSameActor);
        Assert.Equal("لا يعتمد الإيفاد من أنشأه أو راجعه", TrainingSeparationOfDuties.MissionSameActor);
    }
}
