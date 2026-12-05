using Eden.Data.World.Alliances;
using Eden.Data.World.Capsuleers;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Market;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerIndustry
{
    private const int RoleFitQuoteLimit = 32;
    private const int RoleFitPeerLimit = 8;

    private PvpRole? MissingLocalGangRole(EconomyTransaction world, CatalogDbContext catalog, DockedPilot pilot, long now)
    {
        var policy = world.Settings.Capsuleers;
        if (!policy.CombatRoutine.AllowsRoaming(policy.RoamPercent, policy.RoamingGangs) || LiveWorld.Find(world.WorldPath) is not { } live)
        {
            return null;
        }

        int? regionalGroup = policy.RegionalConflicts
            ? RegionalConflictStore.GroupForPilot(live, catalog.Definitions, pilot.PilotId)
            : null;
        int damageShips = 0;
        bool tackle = false;
        bool armedTackle = false;
        bool repair = false;
        foreach (
            var row in world
                .Filter<SavedCapsuleerHauler>(row => row.SourceStationId == pilot.StationId)
                .Where(row => row.PilotId != pilot.PilotId)
                .OrderBy(row => row.PilotId)
                .Take(RoleFitPeerLimit)
        )
        {
            var other = world.Pilots.Find(row.PilotId);
            if (
                other?.ActiveShip is not { Position: null, StructureId: null } ship
                || ship.StationId != pilot.StationId
                || world.Set<SavedCapsuleerSuspension>().Find(row.PilotId) is not null
                || !RoamingGangRules.CanRecruit(
                    live.HaulerCheckpoints.GetValueOrDefault(row.PilotId)?.Work ?? HaulerCheckpoint.Read(row.Progress)
                )
            )
            {
                continue;
            }
            bool unaffiliated = PatrolRules.Unaffiliated(pilot.CorpId, other.CorporationId);
            int? alliance = world.Set<SavedAllianceMember>().Find(other.CorporationId)?.AllianceId;
            if (
                unaffiliated
                    ? regionalGroup is not null
                        && RegionalConflictStore.GroupForPilot(live, catalog.Definitions, row.PilotId) != regionalGroup
                    : !PatrolRules.CorporateAllies(pilot.CorpId, pilot.Identity.AllianceId, other.CorporationId, alliance)
            )
            {
                continue;
            }
            var organization = CapsuleerCorporations.Organization(world, row.PilotId);
            if (organization.ActiveWorker is CapsuleerCareer.Mining || organization.EarnedPvpShipId != ship.Id)
            {
                continue;
            }
            var fit = CapsuleerDefenseProfile.Read(world, catalog, row.PilotId, ship: ship);
            if (
                !fit.Combat
                || (
                    Employer(world, other.Id, other.CorporationId) is not null
                    && (
                        ships.FindPilot(world, other.AccountId, other.Id) is not { } docked
                        || HasConflictingGangWork(world, catalog, docked, now)
                    )
                )
                || CapsuleerDefenseRules.Retreat(health.Read(other.Id, now), true, policy.CombatRoutine)
            )
            {
                continue;
            }
            bool point = fit.TackleRange > 0;
            damageShips += fit.HasDamage ? 1 : 0;
            tackle |= point;
            armedTackle |= point && fit.HasDamage;
            repair |= fit.PvpRole == PvpRole.Logistics;
        }

        return damageShips < RoamingGangRules.MinimumMembers - 1 ? null
            : !tackle ? PvpRole.Tackle
            : armedTackle && !repair ? PvpRole.Logistics
            : null;
    }

    internal static bool HasConflictingGangWork(EconomyTransaction world, CatalogDbContext catalog, DockedPilot pilot, long now) =>
        Employer(world, pilot.PilotId, pilot.CorpId) is not null
        && (
            !RequiresEarnedPvp(world)
                && ReadyHuntReplacements(world, catalog, pilot) < world.Settings.Capsuleers.CareerRoutine.HuntingReserveKits
            || HasStationFactoryJob(world, pilot.PilotId, pilot.StationId)
            || HasWorkDemand(world, catalog, pilot, now)
        );

    private static IEnumerable<MarketOrder> AfterPurchase(IEnumerable<MarketOrder> offers, int quantity)
    {
        foreach (var order in offers)
        {
            if (quantity == 0 || !StandardMarketRules.CanFill(quantity, order.Remaining, order.MinimumVolume))
            {
                yield return order;
                continue;
            }
            int filled = Math.Min(quantity, order.Remaining);
            quantity -= filled;
            if (filled < order.Remaining)
            {
                yield return order with
                {
                    Remaining = order.Remaining - filled,
                };
            }
        }
    }
}
