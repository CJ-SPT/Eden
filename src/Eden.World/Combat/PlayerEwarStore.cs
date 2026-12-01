using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Drones;
using Eden.Data.World.Fittings;
using Eden.Data.World.Inventory;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Thermal;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat.Npcs;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Propulsion;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Eden.World.Thermal;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat;

[Injectable]
internal sealed partial class PlayerEwarStore(WorldDatabase database, INpcEwarRoll rolls, TimeProvider clock) : IPilotElectronicWarfare
{
    public bool IsOnline(long pilotId, long shipId, long moduleId) =>
        LiveReadModels.Find(database.Path)?.EwarModuleOnline(pilotId, shipId, moduleId, ReadOnline)
        ?? ReadOnline(pilotId, shipId, moduleId);

    private bool ReadOnline(long pilotId, long shipId, long moduleId) =>
        WorldActionScope.Inspect(
            database,
            world =>
                world
                    .Set<OwnedItem>()
                    .Any(item =>
                        item.Id == moduleId
                        && item.OwnerId == pilotId
                        && item.LocationId == shipId
                        && item.Singleton
                        && item.Online
                        && InventoryDefinitions.IsMediumSlot(item.FlagId)
                    )
        );

    private sealed record Target(
        TackleTarget Identity,
        SpacePosition Position,
        int TypeId,
        IReadOnlyDictionary<DogmaAttributeId, double> Attributes,
        Pilot? Pilot = null,
        WorldNpc? Npc = null
    );

    public ElectronicWarfareActivation Activate(
        long pilotId,
        long moduleId,
        DogmaEffect effect,
        TackleTarget? target,
        IReadOnlySet<long> lockedTargets,
        long now
    ) => ActivateCycle(pilotId, moduleId, effect, target, lockedTargets, now, false);

    // Native overload activation remains gated on the damage/burnout owner.
    internal ElectronicWarfareActivation ActivateOverloaded(
        long pilotId,
        long moduleId,
        DogmaEffect effect,
        TackleTarget? target,
        IReadOnlySet<long> lockedTargets,
        long now
    ) => ActivateCycle(pilotId, moduleId, effect, target, lockedTargets, now, true);

