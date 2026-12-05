using Eden.Data.World.Capsuleers;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;
using Eden.World.FactionWarfare;
using Eden.World.Runtime.Economy;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerIndustry
{
    internal static bool CanSeekCombatStaging(
        EconomyTransaction world,
        CatalogDbContext catalog,
        DockedPilot pilot,
        CapsuleerOrganization organization
    ) =>
        world.Settings.Capsuleers is { RoamingPvp: true, RegionalConflicts: true } policy
        && policy.CombatRoutine.AllowsRoaming(policy.RoamPercent, policy.RoamingGangs)
        && pilot.StationId > 0
        && pilot.Position is null
        && catalog.Definitions.SystemSecurity.GetValueOrDefault(pilot.SystemId) >= CapsuleerProvisioningRules.MinimumSecurity
        && (!RequiresEarnedPvp(world) || organization.EarnedPvpShipId == pilot.ShipId)
        && CapsuleerPatrolFit.CombatHull(catalog, pilot.ShipTypeId);

    internal static CapsuleerRelocation? CombatStaging(
        EconomyTransaction world,
        CatalogDbContext catalog,
        DockedPilot pilot,
        IReadOnlySet<int> avoided
    )
    {
        if (Employer(world, pilot.PilotId, pilot.CorpId) is not { } employer)
        {
            return null;
        }
        var depot = CapsuleerCorporations.Organization(world, employer.CeoId).ForwardDepot;
        var stations = new List<int> { employer.StationId };
        if (
            depot?.CorporationId == employer.Id
            && world.Pilots.Find(depot.PilotId)?.CorporationId == employer.Id
            && world.Set<SavedCapsuleerSuspension>().Find(depot.PilotId) is null
            && ForwardOperatingBase(world, depot.PilotId) == depot.StationId
        )
        {
            stations.Add(depot.StationId);
        }
        var policy = world.Settings.Capsuleers;
        foreach (int station in stations.Distinct().OrderBy(id => TravelerRoutineRules.Mix(unchecked((ulong)pilot.PilotId ^ (uint)id))))
        {
            if (
                catalog.FindStation(station) is not { } stop
                || !CapsuleerTrafficRoutes.IsRoamingSpace(catalog.Definitions, stop.SolarSystemId)
                || !policy.CanWork(catalog.Definitions, stop.SolarSystemId)
                || avoided.Contains(stop.SolarSystemId)
                || !MilitiaEnlistmentStore.CanUseDocking(world, world.Pilots.Find(pilot.PilotId)!, stop.SolarSystemId, pilot.ShipGroupId)
            )
            {
                continue;
            }
            var stock = DepotStacks(world, employer.Id, station).Where(item => !item.Singleton).ToLookup(item => item.TypeId);
            if (
                stock.Contains(pilot.ShipTypeId)
                && HuntKit(world, catalog, pilot) is { Length: > 0 } kit
                && CompleteKits(kit, stock) > 0
                && CapsuleerDefenseProfile.Read(world, catalog, pilot.PilotId).RattingWeapons.Any(weapon => weapon.AvailableShots > 0)
                && CapsuleerTrafficRoutes.ToStation(
                    catalog,
                    pilot.StationId,
                    station,
                    (HullClass)pilot.ShipGroupId,
                    avoided,
                    CapsuleerRecruitmentRules.MaximumJumps,
                    policy
                )
                    is not null
            )
            {
                return new(employer.Id, employer.StationId, station);
            }
        }
        return null;
    }
}
