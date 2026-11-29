using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Agents;

internal sealed partial class PilotMissionStore
{
    public MissionGateActivation ActivateGate(long pilotId, long gateId, SpacePosition destination)
    {
        return LiveWorld.Execute(database.Path, () => ActivateGateOwned(pilotId, gateId, destination), nameof(ActivateGate));
    }

    private MissionGateActivation ActivateGateOwned(long pilotId, long gateId, SpacePosition destination)
    {
        var live = LiveWorld.Find(database.Path);
        using var ownership = live?.Enter();
        using (database.EnterMovement())
        {
            // Resolve/expire the shared scene before opening the mutation transaction.
            // Validation below re-reads authoritative membership, hull, fit and position in that transaction.
            var gate = Gate(pilotId, gateId);
            using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
            var world = transaction.World;
            using CatalogDbContext catalog = new(database.CatalogPath);
            if (gate.Destination != destination)
            {
                throw new InvalidDataException("The acceleration gate destination changed; activate it again.");
            }
            var pilot = ResidentPilot(world, pilotId);
            ValidateGate(world, catalog, pilot, gate);
            var result = PayGate(world, catalog, live, pilot, gate, Now);
            world.SaveChanges();
            transaction.Commit();
            return result;
        }
    }

    private MissionGateActivation PayGate(
        WorldAction world,
        CatalogDbContext catalog,
        LiveWorld? live,
        Pilot pilot,
        MissionGate gate,
        long now
    )
    {
        Action? openWindow = null;
        if (live is not null && gate.Access.Key is { FleetUnlockSeconds: > 0 } key && fleets.Identity(pilot.Id) is { FleetId: var fleet })
        {
            if (live.MissionGateOpenForFleet(gate.Id, fleet, now))
            {
                return new([]);
            }
            long deadline = checked(now + TimeSpan.FromSeconds(key.FleetUnlockSeconds).Ticks);
            openWindow = () => live.OpenMissionGateForFleet(gate.Id, fleet, now, deadline);
        }
        var activation = MissionGatePayment.Apply(world, catalog, pilot.Id, pilot.ActiveShipId, MissionId(gate), gate, now);
        if (openWindow is not null)
        {
            world.AfterCommit(openWindow);
        }
        return activation;
    }

    public MissionGate Gate(long pilotId, long gateId)
    {
        return LiveWorld.Execute(database.Path, () => GateOwned(pilotId, gateId), nameof(Gate));
    }