    private ElectronicWarfareActivation ActivateCycle(
        long pilotId,
        long moduleId,
        DogmaEffect effect,
        TackleTarget? target,
        IReadOnlySet<long> lockedTargets,
        long now,
        bool overloaded
    )
    {
        using WorldActionScope transaction = new(
            database,
            select: world => EwarParticipants(world, pilotId, module: moduleId, target: target)
        );
        var world = transaction.World;
        overloaded |= PilotOverloadStore.Selected(world, database.Path, pilotId, moduleId);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Pilots.Single(p => p.Id == pilotId);
        var item = world.Set<OwnedItem>().Find(moduleId);
        int group = item is null ? 0 : catalog.FittingType(item.TypeId)!.GroupId;
        if (
            pilot.ActiveShip.Position is not { } position
            || item is null
            || item.OwnerId != pilotId
            || item.LocationId != pilot.ActiveShipId
            || !item.Singleton
            || !item.Online
            || !InventoryDefinitions.IsMediumSlot(item.FlagId)
            || !PlayerEwarCatalog.Supported(catalog, item.TypeId, group)
            || FittingCatalog.DefaultEffect(catalog, item.TypeId) != effect
        )
        {
            throw new InvalidDataException("Use an online fitted electronic warfare module on your active ship in space.");
        }
        PilotSkillReader.CheckRequirements(world, catalog, pilotId, item.TypeId);
        NaniteRepairPersistence.RequireAvailable(world, catalog, item.Id, now);
        bool cached = !overloaded && world.CachedFittingSnapshot(pilotId, pilot.ActiveShipId, world.FitRevision(pilotId)) is not null;
        var calculation = cached
            ? null
            : FittingCalculation.Read(world, catalog, pilot, overloadedModules: overloaded ? new HashSet<long> { moduleId } : null);
        var module = PlayerEwarRules.Define(
            item.Id,
            item.TypeId,
            effect,
            PilotFittingStore.ReadModuleAttributes(world, catalog, pilotId, PilotInventoryStore.Read(catalog, item), calculation)
        );
        var ship = PilotFittingStore.ShipAttributes(world, catalog, pilot, calculation: calculation);
        if (PilotHealthStore.Read(world, pilot.ActiveShipId, ShipHealth.DefenseFrom(ship), now).Remaining.Destroyed)
        {
            throw new InvalidDataException("A destroyed ship cannot activate electronic warfare.");
        }
        var cooldown = world.Set<ModuleCooldown>().Find(moduleId);
        if (cooldown is not null && cooldown.ReadyAt > now)
        {
            throw new InvalidDataException("The module is still cycling or reloading.");
        }
        int system = CrimewatchPersistence.System(catalog, pilot.ActiveShip);
        SpacePosition origin = new(position.X, position.Y, position.Z);
        double radius = catalog.FittingType(pilot.ActiveShip.TypeId)!.Radius ?? 0;
        if (target is null || target.Id == pilot.ActiveShipId || !lockedTargets.Contains(target.Id))
        {
            throw new InvalidDataException("Lock a nearby ship or NPC before applying electronic warfare.");
        }
        var victim =
            ReadTarget(world, catalog, target, system, now)
            ?? throw new InvalidDataException("The electronic warfare target is unavailable.");
        if (Distance(victim) > Math.Min(TackleDefinitions.MaximumDistance, ship.GetValueOrDefault(DogmaAttributeId.MaxTargetRange)))
        {
            throw new InvalidDataException("The target is outside targeting range.");
        }
        if (Distance(victim) > module.Optimal && module.Falloff == 0)
        {
            throw new InvalidDataException("The target is outside electronic warfare range.");
        }
        // Legality, resource payment and effect state share one transaction.
        var decision = victim.Pilot is null ? null : CrimewatchPersistence.CheckPlayer(world, catalog, pilot, victim.Pilot, system, now);
        double capacitor = ShipResources.SpendCapacitor(world, pilot.ActiveShipId, ship, module.CapacitorNeed, now);
        long expires = checked(now + (long)Math.Ceiling(module.DurationMilliseconds * TimeSpan.TicksPerMillisecond));
        world.RemoveRange(world.Set<WorldPlayerEwar>().Where(e => e.ModuleId == moduleId));
        world.SaveChanges();
        var applied = PlayerEwarRules.Attempt(module, Distance(victim), victim.Attributes, rolls.Next());
        ElectronicWarfareContact contact = new(pilotId, pilot.ActiveShipId, module, victim.Identity, applied, now, expires);
        Eden.World.Drones.DroneCombatPersistence.Module(world, pilot.ActiveShipId, victim.Identity.Id, victim.Pilot is not null, now);
        world.Add(
            new WorldPlayerEwar
            {
                ModuleId = moduleId,
                TargetId = victim.Identity.Id,
                PilotId = pilotId,
                SourceShipId = pilot.ActiveShipId,
                SystemId = system,
                TargetKind = victim.Identity.Kind,
                ContactJson = JsonSerializer.Serialize(contact),
            }
        );
        if (victim.Pilot is { } player)
        {
            CrimewatchPersistence.Player(world, catalog, pilotId, player.Id, system, decision!, now, expires);
        }
        if (victim.Npc is { } npc)
        {
            CrimewatchPersistence.Npc(world, pilotId, system, expires);
            NpcHostility.Record(world, catalog, npc, pilot.ActiveShipId, now);
        }
        if (world.Set<ActiveFittedModule>().Find(moduleId) is null)
        {
            world.Add(new ActiveFittedModule { ModuleId = moduleId, ShipId = pilot.ActiveShipId });
        }
        cooldown ??= world.Set<ModuleCooldown>().Add(new() { ModuleId = moduleId }).Entity;
        cooldown.Kind = ModuleCooldownKind.Cycle;
        cooldown.ReadyAt = expires;
        var heat = overloaded ? ShipHeatPersistence.BeginPaidCycle(world, catalog, calculation!, moduleId, now, expires) : null;
        world.SaveChanges();
        transaction.Commit();
        if (heat is not null)
        {
            WorldConnections.PublishHeat(world, pilotId, pilot.ActiveShipId, heat);
        }
        return new(module, target, capacitor, [contact]);

        double Distance(Target victim) =>
            Math.Max(0, origin.DistanceTo(victim.Position) - radius - (catalog.FittingType(victim.TypeId)!.Radius ?? 0));
    }

