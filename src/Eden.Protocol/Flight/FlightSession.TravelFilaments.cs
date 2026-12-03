using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;

namespace Eden.Protocol.Flight;

internal sealed partial class FlightSession
{
    internal ProvingArrival? TakeProvingArrival() => space.TakeProvingArrival(Pilot.ShipId);

    internal TravelFilamentArrival? TakeFilamentArrival() => space.TakeFilamentArrival(Pilot.ShipId);

    internal void RefreshTravelFilaments(IReadOnlyList<StaticSpaceObject> traces) =>
        Scene.RefreshTravelFilaments(
            SceneContext,
            Pilot.Position is { } position
                ? traces.Where(trace => position.DistanceTo(trace.Position) <= NpcEncounterDefinitions.VisibilityRange).ToArray()
                : []
        );
}
