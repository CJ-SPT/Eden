using System.Collections.Frozen;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Mail;
using Eden.Data.World.Skills;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Skills;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Thermal;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Characters;
using Eden.World.Exploration;
using Eden.World.Inventory;
using Eden.World.Loot;
using Eden.World.Mail;
using Eden.World.Mining;
using Eden.World.Runtime.Combat;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime;

internal sealed partial class LiveReadModels(LiveWorld owner, WorldDatabase database)
{
    private readonly ResidentSnapshot<int, long> _resourceDeadline = new(
        "resident.resourceDeadline",
        "WorldBeltRenewal",
        "WorldEconomicPolicy"
    );

    internal bool TryResourceDeadline(out long deadline) => _resourceDeadline.TryRead(0, 0, out deadline);

    internal void ScheduleResources(long deadline) => _resourceDeadline.Publish(0, deadline, 0, long.MaxValue);

    private readonly ResidentSnapshot<int, SovereigntyStabilityEffect?> _stability = new(
        "resident.stability",
        "WorldSovereigntyUpgrade",
        "WorldSovereigntyClaim"
    );

    internal SovereigntyStabilityEffect? Stability(int system, Func<SovereigntyStabilityEffect?> load) => Read(_stability, system, load);

    private readonly ResidentSnapshot<(long Pilot, long Ship), IReadOnlyList<FittedModuleCondition>> _moduleConditions = new(
        "resident.moduleConditions",
        "WorldModuleCondition",
        "WorldFitRevision",
        "WorldPilot",
        "WorldShip"
    );

    internal IReadOnlyList<FittedModuleCondition> ModuleConditions(
        long pilot,
        long ship,
        Func<IReadOnlyList<FittedModuleCondition>> load
    ) => Read(_moduleConditions, (pilot, ship), load);

    private readonly ResidentSnapshot<long, LiveLearningState> _learning = new(
        "resident.learning",
        "WorldPilot",
        "WorldCharacterSheet",
        "WorldJumpClone",
        "WorldPilotImplant",
        "WorldImplantState",
        "WorldBooster",
        "WorldBoosterState",
        "WorldSkillInjectorState"
    );
    private readonly ResidentSnapshot<long, FreeSkillPointBalance> _points = new(
        "resident.freePoints",
        "WorldPilot",
        "WorldFreeSkillPoints"
    );
    private readonly ResidentSnapshot<long, long> _extraction = new("resident.extraction", "WorldSkillExtraction");
    private readonly ResidentSnapshot<long, FrozenDictionary<DogmaAttributeId, double>> _fits = new(
        "resident.fit",
        "WorldFitRevision",
        "WorldAccount"
    );
    private readonly ResidentSnapshot<int, bool> _unfinishedMissiles = new("resident.unfinishedMissiles", "WorldMissile");

    internal bool UnfinishedMissiles(int system, Func<bool> load) => Read(_unfinishedMissiles, system, load);

    private readonly ResidentSnapshot<(long Pilot, long Ship), IReadOnlyList<AutoMiningModule>> _autoMiningModules = new(
        "resident.autoMiningModules",
        "WorldFitRevision",
        "WorldAccount",
        "WorldConfigurationState"
    );

    internal IReadOnlyList<AutoMiningModule> AutoMiningModules(long pilot, long ship, Func<IReadOnlyList<AutoMiningModule>> load) =>
        ReadSkillDependent(_autoMiningModules, (pilot, ship), pilot, load);

    private readonly ResidentSnapshot<(long Pilot, long Ship, MiningFamily Family), AutoMiningHold> _autoMiningHolds = new(
        "resident.autoMiningHold",
        "WorldFitRevision",
        "WorldConfigurationState",
        "WorldAccount",
        "WorldItem",
        "ShipMiningHoldContents"
    );

    internal AutoMiningHold AutoMiningHold(long pilot, long ship, MiningFamily family, Func<AutoMiningHold> load) =>
        ReadSkillDependent(_autoMiningHolds, (pilot, ship, family), pilot, load);

