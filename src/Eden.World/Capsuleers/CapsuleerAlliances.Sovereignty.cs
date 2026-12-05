using Eden.Data.Catalog;
using Eden.Data.World.Alliances;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Sovereignty;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Market;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerAlliances
{
    private static readonly CatalogDefinition<int[]>[] s_firstClaimSystems = Enumerable
        .Range(0, CapsuleerOrganizationPolicy.MaximumClaimJumps + 1)
        .Select(jumps => new CatalogDefinition<int[]>(
            $"capsuleer-first-claim-systems-{jumps}",
            (catalog, headquarters) => FirstClaimSystems(catalog, headquarters, jumps)
        ))
        .ToArray();

    private bool TryProcureClaimHub(EconomyTransaction world, CatalogDbContext catalog, SavedCorporation corporation, long now)
    {
        const int hubType = EntosisRules.HubTypeId;
        int stationId = corporation.StationId;
        if (
            !world.Settings.Capsuleers.NewSovereigntyClaims
            || world.Set<SavedAllianceMember>().Find(corporation.Id) is not { } membership
            || world.Set<SavedAlliance>().Find(membership.AllianceId) is not { ClosedAt: null } alliance
            || alliance.ExecutorCorporationId != corporation.Id
            || world.Set<SavedCapsuleerAgent>().Find(alliance.CreatorId) is null
            || catalog.Definitions.Stations.GetValueOrDefault(stationId) is not { } station
            || !StationCapabilities.Has(catalog, station.OperationId, StationService.Market)
            || catalog.Read(CatalogData.Client.Types, (long)hubType) is not { Published: 1, MarketGroupID: > 0 }
        )
        {
            return false;
        }
        var policy = world.Settings.Capsuleers.OrganizationRoutine;
        int memberCount = world.Filter<SavedAllianceMember>(row => row.AllianceId == alliance.Id).Count();
        if (memberCount < policy.SovereigntyMinimumCorporations)
        {
            return false;
        }

        if (ExpeditionActive(world, corporation) || HasHubSupply(world, corporation, now))
        {
            return false;
        }
        long price = CapsuleerIndustry.ReferencePrice(catalog, hubType);
        if (price <= 0 || !CanFund(world, corporation, memberCount, price))
        {
            return false;
        }
        bool hasHome = world.Filter<SavedSovereigntyClaim>(claim => claim.AllianceId == alliance.Id).Any();
        if (!ClaimSites(world, catalog, station.SolarSystemId, alliance.Id, hasHome).Any())
        {
            return false;
        }

        foreach (var pilot in world.Filter<Pilot>(row => row.CorporationId == corporation.Id).OrderBy(row => row.Id))
        {
            long operatorId = pilot.Id;
            if (
                !ActiveBot(world, operatorId)
                || pilot.ActiveShip.Position is not null
                || pilot.ActiveShip.DockedLocationId != stationId
                || !PilotMarketStore.HasSupplyListingSlot(world, catalog, operatorId)
            )
            {
                continue;
            }
            long cost = checked(price + PilotMarketStore.SupplyBrokerFee(world, catalog, operatorId, stationId, price, 1));
            if (CanFund(world, corporation, memberCount, cost))
            {
                market.BuyCorporationStock(
                    world,
                    catalog,
                    operatorId,
                    stationId,
                    corporation,
                    [new(hubType, price, 1)],
                    policy.SovereigntyHubBidDays
                );
                world.AfterCommit(() => marketSignal.Changed());
                return true;
            }
        }
        return false;
    }

    internal static bool ExpeditionActive(WorldAction world, SavedCorporation corporation, long? exceptPilot = null) =>
        Expeditions(world, corporation, exceptPilot).Any();

    internal static IEnumerable<SovereigntyExpedition> Expeditions(WorldAction world, SavedCorporation corporation, long? exceptPilot)
    {
        if (LiveWorld.Find(world.WorldPath) is not { } live)
        {
            yield break;
        }
        foreach (var pilot in world.Filter<Pilot>(pilot => pilot.CorporationId == corporation.Id).AsEnumerable())
        {
            if (
                pilot.Id != exceptPilot
                && world.Set<SavedCapsuleerSuspension>().Find(pilot.Id) is null
                && HaulerCheckpoint.Read(world, live, pilot.Id) is { SovereigntyExpedition: { } expedition } work
                && work.ShipId == pilot.ActiveShipId
            )
            {
                yield return expedition;
            }
        }
    }

    internal static IEnumerable<int> ClaimSites(WorldAction world, CatalogDbContext catalog, int headquarters, int alliance, bool hasHome)
    {
        if (!hasHome)
        {
            return UnclaimedSites(world, catalog, headquarters);
        }

        var nearby = NearbyClaimSites(catalog, headquarters, world.Settings.Capsuleers.OrganizationRoutine.SovereigntyClaimMaximumJumps);
        return world
            .Filter<SavedSovereigntyCampaignCredit>(row => row.AllianceId == alliance)
            .AsEnumerable()
            .Where(row => row.VictoryAt.HasValue)
            .OrderByDescending(row => row.VictoryAt)
            .ThenBy(row => row.SystemId)
            .Select(row => row.SystemId)
            .Where(system => nearby.Contains(system) && UnoccupiedClaimSite(world, catalog, system));
    }

    internal static IEnumerable<int> UnclaimedSites(WorldAction world, CatalogDbContext catalog, int headquarters) =>
        NearbyClaimSites(catalog, headquarters, world.Settings.Capsuleers.OrganizationRoutine.SovereigntyClaimMaximumJumps)
            .Where(system => UnoccupiedClaimSite(world, catalog, system));

    private static bool UnoccupiedClaimSite(WorldAction world, CatalogDbContext catalog, int system) =>
        world.Settings.Capsuleers.CanWork(catalog.Definitions, system) && !PilotEntosisStore.HasHub(world, system);

    internal static bool CanRecoverClaim(WorldAction world, int target, int alliance) =>
        world
            .Filter<SavedSovereigntyCampaignCredit>(row => row.SystemId == target)
            .Any(row => row.AllianceId == alliance && row.VictoryAt != null);

    internal static int? SovereigntyExecutorAlliance(WorldAction world, int corporation) =>
        world.Set<SavedAllianceMember>().Find(corporation) is { } member
        && world.Set<SavedAlliance>().Find(member.AllianceId) is { ClosedAt: null } alliance
        && alliance.ExecutorCorporationId == corporation
        && world.Set<SavedCapsuleerAgent>().Find(alliance.CreatorId) is not null
            ? alliance.Id
            : null;

    internal static IReadOnlyList<int> NearbyClaimSites(
        CatalogDbContext catalog,
        int headquarters,
        int maximumJumps = CapsuleerAllianceRules.FirstClaimMaximumJumps
    ) => catalog.Definition(s_firstClaimSystems[maximumJumps], headquarters);

    private static bool HasHubSupply(WorldAction world, SavedCorporation corporation, long now)
    {
        const int hubType = EntosisRules.HubTypeId;
        if (
            world
                .Filter<OwnedItem>(item => item.OwnerId == corporation.Id)
                .Any(item => item.TypeId == hubType && !item.Singleton && item.Quantity > 0)
        )
        {
            return true;
        }
        // Corporate bids charge the corporation and deliver the package to the placing pilot's hangar.
        var bids = world
            .Filter<SavedPersonalOrder>(order => order.CorporationId == corporation.Id)
            .Where(order => order.TypeId == hubType && order.Bid);
        if (bids.Any(order => order.Status == PersonalOrderStatus.Open && order.Expires > now))
        {
            return true;
        }
        return HeadquartersHub(world, corporation) is not null;
    }

    internal static OwnedItem? HeadquartersHub(WorldAction world, SavedCorporation corporation)
    {
        const int hubType = EntosisRules.HubTypeId;
        var owners = world
            .Filter<Pilot>(pilot => pilot.CorporationId == corporation.Id)
            .AsEnumerable()
            .Where(pilot => world.Set<SavedCapsuleerAgent>().Find(pilot.Id) is not null)
            .Select(pilot => pilot.Id)
            .Order()
            .Prepend(corporation.Id);
        return owners
            .SelectMany(owner => world.Filter<OwnedItem>(item => item.OwnerId == owner).AsEnumerable())
            .Where(item =>
                item.LocationId == corporation.StationId
                && item.TypeId == hubType
                && !item.Singleton
                && item.Quantity > 0
                && (item.FlagId == (int)InventoryFlag.Hangar || item.FlagId == CorporationStorageRules.MarketDeliveriesFlag)
            )
            .OrderBy(item => item.Id)
            .FirstOrDefault();
    }

    private static int[] FirstClaimSystems(CatalogDbContext catalog, int headquarters, int maximumJumps)
    {
        List<int> candidates = [];
        Queue<(int System, int Jumps)> pending = new();
        HashSet<int> seen = [headquarters];
        pending.Enqueue((headquarters, 0));
        while (pending.TryDequeue(out var current))
        {
            if (
                SovereigntyStore.System(catalog.Definitions, current.System) is { } system
                && SovereigntyRules.CanClaim(system)
                && SystemObjects.Geometry(catalog, current.System).Count(body => body.GroupId == EntosisRules.SunGroup) == 1
            )
            {
                candidates.Add(current.System);
            }
            if (current.Jumps == maximumJumps)
            {
                continue;
            }
            foreach (int neighbor in CapsuleerTrafficRoutes.Neighbours(catalog, current.System))
            {
                if (seen.Add(neighbor))
                {
                    pending.Enqueue((neighbor, current.Jumps + 1));
                }
            }
        }
        return candidates.ToArray();
    }

    private static bool TryMaintainAllianceDues(WorldAction world, SavedCorporation corporation) =>
        world.Set<SavedAllianceMember>().Find(corporation.Id) is { } member
        && world.Set<SavedAlliance>().Find(member.AllianceId) is { ClosedAt: null } alliance
        && alliance.ExecutorCorporationId == corporation.Id
        && world.Set<SavedCapsuleerAgent>().Find(alliance.CreatorId) is not null
        && world.Filter<SavedSovereigntyClaim>(claim => claim.AllianceId == alliance.Id).Any()
        && CorporationBillingStore.DefaultAllianceMaintenance(world, corporation.CeoId);
}
