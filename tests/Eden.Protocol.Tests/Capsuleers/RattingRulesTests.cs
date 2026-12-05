using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed class RattingRulesTests
{
    private static readonly DamageVector Resonance = new(1, 1, 1, 1);

    private static HullDefense Defense(double hp) => new(hp, hp, hp, 0, Resonance, Resonance, Resonance);

    private static ShipHealth Pilot => new(1, Defense(1000), Defense(1000).Undamaged);
    private static RattingWeapon Weapon => new(new(1, 1, 1, new(100, 0, 0, 0), 1000, 20000, 1000, 1, 40, 1), 1000);
    private static RattingOpponent Enemy => new(2, Defense(100), Defense(100).Undamaged, 40, 0, 5000, new(1, 0, 0, 0), 0, 0);

    [Fact]
    public void ActualFitMustClearTheWholeGroupAndSurviveTwiceAsLong()
    {
        var capable = RattingRules.Assess(Pilot, 1000, [Weapon], [Enemy]);
        Assert.True(capable.Capable);
        Assert.True(capable.ClearSeconds < 10);
        Assert.True(capable.SurvivalSeconds >= capable.ClearSeconds * 2);
        Assert.False(
            RattingRules.Assess(Pilot, 1000, [Weapon], Enumerable.Range(0, 100).Select(i => Enemy with { Id = i }).ToArray()).Capable
        );
        Assert.False(RattingRules.Assess(Pilot, 1000, [Weapon], [Enemy with { DamagePerSecond = new(10000, 0, 0, 0) }]).Capable);
    }

    [Fact]
    public void PirateDamageReductionCanMakeAnEncounterSurvivable()
    {
        var enemy = Enemy with { DamagePerSecond = new(10000, 0, 0, 0) };
        var reduced = enemy with
        {
            DamagePerSecond = enemy.DamagePerSecond.Scale(RattingRules.IncomingDamageMultiplier(NpcRole.Pirate, true, 99)),
        };
        Assert.False(RattingRules.Assess(Pilot, 1000, [Weapon], [enemy]).Capable);
        Assert.True(RattingRules.Assess(Pilot, 1000, [Weapon], [reduced]).Capable);
        Assert.Equal(1, RattingRules.IncomingDamageMultiplier(NpcRole.Pirate, false, 99));
        Assert.Equal(1, RattingRules.IncomingDamageMultiplier(NpcRole.Concord, true, 99));
    }

    [Fact]
    public void RepairsApplicationCapacitorAndAmmunitionCanEachRejectACombatHull()
    {
        Assert.False(RattingRules.Assess(Pilot, 1000, [], [Enemy]).Capable);
        Assert.False(RattingRules.Assess(Pilot, 0, [Weapon], [Enemy]).Capable);
        Assert.False(RattingRules.Assess(Pilot, 1000, [Weapon with { AvailableShots = 1 }], [Enemy]).Capable);
        Assert.False(RattingRules.Assess(Pilot, 1000, [Weapon], [Enemy with { ShieldRepairPerSecond = 1000 }]).Capable);
        Assert.False(RattingRules.Assess(Pilot, 1000, [Weapon], [Enemy with { Signature = 1, Speed = 10000 }]).Capable);
        Assert.False(RattingRules.Assess(Pilot with { Remaining = new(0, 0, 1) }, 1000, [Weapon], [Enemy]).Capable);
    }

    [Fact]
    public void ReloadTimeCountsAgainstEncounterSurvivalAndSupportCapacitor()
    {
        var enemy = Enemy with { DamagePerSecond = new(125, 0, 0, 0) };
        var reloading = Weapon with { LoadedShots = 1, MagazineShots = 100, ReloadSeconds = 10, ReadySeconds = 3 };
        var direct = RattingRules.Assess(Pilot, 1000, [Weapon], [enemy]);
        var withReload = RattingRules.Assess(Pilot, 1000, [reloading], [enemy]);
        Assert.True(direct.Capable);
        Assert.False(withReload.Capable);
        Assert.Equal(direct.ClearSeconds + 13, withReload.ClearSeconds, precision: 6);
        Assert.False(RattingRules.CanWaitForReload(Pilot, [enemy], 10, 1000, supportCapacitorPerSecond: 0));
        Assert.True(RattingRules.CanWaitForReload(Pilot, [Enemy], 10, 10, supportCapacitorPerSecond: 1));
        Assert.False(RattingRules.CanWaitForReload(Pilot, [Enemy], 10, 9, supportCapacitorPerSecond: 1));
    }

    [Fact]
    public void ConfiguredClearWindowLimitsCombatAndReloadWaiting()
    {
        var weapon = Weapon with { LoadedShots = 1, MagazineShots = 100, ReloadSeconds = 10 };
        Assert.True(RattingRules.Assess(Pilot, 1000, [weapon], [Enemy]).Capable);
        Assert.False(RattingRules.Assess(Pilot, 1000, [weapon], [Enemy], maximumClearSeconds: 10).Capable);
        Assert.True(RattingRules.CanWaitForReload(Pilot, [Enemy], 10, 1000, 0, maximumClearSeconds: 10));
        Assert.False(RattingRules.CanWaitForReload(Pilot, [Enemy], 11, 1000, 0, maximumClearSeconds: 10));
    }

    [Fact]
    public void ChoiceAndOptionalProgressSurviveSerializationWithoutRerolling()
    {
        var choices = Enumerable.Range(1, 300).Select(i => RattingRules.Choose(123, i)).ToArray();
        Assert.InRange(choices.Count(c => c), 70, 130);
        Assert.Equal(choices, Enumerable.Range(1, 300).Select(i => RattingRules.Choose(123, i)));
        var progress = new RattingProgress(60015157, [1, 2, 3], 1, 120)
        {
            Phase = RattingPhase.Fighting,
            TargetId = 123,
            LootIds = [456],
            Salvage = new(456, 5, 100, 101) { CompletedCycles = 1 },
        };
        var restored = System.Text.Json.JsonSerializer.Deserialize<RattingProgress>(System.Text.Json.JsonSerializer.Serialize(progress))!;
        Assert.Equal(progress.TargetId, restored.TargetId);
        Assert.Equal(progress.Belts, restored.Belts);
        Assert.Equal(progress.LootIds, restored.LootIds);
        Assert.Equal(progress.Salvage, restored.Salvage);
        Assert.Equal(progress.RemainingTicks, restored.RemainingTicks);
    }
}