    private readonly ResidentSnapshot<int, IReadOnlyList<StaticSpaceObject>> _asteroids = new("resident.asteroids");
    private readonly ResidentSnapshot<(int System, MiningFamily Family, long Catalog, bool Sovereignty), MiningSiteView> _miningSites = new(
        "resident.miningSites",
        "WorldMiningSite",
        "WorldSleeperSite",
        "WorldSovereigntyUpgrade",
        "WorldSovereigntyClaim",
        "WorldSovereigntyMiningLink"
    );
    private readonly ResidentSnapshot<long, AgencyOreView> _agencyOre = new(
        "resident.agencyOre",
        "WorldMiningSite",
        "WorldSovereigntyUpgrade"
    );
    private readonly ResidentSnapshot<long, AgencyBulwarkView> _agencyBulwark = new("resident.agencyBulwark", "WorldMiningSite");

    private readonly ResidentSnapshot<int, JetcanView> _jetcans = new("resident.jetcans", "WorldJetcan", "WorldPilotSecurity");

    internal IReadOnlyList<WreckContact> Jetcans(int system, long now) =>
        Read(_jetcans, system, () => JetcanStore.ReadContacts(owner, database, system, now), now, view => view.NextExpiry).Contacts;

    private sealed record WreckView(IReadOnlyList<WreckContact> Contacts, long NextDeadline, FrozenSet<long> Items);

    private readonly ResidentSnapshot<int, WreckView> _wrecks = new(
        "resident.wrecks",
        "WorldPilotSecurity",
        "WorldWreck",
        "WorldStructureLoot",
        "WorldDeployedCargoContainer",
        "WorldCargoContainer",
        "WorldPlanetaryLaunch",
        "WorldPlanetaryOffice",
        "WorldItemMembership",
        "WorldShip"
    );

    private readonly ResidentSnapshot<int, IReadOnlyList<DroneContact>> _drones = new(
        "resident.drones",
        "WorldDrone",
        "WorldDroneElectronicWarfare",
        "WorldItem",
        "WorldFitRevision",
        "WorldPilot",
        "WorldShip"
    );
    private readonly ResidentSnapshot<int, IReadOnlySet<(long Pilot, long Ship)>> _droneControllers = new(
        "resident.droneControllers",
        "WorldDrone"
    );

    internal IReadOnlyList<DroneContact> Drones(int system, Func<IReadOnlyList<DroneContact>> load) =>
        Read(_drones, system, () => Array.AsReadOnly(load().ToArray()));

    internal IReadOnlySet<(long Pilot, long Ship)> DroneControllers(Func<IReadOnlySet<(long Pilot, long Ship)>> load) =>
        Read(_droneControllers, 0, load);

    internal static LiveReadModels? Find(string path) => LiveWorld.Find(path)?.Reads;

    private T Read<TKey, T>(
        ResidentSnapshot<TKey, T> cache,
        TKey key,
        Func<T> load,
        long now = 0,
        Func<T, long>? expires = null,
        long? skillPilot = null
    )
        where TKey : notnull
    {
        return owner.Run(() => ReadOwned(cache, key, load, now, expires, skillPilot), nameof(Read));
    }

    private T ReadSkillDependent<TKey, T>(ResidentSnapshot<TKey, T> cache, TKey key, long pilot, Func<T> load)
        where TKey : notnull => Read(cache, key, load, skillPilot: pilot);