    private static Target? ReadTarget(WorldAction world, CatalogDbContext catalog, TackleTarget target, int system, long now)
    {
        if (target.Kind == TackleTargetKind.Npc)
        {
            var npc = world.Set<WorldNpc>().Find(target.Id);
            return
                npc is null
                || npc.DestroyedAt.HasValue
                || npc.RetiredAt.HasValue
                || npc.SystemId != system
                || npc.Navigation == NpcNavigationState.Warping
                ? null
                : new(target, NpcMotion.Position(npc), npc.TypeId, PilotFittingStore.ReadAttributes(catalog, npc.TypeId), Npc: npc);
        }
        var pilot = world.Pilots.SingleOrDefault(p => p.ActiveShipId == target.Id);
        if (
            pilot?.ActiveShip.Position is not { } position
            || CrimewatchPersistence.System(catalog, pilot.ActiveShip) != system
            || world.Set<ShipLoss>().Any(l => l.ShipId == target.Id)
            || world.Set<SavedLogoff>().Any(l => l.ShipId == target.Id && l.ExpiresAt <= now)
        )
        {
            return null;
        }
        var attributes = PilotFittingStore.ShipAttributes(world, catalog, pilot.Id);
        return PilotHealthStore.Read(world, target.Id, ShipHealth.DefenseFrom(attributes), now).Remaining.Destroyed
            ? null
            : new(target, new(position.X, position.Y, position.Z), pilot.ActiveShip.TypeId, attributes, pilot);
    }

    internal static IReadOnlyList<ElectronicWarfareContact> Active(WorldDbContext world, long targetId)
    {
        var fitted = world
            .Set<WorldPlayerEwar>()
            .Where(e => e.TargetId == targetId)
            .OrderBy(e => e.ModuleId)
            .AsNoTracking()
            .AsEnumerable()
            .Select(e => e.Contact())
            .ToArray();
        long now = LiveWorld.Find(world.WorldPath)?.SimulationTime ?? DateTime.UtcNow.ToFileTimeUtc();
        return world.Set<SavedWebification>().Find(targetId) is { } web && web.ExpiresAt > now
            ? [.. fitted, WebificationPersistence.Contact(web)]
            : fitted;
    }

    public IReadOnlyList<ElectronicWarfareContact> Incoming(long targetId)
    {
        if (LiveReadModels.Find(database.Path) is { } reads)
        {
            return reads.PlayerEwarIncoming(targetId);
        }
        return WorldActionScope.Inspect(database, world => Active(world, targetId));
    }

