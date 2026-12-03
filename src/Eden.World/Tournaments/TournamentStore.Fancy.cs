using System.Collections.Concurrent;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Drones;
using Eden.Data.World.Inventory;
using Eden.Data.World.Propulsion;
using Eden.Data.World.Tournaments;
using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Tournaments;
using Eden.World.Ammunition;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Combat.Weapons;
using Eden.World.Drones;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;

namespace Eden.World.Tournaments;

internal sealed partial class TournamentStore
{
    private const long FancyPeriod = TimeSpan.TicksPerSecond;
    private const double MinimumDamageFraction = 0.01;

    private sealed record FancySample(TournamentFancyDetails Details, long ExpiresAt);

    private readonly ConcurrentDictionary<int, FancySample> _fancy = new();

    public TournamentFancyDetails FancyDetails(int systemId, long matchId)
    {
        var arena = RequireArena(systemId);
        long now = Now;
        if (Cached() is { } warm)
        {
            return warm;
        }
        var view = Read(systemId, matchId) ?? throw new InvalidDataException("Choose a match in the bound arena.");
        if (view.State.Phase is not (TournamentPhase.Countdown or TournamentPhase.InProgress))
        {
            return new(view, null, null);
        }
        var live = Resident();
        var entrants = view.State.RedEntered.Concat(view.State.BlueEntered).ToArray();
        return live.Economy.Read(
            world =>
            {
                if (Cached() is { } cached)
                {
                    return cached;
                }
                var row = Find(world, systemId, matchId) ?? throw new InvalidDataException("Choose a match in the bound arena.");
                now = Now;
                Advance(world, live, arena, row, now);
                var current = Snapshot(world, arena, row);
                if (current.State.Phase is not (TournamentPhase.Countdown or TournamentPhase.InProgress))
                {
                    return new(current, null, null);
                }
                using CatalogDbContext catalog = new(database.CatalogPath);
                var red = OnGrid(world, current.State.RedEntered, arena);
                var blue = OnGrid(world, current.State.BlueEntered, arena);
                var details = new TournamentFancyDetails(
                    current,
                    Fleet(world, catalog, current, TournamentSide.Red, red, blue, now),
                    Fleet(world, catalog, current, TournamentSide.Blue, blue, red, now)
                );
                var sample = new FancySample(details, Math.Min(Deadline(current.State), now + FancyPeriod));
                world.AfterCommit(() => _fancy[systemId] = sample);
                return details;
            },
            new(systems: [systemId], pilots: entrants.Select(pilot => pilot.Id), ships: entrants.Select(pilot => pilot.ShipId))
        );

        TournamentFancyDetails? Cached() =>
            _fancy.TryGetValue(systemId, out var sample) && sample.Details.Match.Id == matchId && now < sample.ExpiresAt
                ? sample.Details
                : null;
    }

    private void PublishFancyChanges(WorldAction world, Arena arena, SavedTournamentMatch row, bool invalidate = true)
    {
        int system = row.SystemId;
        long match = row.Id;
        var state = row.State;
        world.AfterCommit(() =>
        {
            if (invalidate && _fancy.TryGetValue(system, out var sample) && sample.Details.Match.Id == match)
            {
                _fancy.TryRemove(new KeyValuePair<int, FancySample>(system, sample));
            }
            if (state.Phase == TournamentPhase.InProgress)
            {
                telemetry.Open(system, match, state, arena.Center, arena.Settings.RadiusMeters);
            }
            else
            {
                telemetry.Close(system, match);
            }
        });
    }

    private Dictionary<long, Pilot> OnGrid(WorldAction world, IEnumerable<TournamentPilot> entrants, Arena arena)
    {
        Dictionary<long, Pilot> pilots = [];
        foreach (var entrant in entrants)
        {
            if (
                world.Pilots.Find(entrant.Id) is { } pilot
                && pilot.ActiveShipId == entrant.ShipId
                && presence.TournamentPosition(arena.Settings.SystemId, entrant.ShipId) is { } position
                && position.DistanceTo(arena.Center) <= arena.Settings.RadiusMeters
                && world.Set<ShipLoss>().Find(entrant.ShipId) is null
            )
            {
                pilots.Add(entrant.ShipId, pilot);
            }
        }
        return pilots;
    }

