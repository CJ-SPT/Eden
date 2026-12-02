using System.Runtime.CompilerServices;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Skills;
using Eden.Infrastructure.Registration;

namespace Eden.Protocol.Skills;

internal enum BrainOperation
{
    PreAssignment = -1,
    PreMultiply = 0,
    Add = 2,
    PostMultiply = 4,
    PostPercent = 6,
    PostAssignment = 7,
}

[Injectable]
internal sealed class PilotBrain(
    IPilotSkillReader skills,
    TimeProvider clock,
    IPilotIndustrySkills industry,
    IPilotJumpCloneSkills clones,
    IPilotNavigationSkills navigation,
    IPilotFitting? fitting = null,
    IWorldTuning? tuning = null,
    IPilotExpertSystems? expertSystems = null,
    IPilotImplants? implants = null,
    IPilotBoosters? boosters = null
)
{
    private const double Percent = 100;
    private static readonly ConditionalWeakTable<TimeProvider, VersionClock> s_versions = new();

    private sealed class VersionClock
    {
        private long _last;

        internal long Next(long now)
        {
            // The client rejects a Brain update with an equal or older version.
            long previous;
            long version;
            do
            {
                previous = Volatile.Read(ref _last);
                version = Math.Max(now, previous + 1);
            } while (Interlocked.CompareExchange(ref _last, version, previous) != previous);
            return version;
        }
    }

    // The native client applies these earned modifiers to its local dogma graph.
    public PilotBrainState Read(long pilotId, long shipId, IReadOnlyList<ExpertVirtualSkill>? grants = null)
    {
        var levels = skills.ReadSkills(pilotId).ToDictionary(skill => skill.TypeId, skill => skill.Level);
        foreach (var grant in grants ?? expertSystems?.Read(pilotId).Skills ?? [])
        {
            levels[grant.TypeId] = Math.Max(levels.GetValueOrDefault(grant.TypeId), grant.Level);
        }
        // The docked and simulated graphs apply these bonuses to catalog hull attributes.
        var hullEffects = FittingRules
            .ShipAttributeSkills.Where(bonus => levels.GetValueOrDefault(bonus.SkillId) > 0)
            .Select(bonus => new BrainEffect(
                shipId,
                BrainModifier.Item,
                bonus.Attribute,
                BrainOperation.PostPercent,
                [],
                [bonus.SkillId],
                Percent * bonus.PerLevel * levels[bonus.SkillId]
            ));
        var effects = CombatDefinitions
            .SkillModifiers.Where(modifier => levels.GetValueOrDefault((int)modifier.Skill) > 0)
            .Select(modifier => new BrainEffect(
                shipId,
                modifier.GroupId is null ? BrainModifier.LocationRequiredSkill : BrainModifier.LocationGroup,
                modifier.Attribute,
                BrainOperation.PostPercent,
                [modifier.GroupId ?? (int)modifier.RequiredSkill],
                [(int)modifier.Skill],
                Percent * modifier.PerLevel * levels[(int)modifier.Skill]
            ))
            .ToList();
        effects.AddRange(hullEffects);
        AddGatheringEffects(effects, shipId, tuning?.Settings.Resources ?? new());
        if (tuning is not null)
        {
            // Native inventory reads the local fitting graph. The client applies
            // item modifiers only to attributes the hull already provides.
            var settings = tuning.Settings;
            var multipliers = WorldTuningRules
                .MiningHoldMultipliers(settings.MiningHolds)
                .Concat(WorldTuningRules.TravelMultipliers(settings.Navigation))
                .Concat(WorldTuningRules.FittingMultipliers(settings.ShipFitting));
            foreach (var (attribute, multiplier) in multipliers)
            {
                effects.Add(new(shipId, BrainModifier.Item, attribute, BrainOperation.PostMultiply, [], [], multiplier));
            }
        }
        effects.AddRange(
            MiningDefinitions
                .SkillModifiers.Where(modifier => levels.GetValueOrDefault((int)modifier.Skill) > 0)
                .Select(modifier => new BrainEffect(
                    shipId,
                    BrainModifier.LocationRequiredSkill,
                    modifier.Attribute,
                    BrainOperation.PostPercent,
                    [(int)MiningSkill.Mining],
                    [(int)modifier.Skill],
                    Percent * modifier.PerLevel * levels[(int)modifier.Skill]
                ))
        );
        effects.AddRange(
            navigation
                .NavigationBonuses(pilotId)
                .Select(bonus => new BrainEffect(
                    shipId,
                    bonus.RequiredSkill.HasValue ? BrainModifier.LocationRequiredSkill
                        : bonus.Group.HasValue ? BrainModifier.LocationGroup
                        : BrainModifier.Item,
                    bonus.Attribute,
                    BrainOperation.PostPercent,
                    bonus.RequiredSkill is int skill ? [skill]
                        : bonus.Group is int group ? [group]
                        : [],
                    [bonus.SkillId],
                    bonus.Percent
                ))
        );
        // Godma primes carry absolute control values. The local dogma graph loads
        // character control attributes from the catalog and needs their skill modifiers.
        var fittingBonuses = fitting?.SkillBonuses(pilotId) ?? [];
        BrainEffect FittingEffect(PassiveModifier modifier, int sourceTypeId, double value) =>
            new(
                modifier.Domain == ModifierDomain.Character ? pilotId : shipId,
                modifier.Selector switch
                {
                    ModifierSelector.Group => BrainModifier.LocationGroup,
                    ModifierSelector.RequiredSkill => BrainModifier.LocationRequiredSkill,
                    ModifierSelector.OwnerRequiredSkill => BrainModifier.OwnerRequiredSkill,
                    ModifierSelector.Location => BrainModifier.Location,
                    _ => BrainModifier.Item,
                },
                modifier.Attribute,
                (BrainOperation)modifier.Operation,
                modifier.SelectionId is int selected ? [selected] : [],
                [sourceTypeId],
                value
            );
        var shipAndCharacterEffects = fittingBonuses.Select(b => FittingEffect(b.Modifier, b.SkillId, b.Value));
        var implantEffects = (implants?.DogmaBonuses(pilotId) ?? []).Select(b => FittingEffect(b.Modifier, b.TypeId, b.Value));
        var boosterEffects = (boosters?.DogmaBonuses(pilotId, shipId) ?? []).Select(b => FittingEffect(b.Modifier, b.TypeId, b.Value));
        var fittingEffects = shipAndCharacterEffects.Concat(implantEffects).Concat(boosterEffects).ToLookup(effect => effect.TargetId);
        effects.AddRange(fittingEffects[shipId]);
        var droneEffects = DroneRules
            .CombatSkillModifiers.Where(modifier => levels.GetValueOrDefault((int)modifier.Skill) > 0)
            .Select(modifier => new BrainEffect(
                pilotId,
                BrainModifier.OwnerRequiredSkill,
                modifier.Attribute,
                BrainOperation.PostPercent,
                [(int)modifier.RequiredSkill],
                [(int)modifier.Skill],
                Percent * modifier.PerLevel * levels[(int)modifier.Skill]
            ));
        var character = industry
            .CharacterBonuses(pilotId)
            .Select(bonus => new BrainEffect(
                pilotId,
                BrainModifier.Item,
                bonus.Attribute,
                bonus.Additive ? BrainOperation.Add : BrainOperation.PostPercent,
                [],
                bonus.SkillId is int skill ? [skill] : [],
                bonus.Value
            ))
            .Concat(fittingEffects[pilotId])
            .Concat(droneEffects)
            .ToArray();
        var cloneSkills = clones.ReadCloneSkills(pilotId);
        var cloneEffects = new[]
        {
            new BrainEffect(
                pilotId,
                BrainModifier.Item,
                DogmaAttributeId.MaxJumpClones,
                BrainOperation.Add,
                [],
                [(int)InfomorphSkill.Psychology],
                cloneSkills.Psychology
            ),
            new BrainEffect(
                pilotId,
                BrainModifier.Item,
                DogmaAttributeId.MaxJumpClones,
                BrainOperation.Add,
                [],
                [(int)InfomorphSkill.AdvancedPsychology],
                cloneSkills.AdvancedPsychology
            ),
            new BrainEffect(
                pilotId,
                BrainModifier.Item,
                DogmaAttributeId.MaxJumpClones,
                BrainOperation.Add,
                [],
                [(int)InfomorphSkill.ElitePsychology],
                cloneSkills.ElitePsychology
            ),
            new BrainEffect(
                pilotId,
                BrainModifier.Item,
                DogmaAttributeId.CloneJumpCooldown,
                BrainOperation.Add,
                [],
                [(int)InfomorphSkill.Synchronizing],
                -cloneSkills.Synchronizing
            ),
        };
        character = character.Concat(cloneEffects.Where(effect => effect.Value != 0)).ToArray();
        long version = s_versions.GetValue(clock, static _ => new()).Next(clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        return new(version, character, effects, []);
    }

    public BrainUpdate Update(long pilotId, long shipId, IReadOnlyList<ExpertVirtualSkill>? grants = null) =>
        Read(pilotId, shipId, grants).Update();

    private static void AddGatheringEffects(List<BrainEffect> effects, long shipId, ResourcePolicy policy)
    {
        void Add(BrainModifier modifier, int selector, decimal multiplier, DogmaAttributeId attribute = DogmaAttributeId.MiningAmount)
        {
            if (multiplier != 1)
            {
                effects.Add(new(shipId, modifier, attribute, BrainOperation.PostMultiply, [selector], [], (double)multiplier));
            }
        }
        // Every admitted ore/ice tool in build 3662168 directly requires exactly
        // one of these skills. Separate selectors keep the resource factors independent.
        Add(BrainModifier.LocationRequiredSkill, (int)MiningSkill.Mining, policy.OreYieldMultiplier);
        Add(
            BrainModifier.LocationRequiredSkill,
            (int)MiningSkill.Mining,
            policy.OreYieldMultiplier,
            DogmaAttributeId.MiningSpecialtyAmount
        );
        Add(BrainModifier.LocationRequiredSkill, (int)MiningSkill.IceHarvesting, policy.IceYieldMultiplier);
        Add(BrainModifier.LocationGroup, InventoryDefinitions.GasScoopGroup, policy.GasYieldMultiplier);
        Add(BrainModifier.LocationGroup, InventoryDefinitions.GasHarvesterGroup, policy.GasYieldMultiplier);
    }
}