    private T ReadOwned<TKey, T>(
        ResidentSnapshot<TKey, T> cache,
        TKey key,
        Func<T> load,
        long now = 0,
        Func<T, long>? expires = null,
        long? skillPilot = null
    )
        where TKey : notnull
    {
        using var phase = SessionPerformance.Phase(cache.Name);
        using var ownership = owner.CurrentSystem is null ? owner.EnterShared() : owner.Enter();
        // Never publish data read from a caller's transaction, including rolled-back
        // or partially tracked changes. Ordinary stores remain the mutation owners.
        if (owner.HasOpenSqlTransaction || owner.Economy.HasActiveAction && owner.HasPersistenceOwnership)
        {
            return load();
        }
        if (skillPilot is not null)
        {
            now = owner.SimulationTime;
        }
        if (cache.TryRead(key, now, out var cached))
        {
            return cached;
        }
        long? skillDeadline = skillPilot is long pilot ? SkillDeadline(pilot, now) : null;
        var value = load();
        cache.Publish(
            key,
            value,
            now,
            skillDeadline ?? expires?.Invoke(value) ?? long.MaxValue,
            checked(ResidentSnapshot<TKey, T>.MinimumEntries + owner.CapsuleerJobs.Count)
        );
        return value;
    }

    private long SkillDeadline(long pilot, long now)
    {
        using var ownership = owner.EnterPersistence("read expert skill expiry");
        return Math.Min(owner.Economy.ExpertSkillDeadline(pilot, now), owner.Economy.CombatBoosterDeadline(pilot, now));
    }

    internal LiveLearningState Learning(long pilotId) =>
        Read(
            _learning,
            pilotId,
            () =>
                WorldActionScope.Inspect<LiveLearningState>(
                    database,
                    world =>
                    {
                        var implants = PilotImplantStore.Read(world, pilotId);
                        var boosters = world.Filter<SavedBooster>(b => b.PilotId == pilotId).OrderBy(b => b.Slot).ToArray();
                        var injector = world.Set<SavedSkillInjectorState>().Find(pilotId);
                        return new(
                            implants with
                            {
                                Implants = Array.AsReadOnly(implants.Implants.ToArray()),
                            },
                            Array.AsReadOnly(
                                boosters.Select(b => new LiveLearningBooster(b.Snapshot(), b.RemainingInjectionUses)).ToArray()
                            ),
                            world.Set<SavedBoosterState>().Find(pilotId)?.Revision ?? 0,
                            injector?.NextAlphaInjection ?? 0,
                            injector?.Revision ?? 0
                        );
                    }
                )
        );

    internal FreeSkillPointBalance Points(long pilot, Func<FreeSkillPointBalance> load) => Read(_points, pilot, load);

    internal long Extraction(long pilot, Func<long> load) => Read(_extraction, pilot, load);

    internal IReadOnlyDictionary<DogmaAttributeId, double> Fit(long pilot, Func<IReadOnlyDictionary<DogmaAttributeId, double>> load) =>
        ReadSkillDependent(_fits, pilot, pilot, () => load().ToFrozenDictionary());

    internal IReadOnlyList<StaticSpaceObject> Asteroids(int system, Func<IReadOnlyList<StaticSpaceObject>> load) =>
        Read(_asteroids, system, () => Array.AsReadOnly(load().ToArray()));

    internal MiningSiteView MiningSites(
        int system,
        MiningFamily family,
        long catalog,
        long now,
        Func<MiningSiteView> load,
        bool sovereignty = false
    ) => Read(_miningSites, (system, family, catalog, sovereignty), load, now, view => view.Deadline);

    internal AgencyOreView AgencyOre(long catalog, long now, Func<AgencyOreView> load) =>
        Read(_agencyOre, catalog, load, now, view => view.Deadline);

    internal AgencyBulwarkView AgencyBulwark(long catalog, long now, Func<AgencyBulwarkView> load) =>
        Read(_agencyBulwark, catalog, load, now, view => view.Deadline);

