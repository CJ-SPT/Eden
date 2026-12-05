using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Mining;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerMiner
{
    private bool TryVisitNeighboringBelt()
    {
        var catalog = _operation.Catalog;
        if (
            !MiningPolicy.VisitNeighboringBelts
            || _operation.World is not EconomyTransaction world
            || Work is not { FactoryStage: null, FactorySupply: null, Mercoxit: null, RefineryIceType: null }
            || Pilot.InStructure
            || catalog.Definition(CapsuleerProvisioningCatalog.Security, Pilot.SystemId) < CapsuleerProvisioningRules.MinimumSecurity
        )
        {
            return false;
        }
        var peers = Crewmates().ToArray();
        var (stripped, avoided) = BeltMemories(peers);
        var excluded = stripped
            .Concat(avoided)
            .Where(memory => memory.Until > Work.ActiveTicks)
            .Select(memory => memory.BeltId)
            .ToHashSet();
        ulong seed = unchecked((ulong)pilotId + (ulong)Work.Trips);
        foreach (
            int system in CapsuleerTrafficRoutes
                .Neighbours(catalog, Pilot.SystemId)
                .Where(system =>
                    catalog.Definitions.SystemSecurity.GetValueOrDefault(system) >= CapsuleerProvisioningRules.MinimumSecurity
                    && world.Settings.Capsuleers.CanWork(catalog.Definitions, system)
                )
                .OrderBy(system => peers.Count(peer => peer.BeltTrip is { Returning: false } trip && trip.SystemId == system))
                .ThenBy(system => TravelerRoutineRules.Mix(seed ^ (uint)system))
        )
        {
            var belts = catalog
                .Definitions.BeltAnchors(system)
                .Where(belt => !excluded.Contains(belt.Id) && catalog.Definition(s_miningBelt, belt.Id))
                .Select(belt => belt.Id)
                .ToHashSet();
            if (belts.Count == 0)
            {
                continue;
            }
            var populated = new HashSet<int>();
            var usable = new HashSet<int>();
            foreach (var rock in world.AsteroidsInSystem(system))
            {
                if (belts.Contains(rock.BeltId))
                {
                    populated.Add(rock.BeltId);
                    if (
                        rock.Quantity > 0
                        && catalog.FittingType(rock.TypeId)?.GroupId is int group
                        && Enum.IsDefined((MiningResourceGroup)group)
                    )
                    {
                        usable.Add(rock.BeltId);
                    }
                }
            }
            // Unvisited ordinary belts materialize from the ore catalog when the miner arrives.
            int target = belts
                .Where(belt => usable.Contains(belt) || !populated.Contains(belt))
                .OrderByDescending(usable.Contains)
                .ThenBy(belt => TravelerRoutineRules.Mix(seed ^ (uint)belt))
                .FirstOrDefault();
            if (target != 0)
            {
                var trip = new MiningBeltTrip(Pilot.StationId, Pilot.SystemId, system, target);
                LaunchMiningShip(0);
                ContinueBeltTrip(trip);
                return true;
            }
        }
        return false;
    }

    private void ContinueBeltTrip(MiningBeltTrip trip)
    {
        _work = Work with { BeltTrip = trip, WorkingBelt = 0 };
        if (Pilot.SystemId != (trip.Returning ? trip.HomeSystemId : trip.SystemId))
        {
            int next = trip.Returning ? trip.HomeSystemId : trip.SystemId;
            StartCourse(_objects.First(body => body.DestinationSystemId == next), MinerActivity.FlyingToGate);
        }
        else if (trip.Returning)
        {
            StartCourse(_objects.First(body => body.Id == trip.StationId), MinerActivity.Returning);
        }
        else if (CanWorkHere && _objects.FirstOrDefault(body => body.Id == trip.BeltId) is { } field)
        {
            _work = Work with { WorkingBelt = field.Id };
            StartCourse(field, MinerActivity.FlyingToBelt);
        }
        else
        {
            ContinueBeltTrip(trip with { Returning = true });
        }
    }
}
