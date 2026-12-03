using Eden.Gameplay.Flight;
using Eden.Gameplay.Tournaments;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Tournaments;

[Injectable(InjectionType.Scoped)]
internal sealed class TournamentTravelHandler(IHostedTournaments tournaments, SharedSpace space, ISystemObjects systems)
{
    internal void Track(PilotCallContext context)
    {
        if (!tournaments.TravelEnabled || !context.Selected)
        {
            return;
        }
        var pilot = context.Pilot;
        var flight = context.Flight;
        bool ready =
            !flight.Translocating
            && !flight.PreparingWarp
            && !flight.InWarp
            && !flight.Cloaked
            && flight.SelfDestructTime is null
            && !flight.MicroJumpSpooling
            && !flight.CapitalModuleActive
            && context.ControlledStructureId is null
            && context.SafeLogoff is null
            && (!pilot.InStructure && (pilot.Position is null || flight.CanTarget));
        space.TrackTournament(new(pilot.PilotId, pilot.ShipId, flight.ConnectionIdentity, pilot.SystemId, pilot.LocationId, ready));
    }

    internal bool Adopt(PilotCallContext context)
    {
        if (!tournaments.TravelEnabled || !context.Selected)
        {
            return false;
        }
        var pilot = context.Pilot;
        var flight = context.Flight;
        bool moved = false;
        if (
            space.TakeTournament(pilot.ShipId, flight.ConnectionIdentity) is { } arrival
            && arrival.Pilot.PilotId == pilot.PilotId
            && arrival.OriginLocation == pilot.LocationId
            && arrival.OriginSystem == pilot.SystemId
        )
        {
            flight.Relocate(arrival.Pilot, arrival.Pilot.Position is null ? [] : systems.Load(arrival.Pilot.SystemId));
            context.ReleaseLocationReferences();
            context.Roster = context.Roster.Select(item => item.PilotId == pilot.PilotId ? arrival.Pilot : item).ToArray();
            InventoryChangesWire.NotifyItemChange(context, arrival.Ship, beforeFlight: true);
            moved = true;
        }
        Track(context);
        return moved;
    }

    internal void Leave(PilotCallContext context)
    {
        if (tournaments.TravelEnabled && context.Selected)
        {
            Adopt(context);
            space.ForgetTournament(context.Pilot.PilotId, context.Pilot.ShipId, context.Flight.ConnectionIdentity);
        }
    }
}
