using Eden.Data.Catalog;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerIndustry
{
    private static bool ForwardDepotsEnabled(WorldAction world) =>
        world.Settings.Capsuleers is { EarnedPvpShips: true, RegionalConflicts: true, RoamingPvp: true } policy
        && policy.CombatRoutine.AllowsRoaming(policy.RoamPercent, policy.RoamingGangs);

    private static CapsuleerForwardDepot? FindForwardDepot(
        EconomyTransaction world,
        CatalogDbContext catalog,
        LiveWorld live,
        DockedPilot courier,
        SavedCorporation corporation,
        Pilot[] members,
        IReadOnlySet<int> avoided,
        CapsuleerForwardDepot? saved
    )
    {
        if (!ForwardDepotsEnabled(world) || !CapsuleerTrafficRoutes.IsRoamingSpace(catalog.Definitions, courier.SystemId))
        {
            return null;
        }
        var stationed = members
            .Where(member =>
                member.ActiveShip is { Position: null, StructureId: null, StoredInId: null } ship && ship.StationId != corporation.StationId
            )
            .ToArray();
        if (saved is null && stationed.Length == 0)
        {
            return null;
        }
        var routes = CapsuleerTrafficRoutes.Nearby(
            catalog,
            courier.SystemId,
            (HullClass)courier.ShipGroupId,
            CapsuleerRegionalStockRules.MaximumJumps,
            allowHighSecurity: false
        );
        var distances = routes.Systems.ToDictionary(stop => stop.SystemId, stop => stop.Jumps);
        if (
            saved?.CorporationId == corporation.Id
            && members.Any(member => member.Id == saved.PilotId)
            && world.Set<SavedCapsuleerSuspension>().Find(saved.PilotId) is null
            && ForwardOperatingBase(world, saved.PilotId) == saved.StationId
            && StopsAt(saved.StationId) is not null
        )
        {
            return saved;
        }

        return stationed
            .Where(member => world.Set<SavedCapsuleerSuspension>().Find(member.Id) is null)
            .Where(member => ForwardOperatingBase(world, member.Id) == member.ActiveShip.StationId)
            .Where(member => RoamingGangRules.CanRecruit(HaulerCheckpoint.Read(world, live, member.Id)))
            .Select(member => (Pilot: member, Stop: StopsAt(member.ActiveShip.StationId)))
            .Where(candidate => candidate.Stop is not null && !avoided.Contains(candidate.Stop.SolarSystemId))
            .OrderBy(candidate => distances[candidate.Stop!.SolarSystemId])
            .ThenBy(candidate => candidate.Stop!.Id)
            .ThenBy(candidate => candidate.Pilot.Id)
            .Where(candidate => ForwardDepotParts(world, catalog, candidate.Pilot).Length > 0)
            .Select(candidate => new CapsuleerForwardDepot(corporation.Id, candidate.Stop!.Id, candidate.Pilot.Id))
            .FirstOrDefault();

        CatalogStationDefinition? StopsAt(int station) =>
            catalog.FindStation(station) is { } stop
            && stop.SolarSystemId != courier.SystemId
            && distances.ContainsKey(stop.SolarSystemId)
            && world.Settings.Capsuleers.CanWork(catalog.Definitions, stop.SolarSystemId)
                ? stop
                : null;
    }

    private static int? ForwardOperatingBase(WorldAction world, long pilot)
    {
        if (world.Set<SavedCapsuleerAgent>().Find(pilot) is not { } agent)
        {
            return null;
        }
        var organization = CapsuleerCorporations.Organization(world, pilot);
        return (organization.ActiveWorker ?? agent.Career) == CapsuleerCareer.Hauling
            ? organization.OperatingStationId
                ?? world.Filter<SavedCapsuleerHauler>(row => row.PilotId == pilot).FirstOrDefault()?.SourceStationId
            : null;
    }

    internal static ReplacementPart[] ForwardResupplyReserve(WorldAction world, CatalogDbContext catalog, Pilot pilot)
    {
        if (
            world is not EconomyTransaction resident
            || !ForwardDepotsEnabled(world)
            || Employer(world, pilot.Id, pilot.CorporationId) is not { } corporation
            || pilot.ActiveShip.StationId == corporation.StationId
            || CapsuleerCorporations.Organization(world, corporation.CeoId).ForwardDepot is not { } depot
            || depot.CorporationId != corporation.Id
            || depot.StationId != pilot.ActiveShip.StationId
            || ForwardOperatingBase(world, depot.PilotId) != depot.StationId
            || world.Pilots.Find(depot.PilotId) is not { } anchor
            || anchor.CorporationId != corporation.Id
        )
        {
            return [];
        }
        return ForwardDepotParts(resident, catalog, anchor);
    }

    private static ReplacementPart[] ForwardDepotParts(EconomyTransaction world, CatalogDbContext catalog, Pilot pilot) =>
        world.Set<SavedCapsuleerAgent>().Find(pilot.Id) is not null
        && HasPvpShip(world, pilot.Id, pilot.ActiveShipId)
        && CapsuleerPatrolFit.CombatHull(catalog, pilot.ActiveShip.TypeId)
        && HuntKit(world, catalog, pilot.Id, pilot.ActiveShip) is { } parts
        && parts.All(part => IsMarketSupply(catalog, part.TypeId))
            ? parts
            : [];
}