    private TournamentFleetTelemetry Fleet(
        WorldAction world,
        CatalogDbContext catalog,
        TournamentMatch match,
        TournamentSide side,
        Dictionary<long, Pilot> own,
        Dictionary<long, Pilot> opponent,
        long now
    )
    {
        double ehp = 0;
        double dps = 0;
        int control = 0;
        foreach (var pilot in own.Values)
        {
            long ship = pilot.ActiveShipId;
            var defense = ShipHealth.DefenseFrom(PilotFittingStore.ShipAttributes(world, catalog, pilot, incursionTime: now));
            var health = PilotHealthStore.Read(world, ship, defense, now);
            if (!health.Remaining.Destroyed)
            {
                ehp +=
                    EffectiveHp(health.Remaining.Shield, defense.ShieldResonance)
                    + EffectiveHp(health.Remaining.Armor, defense.ArmorResonance)
                    + EffectiveHp(health.Remaining.Structure, defense.StructureResonance);
                var capacity = FittedCapacity(world, catalog, pilot, match.SystemId);
                dps += capacity.Damage;
                control += capacity.Control;
            }
        }

        long[] victims = opponent.Keys.ToArray();
        HashSet<(long Source, long Module)> active = [];
        if (victims.Length != 0 && own.Count != 0)
        {
            foreach (var record in world.Filter<WorldPlayerEwar>(row => Enumerable.Contains(victims, row.TargetId)))
            {
                if (
                    record.SystemId == match.SystemId
                    && own.ContainsKey(record.SourceShipId)
                    && record.TargetKind == TackleTargetKind.Ship
                    && record.Contact() is { Applied: not null } effect
                    && effect.StartedAt <= now
                    && effect.ExpiresAt > now
                )
                {
                    active.Add((record.SourceShipId, record.ModuleId));
                }
            }
            foreach (
                var record in world.Filter<WorldTackle>(row =>
                    Enumerable.Contains(victims, row.TargetId) && row.StartedAt <= now && row.ExpiresAt > now
                )
            )
            {
                if (
                    record.SystemId == match.SystemId
                    && record.SourceShipId is long source
                    && own.ContainsKey(source)
                    && record.TargetKind == TackleTargetKind.Ship
                )
                {
                    active.Add((source, record.ModuleId));
                }
            }
        }
        var (damage, repair) = telemetry.Rates(match.SystemId, match.Id, side, now);
        return new(ehp, repair, Math.Max(dps, damage), damage, Math.Max(control, active.Count), active.Count);
    }

