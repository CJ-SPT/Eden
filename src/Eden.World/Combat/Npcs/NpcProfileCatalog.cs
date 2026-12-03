using System.Collections.Immutable;
using Eden.Data.Catalog;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat.Npcs;

internal sealed record NpcHullProfile(
    CatalogItemDefinition Type,
    IReadOnlyDictionary<DogmaAttributeId, double> Attributes,
    HullDefense Defense,
    IReadOnlyList<NpcEwarAbility> ElectronicWarfare
)
{
    public NpcStandingThresholds? StandingThresholds { get; init; }
}

public sealed class NpcProfileCatalog(bool cache = true)
{
    private static readonly CatalogDefinition<NpcHullProfile> s_profile = new("npc-hull", Load, 8192);

    internal NpcHullProfile Read(CatalogDbContext catalog, int typeId) =>
        cache ? catalog.Definition(s_profile, typeId) : Load(catalog, typeId);

    private static NpcHullProfile Load(CatalogDbContext catalog, int typeId)
    {
        var type = catalog.RequireItem(typeId);
        var source = ReadAttributes(catalog, typeId);
        var attributes = (NpcMiningRules.Types.Contains(typeId) ? NpcMiningRules.CombatAttributes(source) : source).ToImmutableDictionary();
        return new(
            type,
            attributes,
            ShipHealth.DefenseFrom(attributes),
            NpcEwarRules
                .Profile(
                    FittingCatalog.Effects(catalog, typeId),
                    attributes,
                    type.GroupId is NpcEncounterDefinitions.SentryGroup or NpcEncounterDefinitions.OverseerSentryGroup,
                    concord: typeId == ConcordRules.CaptainType
                )
                .ToImmutableArray()
        )
        {
            StandingThresholds = ReadStandingThresholds(catalog, typeId),
        };
    }

    internal static IReadOnlyDictionary<DogmaAttributeId, double> ReadAttributes(CatalogDbContext catalog, int typeId)
    {
        var attributes = PilotFittingStore.ReadAttributes(catalog, typeId);
        var effects = FittingCatalog.Effects(catalog, typeId);
        bool missile = effects.Contains(DogmaEffect.MissileLaunchingForEntity);
        bool turret =
            effects.Contains(DogmaEffect.LaserFired)
            || effects.Contains(DogmaEffect.EntityDisintegratorAttack)
            || effects.Contains(DogmaEffect.EntityChainLightning);
        var type = catalog.RequireItem(typeId);
        bool abyssal = type.GroupId is AbyssalEncounters.AbyssalShipGroup or AbyssalEncounters.AbyssalDroneGroup;
        bool hiveTurret = turret && NpcIntegratedWeaponCatalog.IsDrifterHiveHost(typeId);
        bool modernTurret = abyssal || hiveTurret;
        bool nativeRange = modernTurret && turret && !attributes.ContainsKey(DogmaAttributeId.EntityAttackRange);
        bool nativeReaction = modernTurret && !attributes.ContainsKey(DogmaAttributeId.EntityAttackDelayMinimum);
        double? nativeMultiplier =
            hiveTurret && !attributes.ContainsKey(DogmaAttributeId.DamageMultiplier)
                ? catalog.Read(CatalogData.Client.Dogmaattributes, (long)DogmaAttributeId.DamageMultiplier)?.DefaultValue
                : null;
        bool removeMissiles = !missile && attributes.GetValueOrDefault(DogmaAttributeId.EntityMissileType) > 0;
        bool removeTurret = !turret && attributes.GetValueOrDefault(DogmaAttributeId.WeaponCycleTime) > 0;
        if (!nativeRange && !nativeReaction && nativeMultiplier is null && !removeMissiles && !removeTurret)
        {
            return attributes;
        }

        // Some turret-only hulls retain unused missile attributes and support hulls retain unused turret attributes.
        var normalized = attributes.ToImmutableDictionary().ToBuilder();
        if (removeMissiles)
        {
            normalized.Remove(DogmaAttributeId.EntityMissileType);
        }
        if (removeTurret)
        {
            normalized.Remove(DogmaAttributeId.WeaponCycleTime);
        }
        if (nativeRange)
        {
            // These modern NPC effects supply optimal (54) and falloff, and omit the legacy NPC attack range (247).
            double optimal = attributes.GetValueOrDefault(DogmaAttributeId.MaxRange);
            double falloff = attributes.GetValueOrDefault(DogmaAttributeId.AccuracyFalloff);
            normalized[DogmaAttributeId.EntityAttackRange] = optimal + falloff;
        }
        if (nativeReaction)
        {
            normalized[DogmaAttributeId.EntityAttackDelayMinimum] = 0;
        }
        if (nativeMultiplier is double multiplier)
        {
            normalized[DogmaAttributeId.DamageMultiplier] = multiplier;
        }
        return normalized.ToImmutable();
    }

    internal static NpcStandingThresholds? ReadStandingThresholds(CatalogDbContext catalog, int typeId)
    {
        var components = catalog.Read(CatalogData.Client.Spacecomponentsbytype, (long)typeId);
        if (components is null || !components.TryGetValue("entityStandings", out var standings))
        {
            return null;
        }
        double Read(string name) =>
            standings.GetValueOrDefault(name) switch
            {
                ClientSpacecomponentsbytypeValueValueChoiceLong value => value.Value,
                ClientSpacecomponentsbytypeValueValueChoiceDouble value when double.IsFinite(value.Value) => value.Value,
                _ => throw new InvalidDataException($"NPC type {typeId} has no finite {name}."),
            };
        return new(Read("hostileResponseThreshold"), Read("friendlyResponseThreshold"));
    }
}
