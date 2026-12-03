using Eden.Data.Catalog;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Fittings;

namespace Eden.World.Exploration;

internal static class ProbeCatalog
{
    private const int AbyssalMetaGroup = 15;
    private const int ProbeLaunchingEffect = 3793;
    private const DogmaAttributeId MaximumSurveyRange = (DogmaAttributeId)2697;
    private const int SurveyFlightTimeEffect = 6965;
    internal const DogmaAttributeId SurveyFlightTimeBonus = (DogmaAttributeId)2701;
    private static readonly CatalogDefinition<SurveyProbeProfile?> s_surveyProbes = new("survey-probe", LoadSurveyProbe);

    internal static bool Launcher(CatalogDbContext catalog, int typeId, int group)
    {
        if (group is not (ProbeScanRules.LauncherGroup or ProbeScanRules.SurveyLauncherGroup))
        {
            return false;
        }
        var type = catalog.Read(CatalogData.Client.Types, (long)typeId);
        var effects = PassiveCatalog.Effects(catalog, typeId);
        return type?.Published == 1
            && type.MetaGroupID != AbyssalMetaGroup
            && FittingCatalog.DefaultEffect(catalog, typeId) == DogmaEffect.UseMissiles
            && effects.Any(e => e.EffectID == (int)DogmaEffect.HighPower)
            && effects.Any(e => e.EffectID == (int)DogmaEffect.Online)
            && effects.Count == FittingCatalog.Effects(catalog, typeId).Count
            && effects.All(e =>
                e.EffectID is (int)DogmaEffect.Online or (int)DogmaEffect.HighPower or (int)DogmaEffect.UseMissiles
                || group == ProbeScanRules.SurveyLauncherGroup
                    && SurveyFlightTimeModifier(e)
                    && catalog.FittingAttributes(typeId).GetValueOrDefault(SurveyFlightTimeBonus) is > -100 and < 0
                || e.EffectID != SurveyFlightTimeEffect
                    && e.EffectCategory is 0 or 4
                    && (e.ModifierInfo ?? []).All(m => PassiveCatalog.Parse(m, e.EffectCategory.Value) is not null)
            );
    }

    // The launcher contributes this once in LaunchSurvey after the charge's fitted flight time is evaluated.
    internal static bool SurveyFlightTimeModifier(ClientDogmaeffects effect) =>
        effect is { EffectID: SurveyFlightTimeEffect, EffectCategory: (int)PassiveEffectPhase.Online }
        && effect.ModifierInfo
            is [
                {
                    Domain: "charID",
                    Func: "OwnerRequiredSkillModifier",
                    SkillTypeID: (int)InformationSkill.Survey,
                    ModifiedAttributeID: (int)DogmaAttributeId.MissileFlightTime,
                    ModifyingAttributeID: (int)SurveyFlightTimeBonus,
                    Operation: (int)DogmaOperation.PostPercent,
                },
            ];

    internal static bool Probe(CatalogDbContext catalog, int typeId, int group)
    {
        if (group == (int)HoldCargoGroup.SurveyProbe)
        {
            return SurveyProbe(catalog, typeId) is not null;
        }
        if (
            group != ProbeScanRules.ProbeGroup
            || catalog.Read(CatalogData.Client.Types, (long)typeId)?.Published != 1
            || FittingCatalog.DefaultEffect(catalog, typeId) != (DogmaEffect)ProbeLaunchingEffect
        )
        {
            return false;
        }
        var a = catalog.FittingAttributes(typeId);
        return a.GetValueOrDefault(DogmaAttributeId.ProbeStrength) > 0
            && a.GetValueOrDefault(DogmaAttributeId.ProbeBaseRange) > 0
            && a.GetValueOrDefault(DogmaAttributeId.ProbeRangeFactor) > 1;
    }

    internal static SurveyProbeProfile? SurveyProbe(CatalogDbContext catalog, int typeId) => catalog.Definition(s_surveyProbes, typeId);

    private static SurveyProbeProfile? LoadSurveyProbe(CatalogDbContext catalog, int typeId)
    {
        if (
            catalog.FittingType(typeId) is not { CategoryId: (int)InventoryCategory.Charge, GroupId: (int)HoldCargoGroup.SurveyProbe } type
            || catalog.Read(CatalogData.Client.Types, (long)typeId)?.Published != 1
        )
        {
            return null;
        }

        var attributes = catalog.FittingAttributes(typeId);
        double duration = attributes.GetValueOrDefault(DogmaAttributeId.MissileFlightTime);
        double range = attributes.GetValueOrDefault(MaximumSurveyRange);
        double mass = type.Mass ?? 0;
        float radius = (float)(type.Radius ?? 0);
        float speed = (float)attributes.GetValueOrDefault(DogmaAttributeId.MaxVelocity);
        float agility = (float)attributes.GetValueOrDefault(DogmaAttributeId.Agility);
        return Positive(duration) && Positive(range) && Positive(mass) && Positive(radius) && Positive(speed) && Positive(agility)
            ? new(range, mass, radius, speed, agility)
            : null;

        static bool Positive(double value) => double.IsFinite(value) && value > 0;
    }