    internal IReadOnlyList<WreckContact> Wrecks(int system, long now, Func<IReadOnlyList<WreckContact>> load) =>
        Read(
            _wrecks,
            system,
            () =>
            {
                var contacts = Array.AsReadOnly(load().ToArray());
                return WorldActionScope.Inspect(
                    database,
                    world =>
                    {
                        long wreckExpiry =
                            world.Filter<WorldWreck>(w => w.SystemId == system && w.ExpiresAt > now).Min(w => (long?)w.ExpiresAt)
                            ?? long.MaxValue;
                        long launchExpiry = Eden.World.Planetary.PlanetaryOrbitStore.NextExpiry(world, system, now);
                        long structureExpiry =
                            world
                                .Filter<Eden.Data.World.Structures.SavedStructureLoot>(row => row.SystemId == system && row.ExpiresAt > now)
                                .Min(row => (long?)row.ExpiresAt)
                            ?? long.MaxValue;
                        long deployedDeadline =
                            world
                                .Filter<SavedDeployedCargoContainer>(row => row.SystemId == system)
                                .Select(CargoContainerDeployment.NextDeadline)
                                .Where(deadline => deadline > now)
                                .Min()
                            ?? long.MaxValue;
                        var ids = contacts.Select(c => c.Id).ToHashSet();
                        var items = world.Filter<OwnedItem>(i => ids.Contains(i.LocationId)).Select(i => i.Id).ToFrozenSet();
                        long nextDeadline = Math.Min(Math.Min(structureExpiry, deployedDeadline), Math.Min(wreckExpiry, launchExpiry));
                        return new WreckView(contacts, nextDeadline, items);
                    }
                );
            },
            now,
            view => view.NextDeadline
        ).Contacts;

    internal void Observe(IReadOnlyCollection<CombatRowChange> changes)
    {
        _information.Observe(
            changes,
            (key, change) =>
                change.Table switch
                {
                    "WorldPilot" => key.Pilot == change.Id,
                    "WorldShip" => key.Ship == change.Id,
                    _ => key.Module == change.Id,
                }
        );
        foreach (var change in changes)
        {
            if (change.Table == "WorldAsteroidGeometry" && change.System is int system && !MissionMiningRules.IsDeposit(change.Id))
            {
                _asteroids.Remove(system);
            }
            else if (change.Table == "WorldAsteroid" && !change.Resident && !MissionMiningRules.IsDeposit(change.Id))
            {
                _asteroids.Clear();
            }
            if (change.Table == "WorldPilot")
            {
                _gateWatcherShips.Remove(change.Id);
            }
            if (change.Table is "WorldPosition" or "WorldShip")
            {
                _gateWatcherPositions.Remove(change.Id);
            }
        }
        _directionalObservers.ObserveValues(
            changes,
            (pilot, view, change) =>
                change.Table switch
                {
                    "WorldPilot" or "WorldFitRevision" => pilot == change.Id,
                    "WorldShip" or "WorldPosition" => view.ShipId == change.Id,
                    _ => true,
                }
        );
        if (changes.Any(c => c.Table == "schema"))
        {
            Clear();
            return;
        }
        ObserveSystemContacts(changes);
        _directionalProbes.ObserveValues(
            changes,
            (system, probes, change) =>
                change.System is null || change.System == system || probes.Any(probe => probe.Contact.Id == change.Id)
        );
        ObserveVacantShips(changes);
        ObserveSpatialNavigation(changes);
        _spatialMembership.Observe(
            changes,
            (key, change) =>
                change.Table switch
                {
                    "WorldPilot" => key.Pilot == change.Id,
                    "WorldShip" => key.Ship == change.Id,
                    _ => key.Module == change.Id,
                }
        );
        _resourceDeadline.Observe(changes);
        _stability.Observe(changes);
        ObservePlayerBountyPools(changes);
        _allianceBillingDeadline.Observe(changes);
        _allianceSocial.Observe(changes, (alliance, change) => alliance == change.Id);
        _moduleConditions.ObserveValues(
            changes,
            (key, conditions, change) =>
                change.Table switch
                {
                    "WorldPilot" or "WorldFitRevision" => key.Pilot == change.Id,
                    "WorldShip" => key.Ship == change.Id,
                    _ => conditions.Any(c => c.Condition.ItemId == change.Id),
                }
        );
        _missionSites.ObserveValues(
            changes,
            (_, view, change) =>
                change.Table switch
                {
                    "WorldAsteroid" => change.Id == 0
                        || MissionMiningRules.IsDeposit(change.Id)
                            && view.Sites.Any(s => s.Private && s.Id == MissionMiningRules.MissionId(change.Id)),
                    "WorldHackingContainer" => MissionContainerRules.IsContainer(change.Id)
                        && view.Sites.Any(s => s.Private && s.Objects.Any(o => o.Id == change.Id)),
                    _ => true,
                }
        );
        ObserveMissionTracking(changes);
        _learning.Observe(changes, (pilot, change) => change.Table != "WorldPilot" || pilot == change.Id);
        _points.Observe(changes, (pilot, change) => pilot == change.Id);
        _extraction.Observe(changes, (pilot, change) => pilot == change.Id);
        _fits.Observe(changes, (pilot, change) => change.Table == "WorldAccount" || pilot == change.Id);
        _autoMiningModules.Observe(changes, (key, change) => change.Table != "WorldFitRevision" || key.Pilot == change.Id);
        _autoMiningHolds.Observe(
            changes,
            (key, change) =>
                change.Table switch
                {
                    "WorldFitRevision" => key.Pilot == change.Id,
                    "ShipMiningHoldContents" => key.Ship == change.Id,
                    "WorldItem" => !change.Resident,
                    _ => true,
                }
        );
        ObserveDefenseProfiles(changes);
        _unfinishedMissiles.Observe(changes);
        _miningSites.Observe(changes);
        _agencyOre.Observe(changes);
        _agencyBulwark.Observe(changes);
        ObserveStructures(changes);
        _droneControllers.Observe(changes);
        _corporationChangeHeads.Observe(changes);
        _corporationLoyalty.Observe(changes, (pilot, change) => change.Table != "WorldPilot" || pilot == change.Id);
        _corporations.Observe(changes);
        _corporationIdentities.Observe(changes, (pilot, change) => change.Table != "WorldPilot" || pilot == change.Id);
        _crimewatch.Observe(changes);
        _concord.Observe(changes);
        _concordOffline.Observe(changes);
        _loggedOff.Observe(changes);
        ObserveSpace(changes);
        ObserveFlightEffects(changes);
        _commandBursts.Observe(changes, (ship, change) => change.Table == "WorldCommandBurst" ? !change.Resident : ship == change.Id);
        ObservePolling(changes);
    }

