using Eden.Data.Catalog;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Mining;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Ships;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Registration;
using Eden.World.Agents;
using Eden.World.Catalog;
using Eden.World.Exploration;
using Eden.World.FactionWarfare;
using Eden.World.Mining;
using Eden.World.Propulsion;
using Eden.World.Runtime;
using Eden.World.Runtime.Combat;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Combat.Npcs;

[Injectable]
internal sealed class NpcEncounterStore(
    WorldDatabase database,
    INpcPopulationSeeder? population = null,
    NpcProfileCatalog? hullProfiles = null,
    MilitiaHubStore? militiaHubs = null
) : INpcEncounters, INpcSimulation
{
    public NpcSceneContacts ReadScene(int systemId, SpacePosition position, long now)
    {
        return LiveWorld.Execute(database.Path, systemId, () => ReadSceneOwned(systemId, position, now), nameof(ReadScene));
    }

    private NpcSceneContacts ReadSceneOwned(int systemId, SpacePosition position, long now)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        CombatAnomalyStore.AdvanceSleeperEscalations(database, systemId, now);
        PilotMissionStore.AdvanceMissionReinforcements(database, systemId, now);
        militiaHubs?.Ensure(systemId, now);
        using (database.EnterMovement())
        {
            return LiveCombatRuntime
                    .Find(database.Path)
                    ?.ReadScene(systemId, position, now, force => RefreshPopulation(systemId, now, force))
                ?? NpcSceneContacts.From(List(systemId, now), systemId, position);
        }
    }

    public IReadOnlyList<NpcContact> List(int systemId, long now)
    {
        return LiveWorld.Execute(database.Path, systemId, () => ListOwned(systemId, now), nameof(List));
    }

    private IReadOnlyList<NpcContact> ListOwned(int systemId, long now)
    {
        // Take the resident owner before the shared movement gate. Bot execution
        // already owns the world when it requests these same views.
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        CombatAnomalyStore.AdvanceSleeperEscalations(database, systemId, now);
        PilotMissionStore.AdvanceMissionReinforcements(database, systemId, now);
        militiaHubs?.Ensure(systemId, now);
        using (database.EnterMovement())
        {
            if (
                LiveCombatRuntime
                    .Find(database.Path)
                    ?.Contacts(
                        systemId,
                        now,
                        () => Read(systemId, now, force: IncursionStore.MayHaveSite(systemId, now)),
                        force => RefreshPopulation(systemId, now, force)
                    ) is
                { } resident
            )
            {
                return resident;
            }
            return Read(systemId, now);
        }
    }

    public IReadOnlyList<NpcSimulationContact> Advance(int systemId, long now)
    {
        return LiveWorld.Execute(database.Path, systemId, () => AdvanceOwned(systemId, now), nameof(Advance));
    }

    private IReadOnlyList<NpcSimulationContact> AdvanceOwned(int systemId, long now)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        CombatAnomalyStore.AdvanceSleeperEscalations(database, systemId, now);
        PilotMissionStore.AdvanceMissionReinforcements(database, systemId, now);
        militiaHubs?.Ensure(systemId, now);
        using (database.EnterMovement())
        {
            if (
                LiveCombatRuntime.Find(database.Path)?.Simulate(systemId, now, force => RefreshPopulation(systemId, now, force)) is
                { } resident
            )
            {
                return resident;
            }
            Read(systemId, now, false);
            return WorldActionScope.Inspect(
                database,
                world =>
                    world
                        .Set<WorldNpc>()
                        .Where(n =>
                            n.SystemId == systemId
                            && n.DestroyedAt == null
                            && n.RetiredAt == null
                            && (n.ExpiresAt == null || n.ExpiresAt > now)
                        )
                        .OrderBy(n => n.Id)
                        .AsEnumerable()
                        .Select(n => new NpcSimulationContact(n.Id, new(n.X, n.Y, n.Z), n.Navigation == NpcNavigationState.Warping))
                        .ToArray()
            );
        }
    }

    private long RefreshPopulation(int systemId, long now, bool force)
    {
        if (population is null)
        {
            return long.MaxValue;
        }
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            Read(systemId, now, buildContacts: false, force);
            return database.PopulationDeadlines[systemId];
        }
        using var phase = SessionPerformance.Phase("resident.npcPopulation");
        long stamp = now / TimeSpan.TicksPerSecond;
        bool seed =
            force
            || database.PopulationStamps.GetValueOrDefault(systemId, -1) != stamp
            || database.PopulationDeadlines.GetValueOrDefault(systemId, long.MaxValue) <= now;
        using var shared = live.EnterShared("resident population participants", TransactionParticipants.None);
        var participants =
            live.Economy.IsLoaded && !live.Economy.HasActiveAction
                ? PopulationParticipants(NpcPopulationMember.FromSnapshots(live.Economy.PopulationMembers(systemId)), systemId, now)
                : live.Economy.Inspect(world => PopulationParticipants(world, systemId, now));
        long due;
        if (seed)
        {
            using var transaction = live.Economy.Begin(participants);
            using CatalogDbContext catalog = new(database.CatalogPath);
            population.Seed(transaction, catalog, systemId, now);
            due = population.NextUpdate(transaction, systemId, now);
            transaction.Commit();
        }
        else
        {
            due = live.Economy.Inspect(world => population.NextUpdate(world, systemId, now), participants);
        }
        database.PopulationStamps[systemId] = stamp;
        database.PopulationDeadlines[systemId] = due;
        return due;
    }

    internal static TransactionParticipants PopulationParticipants(WorldAction world, int system, long now) =>
        PopulationParticipants(NpcPopulationMember.InSystem(world, system), system, now);

    private static TransactionParticipants PopulationParticipants(IEnumerable<NpcPopulationMember> members, int system, long now)
    {
        bool replacesBeltPirates = IncursionStore.MayHaveSite(system, now);
        var npcs = members
            .Where(n =>
                n.Active
                && (
                    NpcPopulationRules.IsMining(n.Role)
                    || n.Role == NpcRole.Convoy
                    || NpcPopulationRules.IsIncursionPatrol(n.AnchorKind)
                    || replacesBeltPirates && IncursionRoamingPopulation.IsNativeBeltPirate(n)
                    || n.TypeId == NpcEncounterDefinitions.GuristasRookieType
                    || n.ExcludedPirate
                )
            )
            .Select(n => new SimulationResource(SharedSimulationResource.Npc, n.Id))
            .ToArray();
        return new(systems: [system], resources: npcs);
    }

    private IReadOnlyList<NpcContact> Read(int systemId, long now, bool buildContacts = true, bool force = false)
    {
        using WorldActionScope transaction = new(database, select: world => PopulationParticipants(world, systemId, now));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        long populationStamp = now / TimeSpan.TicksPerSecond;
        if (
            population is not null
            && (
                force
                || database.PopulationStamps.GetValueOrDefault(systemId, -1) != populationStamp
                || database.PopulationDeadlines.GetValueOrDefault(systemId, long.MaxValue) <= now
            )
        )
        {
            population.Seed(world, catalog, systemId, now);
        }
        world.SaveChanges();
        var npcs = world
            .Set<WorldNpc>()
            .Where(n =>
                n.SystemId == systemId && n.DestroyedAt == null && n.RetiredAt == null && (n.ExpiresAt == null || n.ExpiresAt > now)
            )
            .OrderBy(n => n.Id)
            .ToArray();
        var ids = npcs.Select(n => n.Id).ToArray();
        var mining = world.Set<WorldNpcMiningMember>().Where(m => Enumerable.Contains(ids, m.NpcId)).ToDictionary(m => m.NpcId);
        var ewar = world
            .Set<WorldNpcEwar>()
            .Where(e => Enumerable.Contains(ids, e.NpcId) && e.AppliedJson != null)
            .AsEnumerable()
            .Select(e => e.Contact()!)
            .ToLookup(e => e.SourceId);
        var aggression = world.Set<NpcAggression>().Where(a => Enumerable.Contains(ids, a.NpcId)).ToDictionary(a => a.NpcId);
        var repairIds = npcs.Where(n => NpcRepairRules.IsDue(n.ShieldRepairAt, n.ArmorRepairAt, now)).Select(n => n.Id).ToArray();
        var repairEnergy =
            repairIds.Length == 0
                ? null
                : world.Set<WorldNpcEnergy>().Where(e => Enumerable.Contains(repairIds, e.NpcId)).ToDictionary(e => e.NpcId);
        var profiles = npcs.Select(n => n.TypeId).Distinct().ToDictionary(id => id, id => ReadProfile(catalog, id));
        NpcWeaponContact? Weapon(WorldNpc npc)
        {
            var attributes = profiles[npc.TypeId].Attributes;
            double duration = attributes.GetValueOrDefault(DogmaAttributeId.WeaponCycleTime);
            return
                aggression.TryGetValue(npc.Id, out var active)
                && active.LastShotAt is long started
                && now >= started
                && now - started < duration * TimeSpan.TicksPerMillisecond
                ? new(
                    active.LastTargetId ?? active.TargetShipId,
                    checked((int)attributes.GetValueOrDefault(DogmaAttributeId.EntityTurretType)),
                    started,
                    duration
                )
                : null;
        }
        var tackle = PilotTackleStore.NpcTackles(world, ids);
        var effective = npcs.ToDictionary(
            n => n.Id,
            n => TackleDefinitions.NpcAttributes(profiles[n.TypeId].Attributes, tackle[n.Id].Select(t => t.Module()).ToArray())
        );
        foreach (var npc in npcs)
        {
            NpcRepairPersistence.Advance(npc, profiles[npc.TypeId].Attributes, now, repairEnergy?.GetValueOrDefault(npc.Id));
            if (NpcMotion.Engaged(npc) && !aggression.ContainsKey(npc.Id))
            {
                NpcMotion.Return(npc, profiles[npc.TypeId].Type.GroupId);
            }
            if (npc.Navigation == NpcNavigationState.Returning && !database.MotionStamps.ContainsKey(systemId))
            {
                NpcMotion.Advance(npc, NpcMotion.Home(npc, catalog), profiles[npc.TypeId].Type, effective[npc.Id], now, returning: true);
            }
        }
        world.SaveChanges();
        decimal bountyMultiplier =
            database.Settings.Rewards.BountyMultiplier * IncursionSystemEffectStore.Bounties(LiveWorld.Find(database.Path), systemId, now);
        NpcContact[] contacts = buildContacts
            ? npcs.Select(n =>
                {
                    var (type, attributes, defense) = profiles[n.TypeId];
                    return new NpcContact(
                        n.Id,
                        n.TypeId,
                        type.GroupId,
                        type.CategoryId,
                        n.CorporationId,
                        n.Name ?? type.Name,
                        systemId,
                        new(n.X, n.Y, n.Z),
                        type.Mass ?? 0,
                        (float)(type.Radius ?? 0),
                        (float)effective[n.Id].GetValueOrDefault(DogmaAttributeId.MaxVelocity),
                        NpcMotion.Agility(attributes),
                        new(
                            n.Id,
                            defense,
                            new(
                                ChargedResource.Recharged(
                                    n.ShieldCharge,
                                    defense.Shield,
                                    defense.ShieldRechargeMilliseconds,
                                    Math.Max(0, (now - n.UpdatedAt) / (double)TimeSpan.TicksPerMillisecond)
                                ),
                                Math.Max(0, defense.Armor - n.ArmorDamage),
                                Math.Max(0, defense.Structure - n.StructureDamage)
                            )
                        ),
                        Weapon(n),
                        NpcMotion.Contact(
                            n,
                            type.GroupId,
                            effective[n.Id],
                            aggression.GetValueOrDefault(n.Id)?.TargetShipId ?? 0,
                            NpcMotion.Home(n, catalog),
                            now
                        ),
                        database.MotionStamps.GetValueOrDefault(systemId),
                        database.CollisionStamps.GetValueOrDefault(n.Id, -1) == database.MotionStamps.GetValueOrDefault(systemId),
                        n.Role,
                        n.FactionId,
                        n.RepairRevision,
                        ewar[n.Id].Any() ? ewar[n.Id].ToArray() : null,
                        mining
                            .GetValueOrDefault(n.Id)
                            ?.Activity(
                                n,
                                attributes.GetValueOrDefault(DogmaAttributeId.BehaviorMiningDuration),
                                now,
                                checked((int)attributes.GetValueOrDefault(DogmaAttributeId.EntityTurretType))
                            ),
                        (mining.GetValueOrDefault(n.Id)?.Transit(n) ?? CombatAnomalyStore.DrifterTransit(world, n))?.Course(
                            database.MotionStamps.GetValueOrDefault(systemId),
                            now,
                            new(
                                0,
                                (float)(type.Radius ?? 0),
                                type.Mass ?? 0,
                                NpcMotion.Agility(attributes),
                                (float)effective[n.Id].GetValueOrDefault(DogmaAttributeId.MaxVelocity),
                                0
                            )
                        )
                    )
                    {
                        AnchorKind = n.AnchorKind,
                        AnchorId = n.BeltId,
                        StandingThresholds = profiles[n.TypeId].StandingThresholds,
                        BountyCents = WorldTuningRules.Reward(
                            NpcBountyCatalog.BaseCents(catalog, n.TypeId, n.CorporationId, n.Role, attributes, n.AnchorKind),
                            bountyMultiplier
                        ),
                    };
                })
                .ToArray()
            : [];
        // A route deadline can fall between two reads in the same wall-clock
        // second. Keep the exact due time in addition to the coarse seed stamp.
        long nextPopulation = population?.NextUpdate(world, systemId, now) ?? long.MaxValue;
        transaction.Commit();
        if (population is not null)
        {
            database.PopulationStamps[systemId] = populationStamp;
            database.PopulationDeadlines[systemId] = nextPopulation;
        }
        return contacts;
    }

    private sealed record Profile(CatalogItemDefinition Type, IReadOnlyDictionary<DogmaAttributeId, double> Attributes, HullDefense Defense)
    {
        public NpcStandingThresholds? StandingThresholds { get; init; }
    }

    private Profile ReadProfile(CatalogDbContext catalog, int typeId)
    {
        var profile = (hullProfiles ?? new NpcProfileCatalog(cache: false)).Read(catalog, typeId);
        return new(profile.Type, profile.Attributes, profile.Defense) { StandingThresholds = profile.StandingThresholds };
    }

    public bool WasDestroyed(long npcId) =>
        WorldActionScope.Inspect(database, world => world.Set<WorldNpc>().Find(npcId)?.DestroyedAt is not null);
}