    internal static bool Compatible(
        int launcherGroup,
        int probeGroup,
        IReadOnlyDictionary<DogmaAttributeId, double> launcher,
        IReadOnlyDictionary<DogmaAttributeId, double> probe
    )
    {
        // Build 3662168 launchers use charge group 1 for scanner probes and charge group 2 for survey probes.
        DogmaAttributeId? chargeGroupAttribute = (launcherGroup, probeGroup) switch
        {
            (ProbeScanRules.LauncherGroup, ProbeScanRules.ProbeGroup) => DogmaAttributeId.ChargeGroup1,
            (ProbeScanRules.SurveyLauncherGroup, (int)HoldCargoGroup.SurveyProbe) => DogmaAttributeId.ChargeGroup2,
            _ => null,
        };
        return chargeGroupAttribute is { } attribute
            && launcher.GetValueOrDefault(attribute) == probeGroup
            && launcher.GetValueOrDefault(DogmaAttributeId.ChargeSize) >= probe.GetValueOrDefault(DogmaAttributeId.ChargeSize);
    }

    internal static ProbeProfile FittedProfile(CatalogDbContext catalog, FittingCalculation fitting, long target, int typeId, int hullType)
    {
        var attributes = catalog.FittingAttributes(typeId);
        var required = InventoryDefinitions
            .RequiredSkills.Select(p => attributes.GetValueOrDefault(p.Skill))
            .Where(v => v > 0)
            .Select(v => checked((int)v))
            .ToHashSet();
        var subsystemModifiers = fitting
            .Modules.Where(module => InventoryDefinitions.IsSubsystemSlot(module.Item.FlagId))
            .SelectMany(module => Modifiers(SubsystemCatalog.Read(catalog, module.Item.TypeId)!.Modifiers, module.Item.Id, true));
        var ship = Evaluate(Modifiers(HullCatalog.Modifiers(catalog, hullType), fitting.ShipId, true).Concat(subsystemModifiers));
        var modules = fitting
            .Modules.Where(m => m.Item.Online || InventoryDefinitions.IsRigSlot(m.Item.FlagId))
            .Where(m =>
                m.GroupId is ProbeScanRules.LauncherGroup or (int)PassiveModuleGroup.ScanPinpointingAndRangefinding
                || InventoryDefinitions.IsRigSlot(m.Item.FlagId)
            )
            .SelectMany(m =>
                Modifiers(
                    InventoryDefinitions.IsRigSlot(m.Item.FlagId)
                        ? RigCatalog.Modifiers(catalog, m.Item.TypeId)
                        : PassiveCatalog.Modifiers(catalog, m.Item.TypeId),
                    m.Item.Id,
                    false
                )
            );
        var equipment = Evaluate(modules);
        var profile = Profile(fitting.Graph.Attributes(target));
        return profile with
        {
            Strength = profile.Strength * (1 + fitting.Graph.Read(fitting.PilotId, DogmaAttributeId.BurstProbeStrength) / 100),
            DeviationAu = profile.DeviationAu * (1 + fitting.Graph.Read(fitting.PilotId, DogmaAttributeId.BurstProbeDeviation) / 100),
            Bonuses = new(ship.Strength, ship.Deviation, equipment.Strength, equipment.Deviation),
        };

        IEnumerable<DogmaModifier> Modifiers(IReadOnlyList<PassiveModifier> modifiers, long source, bool exempt) =>
            modifiers
                .Where(m =>
                    m.Selector == ModifierSelector.OwnerRequiredSkill
                    && m.SelectionId is int skill
                    && required.Contains(skill)
                    && m.Attribute is DogmaAttributeId.ProbeStrength or DogmaAttributeId.ProbeDeviation
                )
                .Select(m => new DogmaModifier(
                    0,
                    m.Attribute,
                    m.Operation,
                    new DogmaValue.Constant(fitting.Graph.Read(source, m.SourceAttribute)),
                    exempt
                ));

        static (double Strength, double Deviation) Evaluate(IEnumerable<DogmaModifier> applied)
        {
            DogmaGraph graph = new(
                [
                    new(
                        0,
                        new Dictionary<DogmaAttributeId, double>
                        {
                            [DogmaAttributeId.ProbeStrength] = 1,
                            [DogmaAttributeId.ProbeDeviation] = 1,
                        }
                    ),
                ],
                applied.ToArray(),
                new Dictionary<DogmaAttributeId, DogmaAttributeDefinition>
                {
                    [DogmaAttributeId.ProbeStrength] = new(DogmaAttributeId.ProbeStrength, 1, false),
                    [DogmaAttributeId.ProbeDeviation] = new(DogmaAttributeId.ProbeDeviation, 1, false),
                }
            );
            return ((graph.Read(0, DogmaAttributeId.ProbeStrength) - 1) * 100, (graph.Read(0, DogmaAttributeId.ProbeDeviation) - 1) * 100);
        }
    }

    internal static ProbeProfile Profile(IReadOnlyDictionary<DogmaAttributeId, double> a) =>
        new(
            a.GetValueOrDefault(DogmaAttributeId.ProbeStrength),
            a.GetValueOrDefault(DogmaAttributeId.ProbeBaseRange),
            a.GetValueOrDefault(DogmaAttributeId.ProbeRangeFactor),
            a.GetValueOrDefault(DogmaAttributeId.ProbeDeviation),
            a.GetValueOrDefault(DogmaAttributeId.MissileFlightTime)
        );
}

internal sealed record SurveyProbeProfile(double Range, double Mass, float Radius, float MaximumSpeed, float Agility);