    internal void Clear()
    {
        _information.Clear();
        _gateWatcherShips.Clear();
        _gateWatcherPositions.Clear();
        _directionalObservers.Clear();
        _directionalContacts.Clear();
        _directionalProbes.Clear();
        _vacantShips.Clear();
        _spatialNavigation.Clear();
        _spatialMembership.Clear();
        _resourceDeadline.Clear();
        _stability.Clear();
        ClearPlayerBountyPools();
        _allianceBillingDeadline.Clear();
        _allianceSocial.Clear();
        _moduleConditions.Clear();
        _missionSites.Clear();
        _missionTracking.Clear();
        _learning.Clear();
        _points.Clear();
        _extraction.Clear();
        _fits.Clear();
        _defenseProfiles.Clear();
        _asteroids.Clear();
        _autoMiningModules.Clear();
        _autoMiningHolds.Clear();
        _unfinishedMissiles.Clear();
        _miningSites.Clear();
        _agencyOre.Clear();
        _agencyBulwark.Clear();
        _structures.Clear();
        _structureNames.Clear();
        _wrecks.Clear();
        _drones.Clear();
        _droneControllers.Clear();
        _corporationChangeHeads.Clear();
        _corporationLoyalty.Clear();
        _corporations.Clear();
        _corporationIdentities.Clear();
        _crimewatch.Clear();
        _concord.Clear();
        _concordOffline.Clear();
        _loggedOff.Clear();
        ClearSpace();
        ClearFlightEffects();
        _commandBursts.Clear();
        ClearPolling();
    }
}
