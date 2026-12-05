using Eden.Gameplay.Capsuleers;
using Eden.World.Runtime.Economy;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerHauler
{
    private bool TryCorporationRelocation()
    {
        if (_operation.World is not EconomyTransaction world)
        {
            return false;
        }
        var organization = CapsuleerCorporations.Organization(world, pilotId);
        IReadOnlySet<int>? avoided = null;
        if (organization.Relocation is null)
        {
            if (
                !RoamingGangRules.CanRecruit(Work)
                || Work.Journey?.Kind
                    is not (null or TrafficJourneyKind.Local or TrafficJourneyKind.Regional or TrafficJourneyKind.LongDistance)
                || Work.PlanetaryProduction is not null
                || !CapsuleerIndustry.CanSeekCombatStaging(world, _operation.Catalog, Pilot, organization)
            )
            {
                return false;
            }
            avoided = NullsecThreats();
            if (CapsuleerIndustry.CombatStaging(world, _operation.Catalog, Pilot, avoided) is not { } move)
            {
                return false;
            }
            CapsuleerCorporations.SaveOrganization(world, pilotId, organization with { Relocation = move });
        }
        if (Work.Freight is { Stacks.Length: > 0 } freight)
        {
            if (freight.Destination != Pilot.StationId || Work.RegionalEscort is not null || Work.CorporationSupply is not null)
            {
                return false;
            }
            CapsuleerFreight.Deliver(world, pilotId, Pilot.ShipId, Pilot.StationId, freight);
            _work = Work with { Freight = null };
        }
        if (CapsuleerCorporations.StartRelocation(world, _operation.Catalog, Pilot, Now, avoided) is not { } route)
        {
            return false;
        }
        _route = route;
        _work = Work with
        {
            Journey = new(
                TrafficJourneyKind.CorporationRelocation,
                route.SourceStationId,
                route.SourceStationId,
                route.DestinationStationId,
                route.Systems,
                Work.DwellSequence
            ),
            RouteIndex = 0,
            RouteDirection = 1,
            TrafficLane = null,
            ArrivalAt = null,
            ArrivalGateId = null,
            DepartureAt = null,
        };
        LaunchActivity();
        BeginTravel();
        return true;
    }

    private void FinishCorporationRelocation()
    {
        if (
            Work.Journey?.Kind == TrafficJourneyKind.CorporationRelocation
            && _operation.World is EconomyTransaction world
            && CapsuleerCorporations.FinishRelocation(world, _operation.Catalog, Pilot, Now)
        )
        {
            _work = Work with { Journey = null, Freight = null };
        }
    }
}
