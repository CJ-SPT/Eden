using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;

namespace Eden.World.Structures;

internal sealed partial class StarbaseTowerStore : IStarbaseManualControl
{
    // Build 3662168 dogma attributes for controllable POS modules and the parent control tower.
    private const int StarbaseDefenseManagement = 3373;
    private const DogmaAttributeId ControlEnabled = (DogmaAttributeId)1167;
    private const DogmaAttributeId ControlDistance = (DogmaAttributeId)1214;
    private const long MaximumNativeRepeats = 9_999_999;
    private const long MaximumLockTime = 180 * TimeSpan.TicksPerSecond;

    StarbaseManualAdmission IStarbaseManualControl.Acquire(StarbaseControlToken token)
    {
        RequireEnabled();
        AdvanceFuel();
        using var action = new WorldActionScope(database, new(systems: [token.SystemId], ships: [token.ShipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        var battery = world.Set<SavedStarbaseBattery>().Find(token.BatteryId);
        if (battery is null || ManualPilot(world, catalog, Presence, battery, token, now) is not { } operatorShip)
        {
            throw new InvalidDataException("Control requires an online battery, the defense role and a trained pilot within tower range.");
        }
        var attributes = PilotFittingStore.ReadAttributes(catalog, battery.TypeId);
        if (attributes.GetValueOrDefault(ControlEnabled) <= 0)
        {
            throw new InvalidDataException("This starbase structure cannot be manually operated.");
        }
        if (battery.ManualControl is { } previous && previous.Token != token)
        {
            throw new InvalidDataException("Another pilot session controls this battery.");
        }
        long pilotId = token.PilotId;
        int limit = PilotSkillReader.OperationalLevel(world, catalog, pilotId, StarbaseDefenseManagement);
        if (battery.ManualControl is null && world.Filter<SavedStarbaseBattery>(row => row.ControllerId == pilotId).Count() >= limit)
        {
            throw new InvalidDataException("Starbase Defense Management limits simultaneous battery control.");
        }
        var state = battery.ManualControl ??= new(token, operatorShip.ConnectionId);
        var item = new InventoryItem(
            battery.Id,
            battery.TypeId,
            battery.CorporationId,
            battery.SystemId,
            (int)InventoryFlag.None,
            1,
            StarbaseBatteryRules.Group,
            (int)InventoryCategory.Starbase,
            catalog.Read(CatalogData.Client.Types, (long)battery.TypeId)?.Volume ?? 0,
            true,
            true
        );
        action.Commit();
        return new(state, item, attributes, now);
    }

    StarbaseManualState IStarbaseManualControl.AddTarget(StarbaseControlToken token, long targetId)
    {
        AdvanceFuel();
        using var action = new WorldActionScope(database, new(systems: [token.SystemId], ships: [token.ShipId, targetId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        var (battery, state) = RequireManual(world, catalog, token, now);
        if (state.Target?.TargetId == targetId)
        {
            return state;
        }
        if (state.Target is not null)
        {
            throw new InvalidDataException("This battery can lock only one ship at a time.");
        }
        if (ManualTarget(world, catalog, Presence, battery, token, targetId, now) is not { } victim)
        {
            throw new InvalidDataException("Choose a lockable pilot ship in the battery's targeting range.");
        }
        var limits = ManualTargeting(catalog, battery.TypeId);
        var target = PilotFittingStore.ShipAttributes(world, catalog, victim);
        double signature = target.GetValueOrDefault(DogmaAttributeId.SignatureRadius);
        if (signature <= 0)
        {
            signature = Math.Max(1, catalog.RequireItem(victim.ActiveShip.TypeId).Radius ?? 1);
        }
        long deadline = Math.Min(StructureTargetingRules.ReadyAt(limits, signature, now), checked(now + MaximumLockTime));
        state = state with { Target = new(targetId, now, deadline, false) };
        SetManualState(world, battery, state);
        action.Commit();
        return state;
    }

    StarbaseManualState IStarbaseManualControl.RemoveTarget(StarbaseControlToken token, long targetId)
    {
        using var action = new WorldActionScope(database, new(systems: [token.SystemId]));
        var world = action.World;
        var battery = world.Set<SavedStarbaseBattery>().Find(token.BatteryId);
        var state = ManualLease(battery, token) ?? throw new InvalidDataException("Only the battery controller can remove its targets.");
        if (state.Target?.TargetId == targetId)
        {
            state = state with { Target = null, Cycle = null };
            SetManualState(world, battery!, state);
            action.Commit();
        }
        return state;
    }

    StarbaseManualState IStarbaseManualControl.Activate(StarbaseControlToken token, long targetId, long repeats)
    {
        if (repeats is < 0 or > MaximumNativeRepeats)
        {
            throw new InvalidDataException("Choose a supported battery repeat count.");
        }
        AdvanceFuel();
        using var action = new WorldActionScope(database, new(systems: [token.SystemId], ships: [token.ShipId, targetId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        var (battery, state) = RequireManual(world, catalog, token, now);
        if (state.Target?.TargetId != targetId || state.Target.ReadyAt > now)
        {
            throw new InvalidDataException("Complete a target lock from this battery before activating it.");
        }
        if (state.Cycle is not null || battery.NextEffectAt > now)
        {
            throw new InvalidDataException("The battery is still cycling.");
        }
        var cycle = PayManualCycle(world, catalog, battery, token, targetId, repeats, now);
        state = state with { Target = state.Target with { Locked = true }, Cycle = cycle };
        SetManualState(world, battery, state);
        action.Commit();
        return state;
    }

    StarbaseManualState IStarbaseManualControl.Deactivate(StarbaseControlToken token)
    {
        using var action = new WorldActionScope(database, new(systems: [token.SystemId]));
        var battery = action.World.Set<SavedStarbaseBattery>().Find(token.BatteryId);
        var state = ManualLease(battery, token) ?? throw new InvalidDataException("Only the battery controller can stop its effect.");
        if (state.Cycle is not null)
        {
            battery!.ManualControl = state = state with { Cycle = null };
            action.Commit();
        }
        return state;
    }

    StarbaseManualState? IStarbaseManualControl.Advance(StarbaseControlToken token)
    {
        if (!Enabled)
        {
            return null;
        }
        AdvanceFuel();
        using var action = new WorldActionScope(
            database,
            select: world =>
            {
                var battery = world.Set<SavedStarbaseBattery>().Find(token.BatteryId);
                long? target = ManualLease(battery, token)?.Target?.TargetId;
                return new(systems: [token.SystemId], ships: target is long id ? [token.ShipId, id] : [token.ShipId]);
            }
        );
        var world = action.World;
        var resident = world.Set<SavedStarbaseBattery>().Find(token.BatteryId);
        if (ManualLease(resident, token) is not { } previous || resident is null)
        {
            return null;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        bool retainsControl = false;
        try
        {
            retainsControl = ManualPilot(world, catalog, Presence, resident, token, now)?.ConnectionId == previous.ConnectionId;
        }
        catch (InvalidDataException)
        {
            // Lost flight or corporate authority ends this session's control.
        }
        var current = retainsControl ? AdvanceTarget(world, catalog, resident, previous, now) : null;
        if (current != previous)
        {
            SetManualState(world, resident, current);
            action.Commit();
        }
        return current;
    }

    bool IStarbaseManualControl.Release(StarbaseControlToken token)
    {
        if (!Enabled)
        {
            return true;
        }
        using var action = new WorldActionScope(database, new(systems: [token.SystemId]));
        var battery = action.World.Set<SavedStarbaseBattery>().Find(token.BatteryId);
        if (battery?.ManualControl is not { } current)
        {
            return true;
        }
        if (current.Token != token)
        {
            return false;
        }
        SetManualState(action.World, battery, null);
        action.Commit();
        return true;
    }

    private IPilotCombatPresence? Presence => LiveWorld.Find(database.Path)?.CombatPresence;

    private static void SetManualState(WorldAction world, SavedStarbaseBattery battery, StarbaseManualState? state)
    {
        var before = battery.ManualControl?.Target;
        var after = state?.Target;
        battery.ManualControl = state;
        if (before == after || world.TargetLocks is not { } locks)
        {
            return;
        }
        world.AfterCommit(() =>
        {
            if (before is not null && before.TargetId != after?.TargetId)
            {
                locks.Remove(battery.Id, before.TargetId);
            }
            if (after is { Locked: true })
            {
                locks.Add(battery.Id, after.TargetId);
            }
            else if (after is not null)
            {
                locks.Pending(battery.Id, after.TargetId);
            }
        });
    }

    private (SavedStarbaseBattery Battery, StarbaseManualState State) RequireManual(
        WorldAction world,
        CatalogDbContext catalog,
        StarbaseControlToken token,
        long now
    )
    {
        var battery = world.Set<SavedStarbaseBattery>().Find(token.BatteryId);
        if (
            battery is null
            || ManualLease(battery, token) is not { } state
            || ManualPilot(world, catalog, Presence, battery, token, now)?.ConnectionId != state.ConnectionId
        )
        {
            throw new InvalidDataException("Assume control of this battery before operating it.");
        }
        return (battery, state);
    }

    private static StarbaseManualState? ManualLease(SavedStarbaseBattery? battery, StarbaseControlToken token) =>
        battery?.ManualControl is { } state && state.Token == token ? state : null;

    private static PilotCombatPresence? ManualPilot(
        WorldAction world,
        CatalogDbContext catalog,
        IPilotCombatPresence? presence,
        SavedStarbaseBattery battery,
        StarbaseControlToken token,
        long now
    )
    {
        if (
            battery.SystemId != token.SystemId
            || SentryTower(world, battery, now) is not { } tower
            || tower.SystemId != token.SystemId
            || battery.CorporationId != tower.CorporationId
            || world.Set<SavedCorporation>().Find(tower.CorporationId) is not { ClosedAt: null } corporation
            || presence?.FindOnline(token.SystemId, token.ShipId) is not { } ship
        )
        {
            return null;
        }
        var source = Active(world, catalog, token.PilotId, token.ShipId);
        if (
            source.System != token.SystemId
            || source.Pilot.CorporationId != corporation.Id
            || !CorporationRoleStore.Has(world, source.Pilot.Id, corporation, CorporationRole.InfrastructureTacticalOfficer)
            || PilotSkillReader.OperationalLevel(world, catalog, token.PilotId, StarbaseDefenseManagement) < 1
        )
        {
            return null;
        }
        double range = PilotFittingStore.ReadAttributes(catalog, tower.TypeId).GetValueOrDefault(ControlDistance);
        double distance = Position(tower).DistanceTo(ship.Position) - source.ShipRadius - (catalog.RequireItem(tower.TypeId).Radius ?? 0);
        return range > 0 && distance <= range ? ship : null;
    }

    private static StructureTargetingLimits ManualTargeting(CatalogDbContext catalog, int typeId)
    {
        var attributes = PilotFittingStore.ReadAttributes(catalog, typeId);
        double range = attributes.GetValueOrDefault(DogmaAttributeId.MaxTargetRange);
        double scan = attributes.GetValueOrDefault(DogmaAttributeId.ScanResolution);
        if (range <= 0 || scan <= 0 || attributes.GetValueOrDefault(DogmaAttributeId.MaxLockedTargets) != 1)
        {
            throw new InvalidDataException("The mounted battery has no usable targeting data.");
        }
        return new(range, scan, 1);
    }

    private static Pilot? ManualTarget(
        WorldAction world,
        CatalogDbContext catalog,
        IPilotCombatPresence? presence,
        SavedStarbaseBattery battery,
        StarbaseControlToken token,
        long targetId,
        long now
    )
    {
        if (
            targetId == token.ShipId
            || presence?.FindLockable(token.SystemId, targetId) is not { } target
            || world.Ships.Find(targetId) is not { Position.SystemId: var system, OwnerId: var pilotId } ship
            || system != token.SystemId
            || world.Pilots.Find(pilotId) is not { } pilot
            || pilot.ActiveShipId != targetId
            || world.Set<ShipLoss>().Find(targetId) is not null
            || presence.IsAreaProtected(token.SystemId, targetId)
            || LiveWorld.StarbaseProtected(world, targetId)
            || world.TetherProtected(targetId, now)
        )
        {
            return null;
        }
        return StructureTargetingRules.InRange(
            ManualTargeting(catalog, battery.TypeId),
            Position(battery),
            catalog.RequireItem(battery.TypeId).Radius ?? 0,
            target.Position,
            catalog.RequireItem(ship.TypeId).Radius ?? 0
        )
            ? pilot
            : null;
    }

    private StarbaseManualState AdvanceTarget(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStarbaseBattery battery,
        StarbaseManualState state,
        long now
    )
    {
        if (state.Target is not { } target)
        {
            return state;
        }
        if (ManualTarget(world, catalog, Presence, battery, state.Token, target.TargetId, now) is null)
        {
            return state with { Target = null, Cycle = null };
        }
        if (!target.Locked && target.ReadyAt <= now)
        {
            state = state with { Target = target with { Locked = true } };
        }
        if (state.Cycle is { } cycle && cycle.EndsAt <= now)
        {
            var next =
                cycle.RemainingRepeats > 0
                    ? PayManualCycle(
                        world,
                        catalog,
                        battery,
                        state.Token,
                        target.TargetId,
                        cycle.RemainingRepeats - 1,
                        now,
                        stopOnDenial: true
                    )
                    : null;
            state = state with { Cycle = next };
        }
        return state;
    }

    private StarbaseManualCycle? PayManualCycle(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStarbaseBattery battery,
        StarbaseControlToken token,
        long targetId,
        long repeats,
        long now,
        bool stopOnDenial = false
    )
    {
        var presence = Presence;
        var victim = ManualTarget(world, catalog, presence, battery, token, targetId, now);
        var profile = ReadSentryProfile(catalog);
        var source = world.Pilots.Find(token.PilotId)!;
        IReadOnlyDictionary<DogmaAttributeId, double> attributes;
        AggressionDecision aggression;
        try
        {
            if (
                victim is null
                || presence?.FindLockable(token.SystemId, targetId) is not { } target
                || Position(battery).DistanceTo(target.Position) > profile.Range
            )
            {
                throw new InvalidDataException("The target is outside the battery's operating range.");
            }
            attributes = PilotFittingStore.ShipAttributes(world, catalog, victim);
            if (attributes.GetValueOrDefault(DogmaAttributeId.DisallowOffensiveModifiers) != 0)
            {
                throw new InvalidDataException("This target cannot receive hostile capacitor effects.");
            }
            aggression = CrimewatchPersistence.CheckPlayer(world, catalog, source, victim, token.SystemId, now);
        }
        catch (InvalidDataException) when (stopOnDenial)
        {
            return null;
        }
        long endsAt = checked(now + profile.Cycle);
        double available = ShipResources.Capacitor(world, targetId, attributes, now);
        double amount = profile.Drain * Math.Max(0, attributes.GetValueOrDefault(DogmaAttributeId.EnergyWarfareResistance, 1));
        CrimewatchPersistence.Player(world, catalog, source.Id, victim.Id, token.SystemId, aggression, now, endsAt);
        if (available > 0 && amount > 0)
        {
            ShipResources.SpendCapacitor(world, targetId, attributes, Math.Min(available, amount), now);
            world.AfterCommit(() => capacitorEvents.Publish(new(victim.Id, targetId)));
        }
        battery.NextEffectAt = endsAt;
        return new(targetId, now, endsAt, repeats);
    }
}
