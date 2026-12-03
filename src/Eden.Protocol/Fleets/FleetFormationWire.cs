using Eden.Gameplay.Fleets;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Fleets;

internal static class FleetFormationWire
{
    internal static FleetFormationSettings? Read(object? value)
    {
        if (value is null)
        {
            return null;
        }
        var fields = BlueRead.Fields(value);
        // Michelle.SetFleetFormationSettings supplies the enum and two distances in metres.
        if (
            fields.Count != 3
            || fields.GetValueOrDefault("formationType") is not long type
            || type is < (long)FleetFormation.Point or > (long)FleetFormation.Relative
            || fields.GetValueOrDefault("formationSpacing") is not long spacing
            || spacing is <= 0 or > int.MaxValue
            || fields.GetValueOrDefault("formationSize") is not long size
            || size is <= 0 or > int.MaxValue
        )
        {
            throw new InvalidDataException("Choose a valid fleet formation, size and spacing.");
        }
        return type == (long)FleetFormation.Point ? null : new((FleetFormation)type, (int)spacing, (int)size);
    }
}