    public void Sweep(long now)
    {
        if (LiveReadModels.Find(database.Path) is { } reads && !reads.HasPlayerEwar())
        {
            return;
        }
        using WorldActionScope transaction = new(database, select: world => EwarParticipants(world, all: true));
        var world = transaction.World;
        if (!world.Set<WorldPlayerEwar>().Any())
        {
            return;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        foreach (var row in world.Set<WorldPlayerEwar>().ToArray())
        {
            var contact = row.Contact();
            if (contact.Module.Effect == DogmaEffect.FighterTackle)
            {
                Eden.World.Drones.PilotDroneStore.SweepFighterTackle(world, catalog, row, now);
                continue;
            }
            if (AreaWeaponRules.IsProjector(contact.Module.Effect))
            {
                if (contact.ExpiresAt <= now)
                {
                    world.Remove(row);
                }
                continue;
            }
            if (Eden.Gameplay.Structures.StructureWeaponRules.IsElectronicWarfare(contact.Module.Effect))
            {
                if (
                    contact.ExpiresAt <= now
                    || world.TargetLocks?.Contains(contact.SourceShipId, row.TargetId) == false
                    || ReadTarget(world, catalog, contact.Target, row.SystemId, now) is null
                )
                {
                    world.Remove(row);
                }
                continue;
            }
            var source = world.Pilots.SingleOrDefault(p => p.Id == row.PilotId);
            var item = world.Set<OwnedItem>().Find(row.ModuleId);
            // Paid rows belong to the source controller, including at repeat
            // boundaries. A victim advancing first cannot expire a continuous effect.
            bool droneEffect =
                item is not null
                && catalog.FittingType(item.TypeId)?.CategoryId is (int)InventoryCategory.Drone or (int)InventoryCategory.Fighter;
            if (
                droneEffect
                && world.Set<WorldDrone>().Find(row.ModuleId) is { } squadron
                && world.Structure(squadron.ControllerShipId) is not null
            )
            {
                if (
                    !Eden.World.Drones.PilotDroneStore.ActiveStandupEffect(
                        world,
                        row.ModuleId,
                        squadron.ControllerShipId,
                        row.TargetId,
                        row.SystemId,
                        contact.ExpiresAt,
                        now
                    ) || ReadTarget(world, catalog, new(row.TargetId, row.TargetKind), row.SystemId, now) is null
                )
                {
                    Remove(world, row, now);
                }
                continue;
            }
            bool valid =
                source?.ActiveShip.Position is not null
                && source.ActiveShipId == row.SourceShipId
                && CrimewatchPersistence.System(catalog, source.ActiveShip) == row.SystemId
                && (
                    droneEffect
                        ? Eden.World.Drones.PilotDroneStore.ActiveEffect(
                            world,
                            row.ModuleId,
                            row.SourceShipId,
                            row.TargetId,
                            row.SystemId,
                            contact.ExpiresAt,
                            now
                        )
                        : item is { Online: true, Singleton: true }
                            && item.OwnerId == row.PilotId
                            && item.LocationId == row.SourceShipId
                            && InventoryDefinitions.IsMediumSlot(item.FlagId)
                )
                && !world.Set<ShipLoss>().Any(l => l.ShipId == row.SourceShipId)
                && ReadTarget(world, catalog, new(row.TargetId, row.TargetKind), row.SystemId, now) is not null;
            if (!valid)
            {
                Remove(world, row, now);
            }
        }
        world.SaveChanges();
        transaction.Commit();
    }

    public void Stop(long pilotId, long shipId, long moduleId)
    {
        using WorldActionScope transaction = new(database, select: world => EwarParticipants(world, pilotId, shipId, moduleId));
        var world = transaction.World;
        if (
            world.Set<WorldPlayerEwar>().SingleOrDefault(e => e.PilotId == pilotId && e.SourceShipId == shipId && e.ModuleId == moduleId) is
            { } row
        )
        {
            Remove(world, row, Now);
        }
        else if (world.Ships.Any(s => s.Id == shipId && s.OwnerId == pilotId))
        {
            world.RemoveRange(world.Set<ActiveFittedModule>().Where(m => m.ModuleId == moduleId && m.ShipId == shipId));
        }
        world.SaveChanges();
        transaction.Commit();
    }

    public void Cancel(long pilotId, long shipId, bool incoming = false)
    {
        using WorldActionScope transaction = new(database, select: world => EwarParticipants(world, pilotId, shipId, incoming: incoming));
        var world = transaction.World;
        var rows = world
            .Set<WorldPlayerEwar>()
            .Where(e =>
                e.PilotId == pilotId && e.SourceShipId == shipId
                || incoming && e.TargetId == shipId && e.TargetKind == TackleTargetKind.Ship
            )
            .ToArray();
        long now = Now;
        foreach (var row in rows)
        {
            if (!incoming && AreaWeaponRules.IsProjector(row.Contact().Module.Effect))
            {
                continue;
            }
            Remove(world, row, now);
        }
        world.SaveChanges();
        transaction.Commit();
    }

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    private static void Remove(WorldAction world, WorldPlayerEwar row, long now)
    {
        var contact = row.Contact();
        ShipHeatPersistence.CancelSource(
            world,
            row.PilotId,
            row.SourceShipId,
            new HeatCycleKey(row.ModuleId, contact.StartedAt, contact.ExpiresAt),
            now
        );
        if (world.Set<ActiveFittedModule>().SingleOrDefault(a => a.ModuleId == row.ModuleId && a.ShipId == row.SourceShipId) is { } active)
        {
            world.Remove(active);
        }
        world.Remove(row);
    }

    internal static IReadOnlyDictionary<DogmaAttributeId, double> NpcAttributes(
        WorldDbContext world,
        long npcId,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes,
        double missileRange = 0
    ) => PlayerEwarRules.NpcAttributes(attributes, Active(world, npcId), missileRange);
}