    private static (double Damage, int Control) FittedCapacity(WorldAction world, CatalogDbContext catalog, Pilot pilot, int system)
    {
        long ship = pilot.ActiveShipId;
        var cached = world.CachedFittingSnapshot(pilot.Id, ship, world.FitRevision(pilot.Id));
        FittingCalculation? calculation = null;
        double damage = 0;
        int control = 0;
        foreach (var module in world.FittedItems(pilot.Id, ship).Where(item => item.Online && item.Singleton))
        {
            var type = catalog.RequireItem(module.TypeId);
            var effect = FittingCatalog.DefaultEffect(catalog, module.TypeId);
            if (effect is DogmaEffect ewar && (PlayerEwarRules.Kind(ewar) is not null || TackleDefinitions.Targeted(ewar)))
            {
                control++;
            }
            if (!InventoryDefinitions.IsHighSlot(module.FlagId))
            {
                continue;
            }
            var baseAttributes = PilotFittingStore.ReadAttributes(catalog, module.TypeId);
            var loaded = PilotAmmunitionStore.Contents(world, module.Id);
            if (
                module.TypeId == (int)CombatWeaponType.CivilianGatlingRailgun
                || CombatDefinitions.IsSupportedAmmoTurret(type.GroupId, baseAttributes)
            )
            {
                var attributes = PilotCombatStore.ModuleAttributes(world, catalog, pilot.Id, PilotInventoryStore.Read(catalog, module));
                if (
                    loaded is { Quantity: > 0 } charge
                    && catalog.FittingType(charge.TypeId) is { } chargeType
                    && TurretChargeCatalog.Supported(catalog, chargeType.Id, chargeType.GroupId)
                )
                {
                    var payload = PilotFittingStore.ReadAttributes(catalog, chargeType.Id);
                    if (AmmunitionDefinitions.CompatibleTurretCharge(attributes, chargeType.GroupId, payload))
                    {
                        damage += PerSecond(Volley(payload) * attributes.GetValueOrDefault(DogmaAttributeId.DamageMultiplier), attributes);
                    }
                }
                else if (module.TypeId == (int)CombatWeaponType.CivilianGatlingRailgun)
                {
                    damage += PerSecond(Volley(attributes) * attributes.GetValueOrDefault(DogmaAttributeId.DamageMultiplier), attributes);
                }
            }
            else if (
                MissileDefinitions.SupportedLauncher(type.GroupId, baseAttributes)
                && loaded is { Quantity: > 0 } missile
                && catalog.FittingType(missile.TypeId) is { } missileType
                && MissileChargeCatalog.Supported(catalog, missileType.Id, missileType.GroupId)
            )
            {
                IReadOnlyDictionary<DogmaAttributeId, double> attributes;
                IReadOnlyDictionary<DogmaAttributeId, double> charge;
                double modifier;
                if (
                    cached is { Missiles: { } launchers }
                    && cached.Modules.TryGetValue(module.Id, out var launcherFit)
                    && launchers.Charges.TryGetValue(missile.Id, out var loadFit)
                )
                {
                    attributes = launcherFit;
                    charge = loadFit;
                    modifier = launchers.DamageMultiplier;
                }
                else
                {
                    calculation ??= FittingCalculation.Read(world, catalog, pilot);
                    attributes = calculation.Graph.Attributes(module.Id);
                    charge = calculation.Graph.Attributes(missile.Id);
                    modifier = calculation.Graph.Read(pilot.Id, DogmaAttributeId.MissileDamageMultiplier);
                }
                if (
                    missile.Quantity >= attributes.GetValueOrDefault(DogmaAttributeId.ChargeRate)
                    && MissileDefinitions.CompatibleCharge(attributes, missileType.GroupId, charge)
                )
                {
                    damage += PerSecond(Volley(charge) * modifier, attributes);
                }
            }
        }
        foreach (
            var drone in world.Filter<WorldDrone>(row => row.ControllerShipId == ship && row.PilotId == pilot.Id && row.SystemId == system)
        )
        {
            if (world.Set<OwnedItem>().Find(drone.ItemId) is { } item)
            {
                var profile = DroneCatalog.Skilled(world, catalog, pilot.Id, item, ship);
                damage += SafeRate(profile.Damage.Total, profile.CycleMilliseconds);
            }
        }
        return (damage, control);
    }

    private static double EffectiveHp(double hitPoints, DamageVector resonance) =>
        hitPoints / Math.Max(MinimumDamageFraction, resonance.Total / 4);

    private static double Volley(IReadOnlyDictionary<DogmaAttributeId, double> attributes) =>
        attributes.GetValueOrDefault(DogmaAttributeId.EmDamage)
        + attributes.GetValueOrDefault(DogmaAttributeId.ExplosiveDamage)
        + attributes.GetValueOrDefault(DogmaAttributeId.KineticDamage)
        + attributes.GetValueOrDefault(DogmaAttributeId.ThermalDamage);

    private static double PerSecond(double damage, IReadOnlyDictionary<DogmaAttributeId, double> attributes) =>
        SafeRate(damage, attributes.GetValueOrDefault(DogmaAttributeId.WeaponCycleTime));

    private static double SafeRate(double damage, double milliseconds) =>
        double.IsFinite(damage) && damage > 0 && double.IsFinite(milliseconds) && milliseconds > 0 ? damage * 1_000 / milliseconds : 0;
}
