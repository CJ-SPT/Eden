using Eden.Data.World.Capsuleers;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Ships;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Fittings;
using Eden.World.Runtime.Economy;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerHauler
{
    private bool WaitForHuntReserve()
    {
        if (
            _operation.World is not EconomyTransaction world
            || ammunitionSupply.DeliverHuntReserveJob(world, _operation.Catalog, Pilot, Now) is not long deadline
        )
        {
            return false;
        }
        Wait("Finishing production of a replacement part.");
        _work = Work with { DueTicks = deadline, DueStamp = CapsuleerScheduleRules.Stamp(deadline, Work.ClockOffsetTicks) };
        return true;
    }

    private bool DynamicWorkPilot(EconomyTransaction world) =>
        world.Set<SavedTrafficIdentity>().Find(pilotId) is null && CapsuleerIndustry.Employer(world, pilotId, Pilot.CorpId) is not null;

    private bool HasPvpShip => CapsuleerIndustry.HasPvpShip(_operation.World, pilotId, Pilot.ShipId);
    private bool HasCommittedPvpShip =>
        !database.Settings.Capsuleers.EarnedPvpShips
        || CapsuleerCorporations.ReadOrganization(Live?.Economy.Peek<SavedCapsuleerOrganization>(pilotId)).EarnedPvpShipId == Pilot.ShipId;

    private bool TryDynamicDockWork(CombatAnomaly? scoutedAnomaly)
    {
        if (
            _operation.World is not EconomyTransaction world
            || Pilot.Position is not null
            || Pilot.InStructure
            || InActiveGang
            || Work.Freight is { Stacks.Length: > 0 }
            || Work.CorporationSupply is not null
            || Work.PlanetaryProduction is not null
            || Work.Resupply?.DestinationStationId is not null
            || Work.SovereigntyExpedition is not null
            || Work.HomeDefenseAllianceId is not null
            || Work.RegionalEscort is not null
            || Work.Exploration is not null
            || Work.Journey is { } journey && journey.DestinationStationId != Pilot.StationId
        )
        {
            return false;
        }

        using var phase = SessionPerformance.Phase("traffic.dynamicDockWork");
        var catalog = _operation.Catalog;
        long now = Now;
        var policy = world.Settings.Capsuleers;
        var career = policy.CareerRoutine;
        bool earnedPvp = CapsuleerIndustry.RequiresEarnedPvp(world);
        bool eligibleHuntSystem = earnedPvp
            ? CapsuleerIndustry.CanStagePvp(world, catalog, Pilot.SystemId)
            : policy.CombatRoutine.AllowsRoaming(policy.RoamPercent, policy.RoamingGangs)
                && PatrolAllowed(new(PatrolKind.Roam, Pilot.SystemId));
        bool canHunt = eligibleHuntSystem && CanStartLocalPvp;
        if (!(earnedPvp && canHunt) && !DynamicWorkPilot(world))
        {
            return false;
        }
        bool industryDemand = CapsuleerIndustry.HasWorkDemand(world, catalog, Pilot, now, requireProductBlueprint: true);
        bool factoryWork = Work.FactorySupply is not null || CapsuleerIndustry.HasStationFactoryJob(world, pilotId, Pilot.StationId);
        int replacements = canHunt && !earnedPvp ? CapsuleerIndustry.ReadyHuntReplacements(world, catalog, Pilot) : 0;
        var work = CapsuleerWorkRules.Choose(
            industryDemand || factoryWork,
            canHunt,
            replacements,
            career.HuntingReserveKits,
            preferHunting: career.PreferHuntingOverNewIndustry && !earnedPvp && !factoryWork
        );
        if (work == CapsuleerWorkKind.Industry)
        {
            _operation.MarketChanged |= ammunitionSupply.ProduceScheduled(world, catalog, Pilot, now, out var supply);
            _work = Work with { FactorySupply = supply };
            if (supply is not null || CapsuleerIndustry.HasStationFactoryJob(world, pilotId, Pilot.StationId))
            {
                Wait(supply is null ? "Finishing station production." : "Waiting for factory inputs.");
                return true;
            }
            work = CapsuleerWorkRules.Choose(industryDemand: false, canHunt, replacements, career.HuntingReserveKits);
        }

        if (earnedPvp && canHunt)
        {
            if (TryEarnedPvpDeparture(world, scoutedAnomaly))
            {
                return true;
            }
        }
        else if (!earnedPvp && eligibleHuntSystem)
        {
            var candidate = CapsuleerWorkHulls.Find(
                world,
                catalog,
                Pilot,
                CapsuleerProfession.Combat,
                now,
                improveCurrent: work == CapsuleerWorkKind.Hunt
            );
            if (
                canHunt
                && candidate is not null
                && CapsuleerIndustry.ReadyHuntReplacements(world, catalog, Pilot, candidate) >= career.HuntingReserveKits
            )
            {
                CapsuleerWorkHulls.Board(world, catalog, Pilot, candidate, now);
                _pilot = ReadPilot(world, CapsuleerCommunityStore.MinerAccountId);
                ResetTradeHull();
                work = CapsuleerWorkKind.Hunt;
            }
            if (work == CapsuleerWorkKind.Hunt)
            {
                UnloadRattingLoot();
                var supplies = resupply.Dock(database, world, catalog, pilotId, Work.Resupply, now, out var fit);
                _operation.MarketChanged |= supplies.SpentCents != (Work.Resupply?.SpentCents ?? 0);
                _work = Work with { Resupply = supplies };
                if (CapsuleerIndustry.ReadyHuntReplacements(world, catalog, Pilot) < career.HuntingReserveKits)
                {
                    work = CapsuleerWorkKind.Routine;
                    _operation.MarketChanged |= ammunitionSupply.TryReplenishHuntReserve(world, catalog, Pilot, now);
                    if (WaitForHuntReserve())
                    {
                        return true;
                    }
                }
                else if (TryEquippedHunt(supplies, scoutedAnomaly, fit))
                {
                    return true;
                }
            }
            else
            {
                _operation.MarketChanged |= ammunitionSupply.TryReplenishHuntReserve(world, catalog, Pilot, now, candidate);
                if (WaitForHuntReserve())
                {
                    return true;
                }
            }
        }

        var profession = CapsuleerCareerTraining.Profession(catalog, Pilot.ShipTypeId, (HullClass)Pilot.ShipGroupId);
        if (
            (industryDemand || canHunt && work != CapsuleerWorkKind.Hunt || profession == CapsuleerProfession.Mining)
            && database.Settings.Capsuleers.Miners
            && CapsuleerWorkHulls.Find(world, catalog, Pilot, CapsuleerProfession.Mining, now) is { } miner
        )
        {
            long huntRetryAt =
                earnedPvp && canHunt && HasPvpShip
                    ? checked(Work.ActiveTicks + TimeSpan.FromSeconds(career.EarnedHuntRetrySeconds).Ticks)
                    : 0;
            CapsuleerWorkHulls.Board(world, catalog, Pilot, miner, now);
            CapsuleerWorkHandoff.ToMining(_operation, world, Pilot, miner, Work.ActiveTicks, huntRetryAt);
            _pilot = ReadPilot(world, CapsuleerCommunityStore.MinerAccountId);
            _operation.TravelChanged = true;
            return true;
        }
        return false;
    }

    private bool TryEarnedPvpDeparture(EconomyTransaction world, CombatAnomaly? scoutedAnomaly)
    {
        UnloadRattingLoot();
        var acquisition = ammunitionSupply.TryBuyEarnedPvpShip(world, _operation.Catalog, database.Traffic, Pilot, Now);
        _operation.MarketChanged |= acquisition.MarketChanged;
        if (acquisition.Boarded)
        {
            _pilot = ReadPilot(world, CapsuleerCommunityStore.MinerAccountId);
            ResetTradeHull();
        }
        else if (TryShopForPvpShip(world))
        {
            return true;
        }
        if (!HasPvpShip)
        {
            return false;
        }
        var reserve = CapsuleerIndustry.OffensiveFleetReserve(world, _operation.Catalog, Pilot, Now);
        var supplies = resupply.Dock(database, world, _operation.Catalog, pilotId, Work.Resupply, Now, out var fit, reserve);
        _operation.MarketChanged |= supplies.SpentCents != (Work.Resupply?.SpentCents ?? 0);
        _work = Work with { Resupply = supplies };
        return CapsuleerCorporations.Organization(world, pilotId).PvpFitGoal is not null
                && TryLaunchSortie(supplies, scoutedAnomaly, fit, fundingFit: true)
            || TryEquippedHunt(supplies, scoutedAnomaly, fit);
    }

    private bool TryEquippedHunt(ResupplyProgress supplies, CombatAnomaly? scoutedAnomaly, FittingCalculation? fit) =>
        TryGangDeparture(authorizedHunt: true)
        || TryLaunchNullsecExpedition(supplies, fit, equippedHunt: true)
        || TryLaunchSortie(supplies, scoutedAnomaly, fit, intentionalHunt: true);
}
