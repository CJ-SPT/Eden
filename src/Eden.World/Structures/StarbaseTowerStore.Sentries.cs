using Eden.Data.World.Alliances;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Structures;
using Eden.World.Alliances;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal sealed partial class StarbaseTowerStore : IStarbaseSentries
{
    private static readonly StarbaseSentrySettings s_disarmed = new();

    StarbaseSentryConfiguration IStarbaseSentries.Read(long pilotId, long shipId, long towerId)
    {
        RequireEnabled();
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world => Configuration(world, ConfigurableTower(world, catalog, pilotId, shipId, towerId))
        );
    }

    public void Configure(long pilotId, long shipId, long towerId, StarbaseSentrySettings settings)
    {
        RequireEnabled();
        settings.Validate();
        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var tower = ConfigurableTower(world, catalog, pilotId, shipId, towerId);
        if (settings.UseAllianceStandings && Alliance(world, tower.CorporationId) is null)
        {
            throw new InvalidDataException("Your corporation must be in an alliance to use alliance standings.");
        }
        if (
            CrimewatchPersistence.Security(catalog, tower.SystemId) >= CrimewatchRules.HighSecurity
            && (settings.StandingBelow.HasValue || settings.SecurityBelow.HasValue)
        )
        {
            throw new InvalidDataException("High-security towers cannot target ships by standing or security thresholds.");
        }
        var entry = world.Set<SavedStarbaseSentrySettings>().Find(tower.Id);
        if ((entry?.Snapshot() ?? s_disarmed) == settings)
        {
            return;
        }
        entry ??= world.Add(new SavedStarbaseSentrySettings { TowerId = tower.Id }).Entity;
        entry.Apply(settings);
        action.Commit();
    }

    private static StarbaseSentryConfiguration Configuration(WorldAction world, SavedStarbaseTower tower)
    {
        var settings = world.Set<SavedStarbaseSentrySettings>().Find(tower.Id)?.Snapshot() ?? s_disarmed;
        return new(
            settings,
            settings.UseAllianceStandings ? Alliance(world, tower.CorporationId) ?? tower.CorporationId : tower.CorporationId
        );
    }

    private static int? Alliance(WorldAction world, int corporation) => world.Set<SavedAllianceMember>().Find(corporation)?.AllianceId;

    void IStarbaseSentries.Advance()
    {
        if (!Enabled || LiveWorld.Find(database.Path) is not { } live)
        {
            return;
        }
        long now = Now;
        var systems = live.Economy.Inspect(world =>
            world
                .Set<SavedStarbaseBattery>()
                .Where(battery => battery.ManualControl == null && battery.NextEffectAt != null && battery.NextEffectAt <= now)
                .Select(battery => battery.SystemId)
                .Distinct()
                .Order()
                .ToArray()
        );
        if (systems.Length == 0)
        {
            return;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var profile = ReadSentryProfile(catalog);
        var presence = live.CombatPresence;
        foreach (int system in systems)
        {
            Dictionary<long, IReadOnlyList<long>> candidates = [];
            using var action = new WorldActionScope(
                database,
                select: snapshot =>
                {
                    if (presence is not null)
                    {
                        foreach (var battery in DueBatteries(snapshot, system, now))
                        {
                            if (SentryTower(snapshot, battery, now) is { } tower && Configuration(snapshot, tower).Settings.Armed)
                            {
                                candidates.Add(battery.Id, presence.NearbyShips(system, Position(battery)));
                            }
                        }
                    }
                    return new(systems: [system], ships: candidates.Values.SelectMany(ships => ships));
                }
            );
            var world = action.World;
            foreach (var battery in DueBatteries(world, system, now))
            {
                if (SentryTower(world, battery, now) is not { } tower)
                {
                    continue;
                }
                long next = battery.NextEffectAt!.Value;
                battery.NextEffectAt = checked(next + (1 + (now - next) / profile.Cycle) * profile.Cycle);
                var stance = Configuration(world, tower);
                if (stance.Settings.Armed && presence is not null && candidates.TryGetValue(battery.Id, out var ships))
                {
                    DrainTarget(world, catalog, presence, tower, battery, stance, profile, ships, now);
                }
            }
            action.Commit();
        }
    }

    private static IEnumerable<SavedStarbaseBattery> DueBatteries(WorldAction world, int system, long now) =>
        world.Filter<SavedStarbaseBattery>(row =>
            row.SystemId == system && row.ManualControl == null && row.NextEffectAt != null && row.NextEffectAt <= now
        );

    private static SavedStarbaseTower? SentryTower(WorldAction world, SavedStarbaseBattery battery, long now) =>
        BatteryOnline(battery, now) && world.Set<SavedStarbaseTower>().Find(battery.TowerId) is { } tower && TowerEnergized(tower, now)
            ? tower
            : null;

    private sealed record StarbaseSentryProfile(long Cycle, double Range, double Drain);

    private static StarbaseSentryProfile ReadSentryProfile(CatalogDbContext catalog)
    {
        var attributes = PilotFittingStore.ReadAttributes(catalog, StarbaseBatteryRules.Type);
        double milliseconds = attributes.GetValueOrDefault(DogmaAttributeId.Duration);
        double range = attributes.GetValueOrDefault(DogmaAttributeId.EnergyNeutralizerRange);
        double drain = attributes.GetValueOrDefault(DogmaAttributeId.EnergyNeutralizerAmount);
        if (
            !double.IsFinite(milliseconds)
            || milliseconds is < 1 or > int.MaxValue
            || !double.IsFinite(range)
            || range is <= 0 or > NpcEncounterDefinitions.VisibilityRange
            || !double.IsFinite(drain)
            || drain <= 0
        )
        {
            throw new InvalidDataException("The installed tower battery has no usable energy-neutralizer profile.");
        }
        return new(TimeSpan.FromMilliseconds(milliseconds).Ticks, range, drain);
    }

    private void DrainTarget(
        WorldAction world,
        CatalogDbContext catalog,
        IPilotCombatPresence presence,
        SavedStarbaseTower tower,
        SavedStarbaseBattery battery,
        StarbaseSentryConfiguration stance,
        StarbaseSentryProfile profile,
        IReadOnlyList<long> ships,
        long now
    )
    {
        var origin = Position(battery);
        int system = battery.SystemId;
        var targets = ships
            .Distinct()
            .Select(id => presence.FindLockable(system, id))
            .OfType<PilotCombatPresence>()
            .Select(ship => (Ship: ship.ShipId, Distance: origin.DistanceTo(ship.Position)))
            .Where(candidate => candidate.Distance <= profile.Range)
            .OrderBy(candidate => candidate.Distance)
            .ThenBy(candidate => candidate.Ship);
        foreach (var target in targets)
        {
            if (
                world.Ships.Find(target.Ship) is not { OwnerId: var owner, Position: { SystemId: var located } }
                || located != system
                || world.Pilots.Find(owner) is not { } pilot
                || pilot.ActiveShipId != target.Ship
                || world.Set<ShipLoss>().Find(target.Ship) is not null
                || presence.IsAreaProtected(system, target.Ship)
                || LiveWorld.StarbaseProtected(world, target.Ship)
                || world.TetherProtected(target.Ship, now)
                || IsTowerAffiliate(world, tower.CorporationId, pilot.CorporationId)
                || !Hostile(world, catalog, tower, pilot, stance, now)
            )
            {
                continue;
            }
            var attributes = PilotFittingStore.ShipAttributes(world, catalog, pilot);
            double charge = ShipResources.Capacitor(world, target.Ship, attributes, now);
            double amount = profile.Drain * Math.Max(0, attributes.GetValueOrDefault(DogmaAttributeId.EnergyWarfareResistance, 1));
            if (charge > 0 && amount > 0)
            {
                ShipResources.SpendCapacitor(world, target.Ship, attributes, Math.Min(charge, amount), now);
                battery.NextEffectAt = checked(now + profile.Cycle);
                world.AfterCommit(() => capacitorEvents.Publish(new(pilot.Id, target.Ship)));
            }
            return;
        }
    }

    private static bool Hostile(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStarbaseTower tower,
        Pilot target,
        StarbaseSentryConfiguration stance,
        long now
    )
    {
        var policy = stance.Settings;
        if (policy.AttackWarTargets && CorporationWarStore.HasActiveWar(world, tower.CorporationId, target.CorporationId, now))
        {
            return true;
        }
        if (policy.AttackStatusDrop && HasLocalSecurityDrop(world, target.Id, tower.SystemId, now))
        {
            return true;
        }
        if (CrimewatchPersistence.Security(catalog, tower.SystemId) >= CrimewatchRules.HighSecurity)
        {
            return false;
        }
        if (policy.SecurityBelow is double security && (world.Set<SavedSecurityStatus>().Find(target.Id)?.Value ?? 0) < security)
        {
            return true;
        }
        if (policy.StandingBelow is not double standing)
        {
            return false;
        }
        double? score = Standing(target.CorporationId);
        if (score is null && Alliance(world, target.CorporationId) is int alliance)
        {
            score = Standing(alliance);
        }
        return (score ?? 0) < standing;

        double? Standing(long contact) =>
            stance.StandingOwnerId == tower.CorporationId
                ? world.Set<SavedCorporationContact>().Find(tower.CorporationId, contact)?.Standing
                : AllianceStore.Standing(world, stance.StandingOwnerId, contact);
    }

    private static bool HasLocalSecurityDrop(WorldAction world, long pilot, int system, long now)
    {
        long earliest = now - CrimewatchRules.WeaponsDuration.Ticks;
        long minute = now / TimeSpan.TicksPerMinute;
        if (world.Set<SavedSecurityTransaction>() is not EconomySet<SavedSecurityTransaction, EconomySavedSecurityTransaction> history)
        {
            return false;
        }
        return history
                .IndexedSnapshots<long>("SecurityDropMinute", new HashSet<long> { minute, minute - 1 })
                .Where(row => row.PilotId == pilot && row.Time > earliest && row.Time <= now)
                .OrderByDescending(row => row.Time)
                .ThenByDescending(row => row.Id)
                .FirstOrDefault()
                ?.SystemId == system;
    }
}
