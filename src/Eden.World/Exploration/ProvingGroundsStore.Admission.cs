using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Runtime.Economy;

namespace Eden.World.Exploration;

internal sealed partial class ProvingGroundsStore
{
    private const double FleetRange = 10_000;
    private const int ClearanceTypeList = 50;

    private long[] Group(long owner, int size)
    {
        if (size == 1)
        {
            return [owner];
        }
        if (fleets.Identity(owner) is null)
        {
            throw new ProvingRejection(ProvingError.FleetRequired);
        }
        var members = fleets.Fleetmates(owner).Select(pilot => pilot.Id).Append(owner).Distinct().Order().ToArray();
        if (members.Length != size)
        {
            throw new ProvingRejection(members.Length < size ? ProvingError.TooFew : ProvingError.TooMany, size);
        }
        return members;
    }

    private Member[] Validate(WorldAction world, CatalogDbContext catalog, QueueEntry entry, long now)
    {
        var format = entry.Event.Format;
        if (!entry.Event.IsOpen(now))
        {
            throw new ProvingRejection(ProvingError.Closed);
        }
        if (!Group(entry.PilotId, format.TeamSize).SequenceEqual(entry.Members))
        {
            throw new ProvingRejection(ProvingError.FleetChanged);
        }
        if (AbyssalRules.IsSystem(entry.Origin))
        {
            throw new ProvingRejection(ProvingError.InAbyss, entry.PilotId);
        }
        if (world.Set<OwnedItem>().Find(entry.ItemId) is not { } filament)
        {
            throw new ProvingRejection(ProvingError.MissingFilament);
        }
        if (filament.OwnerId != entry.PilotId)
        {
            throw new ProvingRejection(ProvingError.WrongOwner, entry.PilotId);
        }
        if (filament.TypeId != format.FilamentType || filament.Singleton || filament.Quantity <= 0)
        {
            throw new ProvingRejection(ProvingError.WrongFilament, entry.PilotId);
        }
        if (filament.LocationId != entry.ShipId || filament.FlagId != (int)InventoryFlag.Cargo)
        {
            throw new ProvingRejection(ProvingError.WrongFilament, entry.PilotId);
        }

        var owner = world.Pilots.Find(entry.PilotId);
        if (owner?.ActiveShipId != entry.ShipId || owner.ActiveShip.Position is not { } position)
        {
            throw new ProvingRejection(ProvingError.Docked, entry.PilotId);
        }
        var anchor = new SpacePosition(position.X, position.Y, position.Z);
        RequireClearance(world, catalog, entry, anchor);
        var hulls = CatalogTypeLists.Read(catalog, format.HullList);
        InventoryTypeList? banned = format.BannedList is long bannedId ? CatalogTypeLists.Read(catalog, bannedId) : null;
        InventoryTypeList? limited = format.LimitedList is long limitedId ? CatalogTypeLists.Read(catalog, limitedId) : null;
        List<Member> result = [];
        List<(int Id, int Group)> composition = [];
        foreach (long id in entry.Members)
        {
            var pilot = world.Pilots.Find(id);
            if (pilot?.ActiveShip.Position is null || CrimewatchPersistence.System(catalog, pilot.ActiveShip) != entry.Origin)
            {
                throw new ProvingRejection(ProvingError.FleetRange, id, (long)FleetRange);
            }
            int system = entry.Origin;
            if (travel.Blocker(system, pilot.ActiveShipId, requireOnline: true) is { } blocked)
            {
                throw new ProvingRejection((ProvingError)(int)blocked, id);
            }
            if (presence.FindOnline(system, pilot.ActiveShipId) is not { } current)
            {
                throw new ProvingRejection(ProvingError.SessionChange, id);
            }
            if (current.Position.DistanceTo(anchor) > FleetRange)
            {
                throw new ProvingRejection(ProvingError.FleetRange, id, (long)FleetRange);
            }
            if (
                world.Set<SavedAbyssalParticipant>().Find(id) is { Finished: false } admission
                && world.Set<SavedAbyssalRun>().Find(admission.RunId) is { } abyss
                && abyss.OwnerPilotId == id
                && abyss.Status < (int)AbyssalStatus.Completed
                && abyss.ExpiresAt > now
            )
            {
                throw new ProvingRejection(ProvingError.Dungeon, id);
            }
            if (pilot.SafetyLevel == ShipSafetyLevel.Full)
            {
                throw new ProvingRejection(ProvingError.Safety, id);
            }
            var timers = world.Set<SavedCrimewatch>().Find(id)?.Timers() ?? CrimewatchTimers.Empty;
            if (timers.Pvp.Running(now))
            {
                throw new ProvingRejection(ProvingError.PvpTimer, id);
            }
            CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.Jump, now, system);
            world.RequireUncloaked(pilot.ActiveShipId);
            var hull = catalog.RequireItem(pilot.ActiveShip.TypeId);
            if (!hulls.Contains(hull.Id, hull.GroupId, hull.CategoryId))
            {
                throw new ProvingRejection(ProvingError.Hull, id);
            }
            composition.Add((hull.Id, hull.GroupId));
            RequireEquipment(world, catalog, pilot, format, banned, limited);
            result.Add(new(id, pilot.ActiveShipId, 0, system, current.Position.X, current.Position.Y, current.Position.Z));
        }
        if (
            format.IdenticalHullLimit > 0
            && composition.GroupBy(hull => hull.Id).FirstOrDefault(group => group.Count() > format.IdenticalHullLimit) is { } tooManyOfType
        )
        {
            throw new ProvingRejection(ProvingError.HullLimit, format.IdenticalHullLimit, tooManyOfType.Key);
        }
        if (
            format.HullGroupLimit > 0
            && composition.GroupBy(hull => hull.Group).FirstOrDefault(group => group.Count() > format.HullGroupLimit) is { } tooManyOfGroup
        )
        {
            throw new ProvingRejection(ProvingError.GroupLimit, format.HullGroupLimit, tooManyOfGroup.Key);
        }
        return result.ToArray();
    }

    private static void RequireEquipment(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        ProvingFormat format,
        InventoryTypeList? banned,
        InventoryTypeList? limited
    )
    {
        var items = world.Filter<OwnedItem>(item => item.LocationId == pilot.ActiveShipId).ToArray();
        if (items.Any(item => item.FlagId == (int)InventoryFlag.FrigateEscapeBay))
        {
            throw new ProvingRejection(ProvingError.EscapeBay, pilot.Id);
        }
        int limitedCount = 0;
        var fitted = items.Where(item => InventoryDefinitions.IsFittedSlot(item.FlagId)).Select(item => item.TypeId);
        foreach (int id in fitted.Concat(PilotImplantStore.ActiveImplants(world, pilot.Id).Select(item => item.TypeId)))
        {
            var type = catalog.RequireItem(id);
            if (banned?.Contains(type.Id, type.GroupId, type.CategoryId) == true)
            {
                throw new ProvingRejection(ProvingError.Banned, id, pilot.Id);
            }
            if (limited?.Contains(type.Id, type.GroupId, type.CategoryId) == true && ++limitedCount > format.LimitedCount)
            {
                throw new ProvingRejection(ProvingError.Limited, id, pilot.Id, format.LimitedCount);
            }
            const int MetaLevel = 633;
            double meta =
                catalog.Read(CatalogData.Client.Types, (long)id)?.MetaLevel
                ?? catalog.Definitions.Attributes(id).GetValueOrDefault((Eden.Gameplay.Dogma.DogmaAttributeId)MetaLevel);
            if (format.MetaLimit > 0 && meta > format.MetaLimit)
            {
                throw new ProvingRejection(ProvingError.MetaLimit, id, pilot.Id, format.MetaLimit);
            }
        }
    }

    private static void RequireClearance(WorldAction world, CatalogDbContext catalog, QueueEntry entry, SpacePosition point)
    {
        if (
            SystemObjects
                .Geometry(catalog, entry.Origin)
                .FirstOrDefault(body =>
                    (body.DestinationSystemId is not null || body.CategoryId == (int)InventoryCategory.Station)
                    && point.DistanceTo(body.Position) - body.Radius < AbyssalRules.DeploymentClearance
                ) is
            { } obstacle
        )
        {
            throw new ProvingRejection(ProvingError.Proximity, obstacle.TypeId, entry.PilotId);
        }
        var clearance = CatalogTypeLists.Read(catalog, ClearanceTypeList);
        foreach (var body in world.Filter<Eden.Data.World.Structures.SavedStructure>(body => body.SystemId == entry.Origin))
        {
            var type = catalog.RequireItem(body.TypeId);
            if (
                clearance.Contains(type.Id, type.GroupId, type.CategoryId)
                && point.DistanceTo(new(body.X, body.Y, body.Z)) < AbyssalRules.DeploymentClearance
            )
            {
                throw new ProvingRejection(ProvingError.Proximity, type.Id, entry.PilotId);
            }
        }
        if (
            world
                .Filter<WorldCombatAnomaly>(site => site.SystemId == entry.Origin && site.CompletedAt == null)
                .Any(site => point.DistanceTo(new(site.X, site.Y, site.Z)) < AbyssalRules.DeploymentClearance)
            || world
                .Filter<Eden.Data.World.Agents.SavedMission>(site => site.SystemId == entry.Origin && site.ClosedAt == null)
                .Any(site => point.DistanceTo(new(site.X, site.Y, site.Z)) < AbyssalRules.DeploymentClearance)
        )
        {
            throw new ProvingRejection(ProvingError.Dungeon, entry.PilotId);
        }
    }
}
