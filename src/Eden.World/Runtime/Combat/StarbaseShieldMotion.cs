using Eden.Gameplay.Flight;
using Eden.Gameplay.Structures;

namespace Eden.World.Runtime.Combat;

internal sealed class StarbaseShieldMotion(LiveWorld owner, int system)
{
    private readonly IReadOnlyList<StaticSpaceObject> _fields = owner.StarbaseFields(system);
    private Dictionary<(long Ship, long Field), bool>? _admissions;

    internal IReadOnlyList<ShipMotionResult> Apply(IReadOnlyList<ShipMotion> ships, IReadOnlyList<ShipMotionResult> results)
    {
        if (_fields.Count == 0 && results.All(result => result.Ship.ShieldHarmonic == -1))
        {
            return results;
        }
        var previous = ships.ToDictionary(ship => ship.Id);
        return results.Select(result => Constrain(previous[result.Ship.Id], result)).ToArray();
    }

    internal ShipMotionResult Constrain(ShipMotion prior, ShipMotionResult result) =>
        StarbaseShieldMovement.Constrain(prior, result, _fields, Admits);

    private bool Admits(long shipId, StaticSpaceObject field)
    {
        var admissions = _admissions ??= [];
        var key = (shipId, field.Id);
        if (!admissions.TryGetValue(key, out bool admitted))
        {
            admissions[key] = admitted = owner.StarbaseAdmits(shipId, field.StarbaseForceField!);
        }
        return admitted;
    }
}
