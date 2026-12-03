using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Maps;
using Eden.Gameplay.Ships;
using Eden.World.Agents;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Corporations;
using Eden.World.Exploration;
using Eden.World.FactionWarfare;
using Eden.World.Inventory;
using Eden.World.Loot;
using Eden.World.Maps;
using Eden.World.Market;
using Eden.World.Mining;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Combat.Npcs;

internal static partial class NpcDamagePersistence
{
    internal static CombatDamageSettlement Apply(
        WorldAction world,
        CatalogDbContext catalog,
        WorldNpc npc,
        Pilot pilot,
        long attackingShip,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes,
        DamageVector damage,
        long now,
        int? weaponType = null,
        int? sourceType = null,
        bool paidProjectile = false,
        bool bypassResistances = false,
        Eden.Gameplay.Characters.CombatParty? sourceParty = null
    )
    {
        if (npc.DestroyedAt.HasValue || npc.RetiredAt.HasValue)
        {
            throw new InvalidDataException("The NPC is no longer available.");
        }
        bool incursionSite = npc.AnchorKind == NpcAnchorKind.Incursion;
        if (
            npc.ExpiresAt <= now
            || npc.AnchorKind == NpcAnchorKind.Mission && PilotMissionStore.MissionNpcDeadline(world, npc) <= now
            || incursionSite && !CombatAnomalyStore.IncursionNpcActive(world, npc, now)
        )
        {
            return UnavailableDamage(npc, attributes);
        }
        if (npc.Role == NpcRole.MilitiaHub)
        {
            var hit = MilitiaHubStore.Apply(world, npc, pilot, attributes, damage, now, bypassResistances);
            ProjectContributions.RecordStructureDamage(
                world,
                catalog,
                pilot.Id,
                npc.Id,
                npc.TypeId,
                npc.SystemId,
                npc.CorporationId,
                hit.Applied,
                now
            );
            return hit;
        }
        if (!MilitiaObjectiveStore.CanAttack(world, npc, pilot))
        {
            throw new InvalidDataException("Only the opposing militia may attack this objective.");
        }
        // A paid missile already checked safety and recorded CONCORD hostility
        // at launch. Its impact cannot recheck a later safety setting or hull.
        if ((!paidProjectile || npc.Role != NpcRole.Concord) && world.Structure(attackingShip) is null)
        {
            NpcHostility.Record(world, catalog, npc, attackingShip, now);
        }
        if (npc.Role != NpcRole.Sentry)
        {
            CrimewatchPersistence.Npc(world, pilot.Id, npc.SystemId, now);
        }
        var defense = ShipHealth.DefenseFrom(attributes);
        var repairEnergy = NpcRepairRules.IsDue(npc.ShieldRepairAt, npc.ArmorRepairAt, now)
            ? world.Set<WorldNpcEnergy>().Find(npc.Id)
            : null;
        NpcRepairPersistence.Advance(npc, attributes, now, repairEnergy);
        HullDamage health = new(
            ChargedResource.Recharged(
                npc.ShieldCharge,
                defense.Shield,
                defense.ShieldRechargeMilliseconds,
                Math.Max(0, (now - npc.UpdatedAt) / (double)TimeSpan.TicksPerMillisecond)
            ),
            Math.Max(0, defense.Armor - npc.ArmorDamage),
            Math.Max(0, defense.Structure - npc.StructureDamage)
        );
        if (npc.Role is NpcRole.Concord or NpcRole.Sentry)
        {
            return new(new(npc.Id, defense, health), 0, false, null);
        }
        var result = CombatDamage.Apply(
            health,
            bypassResistances ? CombatDamage.WithoutResistances(defense) : defense,
            damage,
            npc.Id,
            now
        );
        var attacker =
            sourceParty ?? PilotInteractionHistoryStore.Player(world, pilot, attackingShip, weaponType, result.Remaining.Destroyed);
        if (sourceType is > 0)
        {
            attacker = attacker with { ShipTypeId = sourceType };
        }
        PilotInteractionHistoryStore.Damage(world, npc.Id, attacker, result.Applied);
        if (NpcPopulationRules.IsMining(npc.Role))
        {
            NpcMiningFleetStore.TrackAppliedDamage(world, npc.EncounterId, attackingShip, now, result.Applied);
        }
        if (npc.Role is NpcRole.MissionStructure or NpcRole.MilitiaObjective)
        {
            ProjectContributions.RecordStructureDamage(
                world,
                catalog,
                pilot.Id,
                npc.Id,
                npc.TypeId,
                npc.SystemId,
                npc.CorporationId,
                result.Applied,
                now
            );
        }
        npc.ShieldCharge = result.Remaining.Shield;
        npc.ArmorDamage = defense.Armor - result.Remaining.Armor;
        npc.StructureDamage = defense.Structure - result.Remaining.Structure;
        npc.UpdatedAt = Math.Max(now, npc.UpdatedAt);
        if (npc.AnchorKind == NpcAnchorKind.Mission && result.Applied > 0)
        {
            if (npc.Role == NpcRole.MissionStructure)
            {
                PilotMissionStore.CareerStructureDamaged(world, catalog, npc, now);
            }
            else
            {
                PilotMissionStore.NpcHealthChanged(world, catalog, npc, health, result.Remaining, defense, now);
            }
        }
        NpcRepairPersistence.Advance(npc, attributes, now, repairEnergy);
        NpcBounty? reward = null;
        var aggression = world.Set<NpcAggression>().Find(npc.Id);
        if (result.Remaining.Destroyed)
        {
            if (aggression is not null)
            {
                world.Remove(aggression);
            }
            npc.DestroyedAt = now;
            if (
                npc.AnchorKind == NpcAnchorKind.Mission
                && world.Set<SavedMission>().Find(npc.EncounterId - MissionRules.FirstSiteId) is { } mission
                && EpicArcCatalog.IsSimulation(mission.MissionId)
            )
            {
                PilotMissionStore.Killed(world, catalog, npc, now);
                ClearUnreportedDamage(world, npc.Id);
                return new(new(npc.Id, defense, result.Remaining), result.Applied, true, null);
            }
            if (npc.Role != NpcRole.MissionStructure)
            {
                PilotTaskTrackingStore.Record(world, catalog, pilot.Id, now, TaskEvents.NpcDestroyed);
                ProjectContributions.Record(
                    world,
                    catalog,
                    new(
                        ProjectContributionKind.KillNpc,
                        pilot.Id,
                        1,
                        TypeId: npc.TypeId,
                        SolarSystemId: npc.SystemId,
                        TargetId: npc.Id,
                        TargetCorporationId: npc.CorporationId,
                        TargetFactionId: npc.FactionId
                    ),
                    now
                );
            }
            MilitiaObjectiveStore.Destroyed(world, catalog, npc, pilot, now);
            if (npc.AnchorKind == NpcAnchorKind.Abyssal)
            {
                Eden.World.Exploration.AbyssalStore.Killed(world, catalog, npc, pilot, now);
                ClearUnreportedDamage(world, npc.Id);
                return new(new(npc.Id, defense, result.Remaining), result.Applied, true, null);
            }
            if (incursionSite || NpcPopulationRules.IsIncursionPatrol(npc.AnchorKind))
            {
                MapStatisticsStore.Record(world, npc.SystemId, now, MapActivityKind.NpcShipLoss);
                if (incursionSite)
                {
                    CombatAnomalyStore.Killed(world, catalog, npc, now, pilot.Id);
                }
                else
                {
                    NpcPopulationSeeder.RecordKill(world, npc, now);
                }
                PilotInteractionHistoryStore.Destroyed(
                    world,
                    pilot.Id,
                    $"npc:{npc.Id}:{now}",
                    now,
                    npc.SystemId,
                    PilotInteractionHistoryStore.Npc(npc),
                    attacker,
                    []
                );
                return new(new(npc.Id, defense, result.Remaining), result.Applied, true, null);
            }
            bool militiaMission = MilitiaMissionCatalog.IsMilitia(world, npc);
            if (
                npc.Role
                    is NpcRole.Pirate
                        or NpcRole.Navy
                        or NpcRole.Customs
                        or NpcRole.Concord
                        or NpcRole.MilitiaNavy
                        or NpcRole.MilitiaComplexDefender
                && !NpcMotionRules.IsStationary(catalog.RequireItem(npc.TypeId).GroupId, npc.Role)
            )
            {
                var kind = npc.Role switch
                {
                    NpcRole.MilitiaComplexDefender => MapActivityKind.MilitiaComplexDefenderLoss,
                    NpcRole.MilitiaNavy => MapActivityKind.MilitiaNpcShipLoss,
                    _ => militiaMission ? MapActivityKind.MilitiaNpcShipLoss : MapActivityKind.NpcShipLoss,
                };
                MapStatisticsStore.Record(world, npc.SystemId, now, kind);
                if (npc.Role == NpcRole.Pirate)
                {
                    Eden.World.Sovereignty.SovereigntyDevelopmentPersistence.Record(
                        world,
                        npc.SystemId,
                        Eden.Gameplay.Sovereignty.SovereigntyActivityKind.Military,
                        1,
                        now
                    );
                }
            }
            NpcPopulationSeeder.RecordKill(world, npc, now);
            Eden.World.Exploration.CombatAnomalyStore.Killed(world, catalog, npc, now, pilot.Id);
            Eden.World.Agents.PilotMissionStore.Killed(world, catalog, npc, now);
            PilotSecurityStatusStore.RecordKill(world, catalog, pilot, npc, attributes, now);
            if (npc.Role != NpcRole.MilitiaObjective)
            {
                WreckStore.Create(world, catalog, npc, pilot, now);
            }
            var wreck = world.Set<WorldWreck>().Local.SingleOrDefault(w => w.NpcId == npc.Id);
            var loot = world
                .Set<OwnedItem>()
                .Local.Where(i => wreck != null && i.LocationId == wreck.Id)
                .Select(i => new CombatLostItem(i.TypeId, i.FlagId, i.Singleton, i.Quantity, 0, []))
                .ToArray();
            PilotInteractionHistoryStore.Destroyed(
                world,
                pilot.Id,
                $"npc:{npc.Id}:{now}",
                now,
                npc.SystemId,
                PilotInteractionHistoryStore.Npc(npc),
                attacker,
                loot
            );
            if (!militiaMission && npc.AnchorKind is not (NpcAnchorKind.MilitiaComplex or NpcAnchorKind.MilitiaObjective))
            {
                PilotInteractionHistoryStore.FactionLoss(world, catalog, pilot, npc, attributes, now);
            }
            long originalCents = militiaMission
                ? 0
                : NpcBountyCatalog.BaseCents(catalog, npc.TypeId, npc.CorporationId, npc.Role, attributes, npc.AnchorKind);
            decimal multiplier =
                world.Settings.Rewards.BountyMultiplier
                * IncursionSystemEffectStore.Bounties(LiveWorld.Find(world.WorldPath), npc.SystemId, now);
            if (originalCents > 0 && multiplier > 0)
            {
                multiplier *= DynamicBountyStore.BeginAward(world, catalog, npc.SystemId, now);
            }
            long cents = WorldTuningRules.Reward(originalCents, multiplier);
            long skillPoints = NpcSkillPointRewards.FromBounty(
                cents,
                world.Settings.Progression.KillSkillPointMultiplier,
                world.Settings.Progression.KillSkillPointPercent
            );
            if (cents > 0)
            {
                var live = LiveWorld.Find(world.WorldPath);
                var position = new SpacePosition(npc.X, npc.Y, npc.Z);
                var others =
                    live?.Fleets?.Fleetmates(pilot.Id)
                        .Where(member => EligibleForBounty(member, npc.SystemId, position, world))
                        .Select(member => member.Id)
                        .ToArray()
                    ?? [];
                long share = cents / (others.Length + 1);
                bool isModified = multiplier != 1m || cents != originalCents;
                var events = live?.BountyPayoutEvents;
                reward = ActivityRewardTickStore.RecordBounty(
                    world,
                    pilot,
                    npc,
                    cents - share * others.Length,
                    skillPoints,
                    now,
                    isModified,
                    events
                );
                if (share > 0)
                {
                    foreach (long recipient in others)
                    {
                        ActivityRewardTickStore.RecordBounty(world, world.Pilots.Find(recipient)!, npc, share, 0, now, isModified, events);
                    }
                }
            }
        }
        return new(new(npc.Id, defense, result.Remaining), result.Applied, result.Remaining.Destroyed, reward);
    }

    private static void ClearUnreportedDamage(WorldAction world, long npcId) =>
        world.RemoveRange(world.Filter<SavedCombatDamage>(row => row.VictimId == npcId));

    private static bool EligibleForBounty(FleetPilot member, int system, SpacePosition kill, WorldAction world)
    {
        if (member.SystemId != system || member.InTransit || member.Position is null || !world.PilotExists(member.Id))
        {
            return false;
        }
        if (ActivityRewardTickStore.IsBiomassed(world, member.Id))
        {
            return false;
        }
        var position = LiveWorld.Find(world.WorldPath)?.CombatForSystem(system)?.InformationPosition(member.ShipId) ?? member.Position;
        return position.DistanceTo(kill) <= FleetRules.CommandRange;
    }
}