    private MissionGate GateOwned(long pilotId, long gateId)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            using CatalogDbContext catalog = new(database.CatalogPath);
            int system = WorldActionScope.Inspect(
                database,
                world =>
                {
                    var ship = ResidentPilot(world, pilotId).ActiveShip;
                    var position = ship.Position ?? throw new InvalidDataException("Undock before activating an acceleration gate.");
                    return position.SystemId ?? catalog.RequireStation(ship.StationId).SolarSystemId;
                }
            );
            var gate =
                Sites(system).SelectMany(s => s.Gates).SingleOrDefault(g => g.Id == gateId)
                ?? throw new InvalidDataException("This acceleration gate is unavailable in your solar system.");
            WorldActionScope.Inspect(database, world => ValidateGate(world, catalog, ResidentPilot(world, pilotId), gate));
            return gate;
        }
    }

    private static long MissionId(MissionGate gate) => (gate.Id - MissionRules.FirstObjectId) / MissionRules.NpcsPerMission;

    private void ValidateGate(WorldAction world, CatalogDbContext catalog, Pilot pilot, MissionGate gate)
    {
        var position = pilot.ActiveShip.Position ?? throw new InvalidDataException("Undock before activating an acceleration gate.");
        int system = position.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId;
        var mission = world.Set<SavedMission>().Find(MissionId(gate));
        if (mission is null || mission.State != MissionState.Accepted || mission.SystemId != system || mission.ExpiresAt <= Now)
        {
            throw new InvalidDataException("This acceleration gate is no longer available.");
        }
        if (CareerMissionCatalog.Find(mission.MissionId) is { } career)
        {
            if (mission.PilotId != pilot.Id)
            {
                throw new InvalidDataException("Only the assigned pilot can use this career mission gate.");
            }
            if (
                career.Scan is MissionScanKind.Data or MissionScanKind.Relic or MissionScanKind.Gas
                && world.Set<SavedResolvedSignature>().Find(pilot.Id, MissionRules.FirstSiteId + mission.Id)?.SystemId != system
            )
            {
                throw new InvalidDataException("Resolve this training signature to 100% before activating its gate.");
            }
        }
        if (EpicArcCatalog.Find(mission.MissionId) is { } epic)
        {
            if (mission.PilotId != pilot.Id)
            {
                throw new InvalidDataException("Only the assigned pilot can activate this epic arc gate.");
            }
            var definition = epic.Gates.Single(g => g.FromObjectId == gate.DungeonObjectId);
            if (
                definition.RequiresDeliveryObjectId is long delivery
                && !MissionDeliveryComplete(world, MissionCatalog.Find(catalog, mission.MissionId), mission, delivery)
            )
            {
                throw new InvalidDataException("Deliver the mission cargo before using this acceleration gate.");
            }
            if (definition.RequiresMiningSurvey)
            {
                InformationRules.RequireMiningSurvey(PilotFittingStore.ShipAttributes(world, catalog, pilot));
            }
        }
        var type = catalog.RequireItem(pilot.ActiveShip.TypeId);
        bool cleared = true;
        if (gate.RequiresClear)
        {
            var profile = MissionCatalog.Find(catalog, mission.MissionId);
            var waves = Enumerable.Range(0, profile.Definition.Waves.Length).Where(w => profile.WaveRoom(w) == gate.SourceRoomId).ToArray();
            var required = world
                .Filter<SavedMissionMember>(m => m.MissionId == mission.Id && m.Required)
                .ToArray()
                .Where(m => waves.Contains(m.Wave))
                .Select(m => m.NpcId)
                .ToArray();
            cleared =
                waves.All(w =>
                    IsIndependentWave(profile.Definition.Waves[w]) && !profile.Definition.Waves[w].Groups.Any(g => g.Required)
                    || WaveStarted(world, mission, profile, w)
                ) && !required.Select(id => world.Set<WorldNpc>().Find(id)).Any(n => n is { DestroyedAt: null, RetiredAt: null });
        }
        MissionGateRules.Validate(new(position.X, position.Y, position.Z), type.Radius ?? 0, type.GroupId, gate, cleared);
        var ship = new InventoryItem(
            pilot.ActiveShipId,
            type.Id,
            pilot.Id,
            pilot.ActiveShip.StationId,
            (int)InventoryFlag.Hangar,
            1,
            type.GroupId,
            type.CategoryId,
            0,
            true
        );
        var fitted = gate.Access.ForbiddenEquipment is null
            ? []
            : world
                .Filter<Eden.Data.World.Inventory.OwnedItem>(i => i.LocationId == pilot.ActiveShipId && i.OwnerId == pilot.Id)
                .ToArray()
                .Where(i =>
                    InventoryDefinitions.IsFittedSlot(i.FlagId)
                    || i.FlagId is >= (int)InventoryFlag.SubsystemSlot0 and <= (int)InventoryFlag.SubsystemSlot3
                )
                .Select(i => PilotInventoryStore.Read(catalog, i))
                .ToArray();
        int race = checked((int)(catalog.Read(CatalogData.Client.Types, (long)type.Id)?.RaceID ?? 0));
        MissionGateAccessRules.ValidateShip(gate.Access, ship, race, fitted);
    }

    public SpacePosition WarpDestination(int systemId, SpacePosition origin, SpacePosition destination)
    {
        var sites = Sites(systemId).Where(s => s.Deadspace).ToArray();
        var target = sites.FirstOrDefault(s => s.Position.DistanceTo(destination) <= NpcEncounterDefinitions.VisibilityRange);
        if (target is null)
        {
            return destination;
        }
        if (sites.Any(s => s.Id == target.Id && s.Position.DistanceTo(origin) <= NpcEncounterDefinitions.VisibilityRange))
        {
            throw new InvalidDataException("Warp is unavailable within this deadspace complex.");
        }
        return target.Gates.Count > 0 || target.Position != target.Entrance ? target.Entrance : destination;
    }
}
