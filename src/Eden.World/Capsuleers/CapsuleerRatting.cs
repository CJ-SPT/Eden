using Eden.Data.World.Inventory;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Infrastructure.Registration;
using Eden.World.Ammunition;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Combat;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Capsuleers;

[Injectable]
internal sealed class CapsuleerRatting(
    WorldDatabase database,
    INpcEncounters encounters,
    IWrecks wrecks,
    CapsuleerDefense defense,
    IPilotDrones drones,
    ICombatAnomalies anomalies
)
{
    private const int MaximumCachedAssessments = 512;

    private readonly Dictionary<int, DamageVector> _missileDamage = [];
    private readonly Dictionary<long, AssessmentEntry> _assessments = [];

    private sealed record AssessmentEntry(
        ShipHealth Health,
        double Capacitor,
        RattingWeapon[] Weapons,
        RattingOpponent[] Enemies,
        double SupportCapacitor,
        int MaximumClearSeconds,
        CapsuleerCombatRoutinePolicy Combat,
        RattingAssessment Result
    );

    internal CombatAnomaly? ScoutAnomaly(int system, long now, long pilot, long sequence, BeltMemory[] memory, long elapsed) =>
        anomalies
            .List(system, now)
            .Where(s =>
                !s.IsSignature
                && !s.Ded
                && !s.Wormhole
                && s.Exploration is null
                && s.Mining is null
                && s.ArchetypeId is null or CombatAnomalyRules.CombatSiteArchetypeId
                && s.Difficulty <= 3
                && !memory.Any(b => b.BeltId == s.Id && b.Until > elapsed)
            )
            .OrderBy(s => TravelerRoutineRules.Mix((ulong)s.Id ^ (ulong)pilot ^ (ulong)sequence))
            .FirstOrDefault();

    internal void Arrive(DockedPilot pilot, long now) => anomalies.Arrive(pilot.SystemId, pilot.Position!, now);

    internal NpcContact[] Pirates(DockedPilot pilot, StaticSpaceObject site, long now) =>
        encounters
            .ReadScene(pilot.SystemId, pilot.Position!, now)
            .Visible.Where(n =>
                n.Role == NpcRole.Pirate
                && n.AnchorId == site.Id
                && (
                    site.Id >= CombatAnomalyRules.FirstSiteId
                        ? n.AnchorKind == NpcAnchorKind.Anomaly
                        : NpcPopulationRules.IsNativeBelt(n.AnchorKind)
                )
                && WithinSite(site, n.Position)
                && WithinSite(site, pilot.Position!)
                && !n.Health.Remaining.Destroyed
                && n.Warp is null
                && pilot.Position!.DistanceTo(n.Position) <= NpcEncounterDefinitions.VisibilityRange
            )
            .OrderBy(n => n.Id)
            .ToArray();

    internal CapsuleerAttacker? MilitiaDefender(DockedPilot pilot, long defender, long now)
    {
        var target = encounters
            .ReadScene(pilot.SystemId, pilot.Position!, now)
            .Visible.FirstOrDefault(npc =>
                npc.Id == defender && npc.Role == NpcRole.MilitiaComplexDefender && !npc.Health.Remaining.Destroyed && npc.Warp is null
            );
        return target is null
            ? null
            : new(
                0,
                target.Id,
                target.TypeId,
                target.Position,
                target.Navigation?.Velocity ?? SpacePosition.Zero,
                target.Radius,
                LiveCombatRuntime.Find(database.Path)?.RattingNpc(target.Id, now)?.SignatureRadius ?? 1,
                0,
                false,
                true
            );
    }

    internal IReadOnlyList<WreckContact> Wrecks(DockedPilot pilot, StaticSpaceObject site, long now, bool includeEmpty) =>
        wrecks
            .List(pilot.SystemId, now)
            .Where(w =>
                w.OwnerId == pilot.PilotId
                && WithinSite(site, w.Position)
                && (!w.Empty || includeEmpty && w.GroupId == WreckDefinitions.Group)
                && w.Id < WreckDefinitions.FirstPlayerWreckId
                && pilot.Position!.DistanceTo(w.Position) <= WreckDefinitions.VisibilityRange
            )
            .ToArray();

    private static bool WithinSite(StaticSpaceObject site, SpacePosition position) =>
        site.Id >= CombatAnomalyRules.FirstSiteId || site.Position.DistanceTo(position) <= NpcEncounterDefinitions.ChaseLeash;

    internal RattingAssessment Assess(
        DockedPilot pilot,
        NpcContact[] contacts,
        long now,
        CapsuleerDefenseState? defenseState = null,
        long remainingTicks = long.MaxValue
    )
    {
        var profile = defense.Profile(pilot.PilotId);
        var runtime = LiveCombatRuntime.Find(database.Path);
        var ship = runtime?.DefenseShip(pilot.PilotId, now);
        var hull = (Eden.Gameplay.Ships.HullClass)pilot.ShipGroupId;
        if (ship is null || !profile.Combat || TrafficRules.LightHull(hull))
        {
            return new(false, double.PositiveInfinity, 0, "No supported resident combat fit.");
        }
        var weapons = profile
            .RattingWeapons.Select(source =>
            {
                if (ship.Turrets.TryGetValue(source.Weapon.ItemId, out var turret))
                {
                    int loaded = turret.Quantity / Math.Max(1, turret.Definition.Rounds);
                    double ready = 0;
                    if (source.MagazineShots > 0 && turret.ReadyAt > now && defenseState is not null)
                    {
                        var bank = ship.Banks.Values.FirstOrDefault(members => members.Contains(source.Weapon.ItemId));
                        bool reloading = defenseState.Cycles.Any(cycle =>
                            cycle.Effect == DogmaEffect.Online
                            && !cycle.Unavailable
                            && (cycle.ModuleId == source.Weapon.ItemId || bank?.Contains(cycle.ModuleId) == true)
                        );
                        if (reloading)
                        {
                            ready = (turret.ReadyAt - now) / (double)TimeSpan.TicksPerSecond;
                        }
                    }
                    return source with
                    {
                        Weapon = turret.Definition.Weapon,
                        AvailableShots =
                            turret.Definition.Error is null && (!turret.Definition.AmmoFed || turret.Quantity > 0)
                                ? Math.Min(
                                    source.AvailableShots,
                                    turret.Definition.Energy || !turret.Definition.AmmoFed
                                        ? int.MaxValue
                                        : source.AvailableShots - Math.Max(0, source.LoadedShots - loaded)
                                )
                                : 0,
                        LoadedShots = loaded,
                        ReadySeconds = ready,
                    };
                }
                return source;
            })
            .Where(w => w.AvailableShots > 0)
            .ToArray();
        var activeDrones = drones
            .List(pilot.SystemId, now)
            .Where(d =>
                d.PilotId == pilot.PilotId
                && d.ShipId == pilot.ShipId
                && !d.Health.Remaining.Destroyed
                && d.Profile.Kind != CombatDroneKind.Sentry
            )
            .ToArray();
        if (activeDrones.Length > 0)
        {
            weapons = weapons
                .Where(w => w.Weapon.ItemId > 0)
                .Concat(
                    activeDrones.Select(d => new RattingWeapon(
                        new(
                            -d.Id,
                            d.Profile.TypeId,
                            0,
                            d.Profile.Damage,
                            d.Profile.CycleMilliseconds,
                            d.Profile.Optimal,
                            d.Profile.Falloff,
                            d.Profile.Tracking,
                            d.Profile.SignatureReference,
                            0
                        ),
                        int.MaxValue
                    ))
                )
                .ToArray();
        }
        int damageReduction = database.Settings.Capsuleers.RatDamageReductionPercent;
        List<RattingOpponent> enemies = [];
        foreach (var contact in contacts)
        {
            var npc = runtime!.RattingNpc(contact.Id, now);
            if (npc is null || npc.ElectronicWarfare.Count > 0)
            {
                return new(false, double.PositiveInfinity, 0, "Unsupported or electronic-warfare encounter.");
            }
            var attributes = npc.Attributes;
            double cycle = attributes.GetValueOrDefault(DogmaAttributeId.WeaponCycleTime);
            DamageVector incoming =
                cycle > 0
                    ? new DamageVector(
                        attributes.GetValueOrDefault(DogmaAttributeId.EmDamage),
                        attributes.GetValueOrDefault(DogmaAttributeId.ExplosiveDamage),
                        attributes.GetValueOrDefault(DogmaAttributeId.KineticDamage),
                        attributes.GetValueOrDefault(DogmaAttributeId.ThermalDamage)
                    ).Scale(attributes.GetValueOrDefault(DogmaAttributeId.DamageMultiplier) * 1500 / cycle)
                    : DamageVector.None;
            if (attributes.GetValueOrDefault(DogmaAttributeId.EntityMissileType) is > 0 and var missile)
            {
                double duration = attributes.GetValueOrDefault(DogmaAttributeId.EntityMissileCycle);
                if (duration <= 0)
                {
                    return new(false, double.PositiveInfinity, 0, "Unknown incoming missile cycle.");
                }
                if (!_missileDamage.TryGetValue(contact.TypeId, out var missileDamage))
                {
                    using CatalogDbContext catalog = new(database.CatalogPath);
                    missileDamage = NpcMissileRules.Warhead(PilotFittingStore.ReadAttributes(catalog, (int)missile), attributes).Damage;
                    _missileDamage[contact.TypeId] = missileDamage;
                }
                var dps = missileDamage.Scale(1000 / duration);
                incoming = new(
                    incoming.Em + dps.Em,
                    incoming.Explosive + dps.Explosive,
                    incoming.Kinetic + dps.Kinetic,
                    incoming.Thermal + dps.Thermal
                );
            }
            double Repair(NpcRepairCycle? repair) => repair is null ? 0 : repair.Amount * TimeSpan.TicksPerSecond / repair.DurationTicks;
            double distance = Math.Max(1, pilot.Position!.DistanceTo(npc.Position) - pilot.Flight.ShipRadius - npc.Radius);
            if (distance > profile.TargetRange)
            {
                return new(false, double.PositiveInfinity, 0, "Outside targeting range.");
            }
            enemies.Add(
                new(
                    npc.Id,
                    npc.Health.Defense,
                    npc.Health.At(now),
                    npc.SignatureRadius,
                    Math.Max(npc.Velocity.Length, attributes.GetValueOrDefault(DogmaAttributeId.MaxVelocity)),
                    distance,
                    incoming.Scale(RattingRules.IncomingDamageMultiplier(npc.Role, true, damageReduction)),
                    Repair(npc.RepairProfile.Shield),
                    Repair(npc.RepairProfile.Armor)
                )
            );
        }
        double capacitor = Eden.Gameplay.Ships.ChargedResource.Recharged(
            ship.Capacitor,
            ship.CapacitorCapacity,
            ship.CapacitorRechargeMilliseconds,
            Math.Max(0, (now - ship.CapacitorAt) / (double)TimeSpan.TicksPerMillisecond)
        );
        double support = profile
            .Modules.Where(m => m.Effect is not (DogmaEffect.LaserFired or DogmaEffect.ProjectileFired or DogmaEffect.UseMissiles))
            .Sum(m =>
                m.Attributes.GetValueOrDefault(DogmaAttributeId.CapacitorNeed)
                * 1000
                / Math.Max(
                    1,
                    m.Attributes.GetValueOrDefault(
                        DogmaAttributeId.Duration,
                        m.Attributes.GetValueOrDefault(DogmaAttributeId.WeaponCycleTime, 1000)
                    )
                )
            );
        var combat = database.Settings.Capsuleers.CombatRoutine;
        capacitor = Math.Max(0, capacitor - ship.CapacitorCapacity * (combat.OffensiveCapacitorReservePercent / 100d));
        ShipHealth health = new(ship.ShipId, ship.Health.Defense, ship.Health.At(now));
        var opponents = enemies.ToArray();

        int maximumClearSeconds = database.Settings.Capsuleers.Pve.MaximumClearSeconds;
        var result = CachedAssessment(pilot.PilotId, health, capacitor, weapons, opponents, support, maximumClearSeconds, combat);
        if (!result.Capable && defenseState?.ShipId == ship.ShipId)
        {
            double reload = PendingReload(pilot, profile, ship, defenseState, now);
            if (
                reload <= remainingTicks / (double)TimeSpan.TicksPerSecond
                && RattingRules.CanWaitForReload(health, opponents, reload, capacitor, support, maximumClearSeconds, combat)
            )
            {
                return result with { AwaitingReload = true, Reason = "Waiting for owned ammunition to reload." };
            }
        }
        return result;
    }

    private RattingAssessment CachedAssessment(
        long pilot,
        ShipHealth health,
        double capacitor,
        RattingWeapon[] weapons,
        RattingOpponent[] opponents,
        double support,
        int maximumClearSeconds,
        CapsuleerCombatRoutinePolicy combat
    )
    {
        if (
            _assessments.TryGetValue(pilot, out var cached)
            && cached.Health == health
            && cached.Capacitor == capacitor
            && cached.SupportCapacitor == support
            && cached.MaximumClearSeconds == maximumClearSeconds
            && cached.Combat == combat
            && cached.Weapons.SequenceEqual(weapons)
            && cached.Enemies.SequenceEqual(opponents)
        )
        {
            return cached.Result;
        }
        var result = RattingRules.Assess(health, capacitor, weapons, opponents, support, maximumClearSeconds, combat);
        if (_assessments.Count >= MaximumCachedAssessments)
        {
            var live = LiveWorld.Find(database.Path);
            var cold = _assessments
                .Where(p =>
                    p.Key != pilot
                    && (live is null || live.KnownShipSystem(p.Value.Health.ShipId) is not int system || !live.IsDetailedSystem(system))
                )
                .Select(p => p.Key)
                .Take(1)
                .ToArray();
            if (cold.Length != 0)
            {
                _assessments.Remove(cold[0]);
            }
        }
        _assessments[pilot] = new(health, capacitor, weapons, opponents, support, maximumClearSeconds, combat, result);
        return result;
    }

    private double PendingReload(
        DockedPilot pilot,
        CapsuleerDefenseProfile profile,
        LiveCombatShip ship,
        CapsuleerDefenseState defenseState,
        long now
    )
    {
        // An empty magazine can disappear from the fit. The last paid cycle identifies the source that ran dry.
        var empty = defenseState
            .Cycles.Where(cycle =>
                cycle.Effect == DogmaEffect.ProjectileFired
                && cycle.ChargeTypeId > 0
                && !cycle.Unavailable
                && ship.Turrets.GetValueOrDefault(cycle.ModuleId) is { Definition: { Error: null, AmmoFed: true, Energy: false } } turret
                && turret.Quantity < turret.Definition.Rounds
            )
            .ToArray();
        if (empty.Length == 0 || LiveWorld.Find(database.Path) is not { } live)
        {
            return double.PositiveInfinity;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        return live.Economy.Read(
            world =>
            {
                var cargo = world
                    .Filter<OwnedItem>(item => item.LocationId == pilot.ShipId)
                    .Where(item => item.OwnerId == pilot.PilotId && item.FlagId == (int)InventoryFlag.Cargo)
                    .ToArray();
                double earliest = double.PositiveInfinity;
                foreach (var cycle in empty)
                {
                    var members = ship.Banks.Values.FirstOrDefault(bank => bank.Contains(cycle.ModuleId)) ?? [cycle.ModuleId];
                    var turrets = members.Select(id => ship.Turrets.GetValueOrDefault(id)).OfType<LiveTurret>().ToArray();
                    if (turrets.Length != members.Count)
                    {
                        continue;
                    }
                    double reload = profile
                        .Modules.Where(module => members.Contains(module.Item.Id))
                        .Select(module => module.Attributes.GetValueOrDefault(DogmaAttributeId.ReloadTime) / 1000)
                        .DefaultIfEmpty(double.PositiveInfinity)
                        .Max();
                    if (!double.IsFinite(reload) || reload < 0)
                    {
                        continue;
                    }
                    foreach (var stack in cargo)
                    {
                        int type = stack.TypeId;
                        if (stack.Singleton || catalog.FittingType(type)?.CategoryId != (int)InventoryCategory.Charge)
                        {
                            continue;
                        }
                        double volume = PilotInventoryStore.Volume(catalog, type);
                        int needed = turrets.Sum(turret =>
                            Math.Max(0, turret.Definition.Rounds - (turret.Definition.Weapon.ChargeTypeId == type ? turret.Quantity : 0))
                        );
                        if (
                            stack.Quantity < needed
                            || volume <= 0
                            || !turrets.All(turret =>
                                PilotAmmunitionStore.CompatibleCharge(catalog, turret.Definition.Weapon.TypeId, type)
                                && turret.Definition.Rounds * volume
                                    <= (catalog.RequireItem(turret.Definition.Weapon.TypeId).Capacity ?? 0)
                                        + InventoryDefinitions.ResourceTolerance
                            )
                        )
                        {
                            continue;
                        }
                        try
                        {
                            PilotSkillReader.CheckRequirements(world, catalog, pilot.PilotId, type);
                        }
                        catch (InvalidDataException)
                        {
                            continue;
                        }
                        long ready = Math.Max(cycle.ReadyAt, turrets.Max(turret => turret.ReadyAt));
                        double delay = Math.Max(0, (ready - now) / (double)TimeSpan.TicksPerSecond) + reload;
                        earliest = Math.Min(earliest, Math.Max(1, delay));
                        break;
                    }
                }
                return earliest;
            },
            new(pilots: [pilot.PilotId])
        );
    }
}
