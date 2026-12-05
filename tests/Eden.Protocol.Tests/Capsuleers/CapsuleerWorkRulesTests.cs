using Eden.Gameplay.Capsuleers;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed class CapsuleerWorkRulesTests
{
    [Fact]
    public void CareerPolicySetsTrainingTargetsAndProtectsSpendingAndHuntReserves()
    {
        var policy = CapsuleerCareerRoutinePolicy.Default with
        {
            FoundationSkillLevel = 2,
            PersonalSpendingReserveIsk = 500,
            HuntingReserveKits = 4,
            ReplacementPriceLimitPercent = 250,
        };
        policy.Validate();
        Assert.All(CapsuleerCareerTrainingRules.FoundationTargets(policy.FoundationSkillLevel), target => Assert.Equal(2, target.Level));
        Assert.Empty(CapsuleerCareerTrainingRules.FoundationTargets(0));
        Assert.Equal(0, policy.PersonalBudget(45_000));
        Assert.Equal(25_000, policy.PersonalBudget(100_000, 50));
        Assert.Equal(10_000, policy.PersonalBudget(100_000, 50, minimumCents: 80_000));
        Assert.Equal(2_500, CapsuleerReplacementRules.LimitPrice(1_000, policy.ReplacementPriceLimitPercent));
        Assert.Equal(CapsuleerWorkKind.Routine, CapsuleerWorkRules.Choose(false, true, 3, policy.HuntingReserveKits));
        Assert.Equal(CapsuleerWorkKind.Hunt, CapsuleerWorkRules.Choose(false, true, 4, policy.HuntingReserveKits));
        Assert.Equal(CapsuleerWorkKind.Industry, CapsuleerWorkRules.Choose(true, true, 3, policy.HuntingReserveKits, preferHunting: true));
        Assert.Equal(CapsuleerWorkKind.Hunt, CapsuleerWorkRules.Choose(true, true, 4, policy.HuntingReserveKits, preferHunting: true));
        Assert.Throws<InvalidDataException>((policy with { FoundationSkillLevel = 6 }).Validate);
        Assert.Throws<InvalidDataException>((policy with { ReplacementOrderDays = 2 }).Validate);
        Assert.Throws<InvalidDataException>((policy with { PvpShoppingMaximumJumps = 21 }).Validate);
    }

    [Fact]
    public void TheSamePilotRestocksThenHuntsUntilAReplacementShortageReturns()
    {
        const bool canHunt = true;

        Assert.Equal(CapsuleerWorkKind.Industry, CapsuleerWorkRules.Choose(industryDemand: true, canHunt, readyReplacements: 1));
        Assert.Equal(CapsuleerWorkKind.Hunt, CapsuleerWorkRules.Choose(industryDemand: false, canHunt, readyReplacements: 2));
        Assert.Equal(CapsuleerWorkKind.Industry, CapsuleerWorkRules.Choose(industryDemand: true, canHunt, readyReplacements: 1));
    }

    [Fact]
    public void UnresolvedIndustryDemandTakesPriorityEvenWithEnoughHuntingReplacements()
    {
        Assert.Equal(CapsuleerWorkKind.Industry, CapsuleerWorkRules.Choose(industryDemand: true, canHunt: true, readyReplacements: 3));
    }

    [Theory]
    [InlineData(true, -1, CapsuleerWorkKind.Routine)]
    [InlineData(true, 0, CapsuleerWorkKind.Routine)]
    [InlineData(true, 1, CapsuleerWorkKind.Routine)]
    [InlineData(true, 2, CapsuleerWorkKind.Hunt)]
    [InlineData(false, 3, CapsuleerWorkKind.Routine)]
    public void HuntingRequiresAnEligiblePilotAndTwoReadyReplacements(bool canHunt, int replacements, CapsuleerWorkKind expected)
    {
        Assert.Equal(expected, CapsuleerWorkRules.Choose(industryDemand: false, canHunt, replacements));
    }
}
