using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Flight;

internal sealed record BallparkFormationReply : BlueModel
{
    private const int SlotCount = 4;
    private const long TemplateRevision = 1;
    private static readonly FleetFormation[] s_types =
    [
        FleetFormation.Sphere,
        FleetFormation.Plane,
        FleetFormation.Wall,
        FleetFormation.Arrow,
    ];
    private static readonly byte[] s_payload = BlueMarshal.Encode(s_types.Select(type => (object?)Layout(type)).ToArray());
    private static readonly int s_checksum = CachedMethodPayload.Checksum(s_payload);

    internal static BallparkFormationReply Standard { get; } = new();

    public override object ToBlue() =>
        new BlueInstance(
            "carbon.common.script.net.objectCaching.CachedMethodCallResult",
            new object?[]
            {
                new Dictionary<string, object?> { ["versionCheck"] = "run", ["proxyCache"] = true },
                s_payload,
                new object?[] { TemplateRevision, s_checksum },
            }
        );

    private static BallparkFormationRow Layout(FleetFormation type)
    {
        var settings = new FleetFormationSettings(type, FleetFormationSettings.DefaultSpacing, FleetFormationSettings.DefaultSize);
        FleetWarpFormation formation = new(settings, new FleetFormationDestination(new(0, 0, 1), SpacePosition.Zero));
        var slots = Enumerable
            .Range(0, SlotCount)
            .Select(slot => formation.MemberDestination(SpacePosition.Zero, SpacePosition.Zero, slot, SlotCount)!.Value.Landing)
            .ToArray();
        return new(type.ToString(), slots);
    }
}

internal sealed record BallparkFormationRow(string Name, IReadOnlyList<SpacePosition> Slots) : BlueModel
{
    public override object ToBlue() =>
        new object?[] { Name, Slots.Select(slot => (object?)new object[] { slot.X, slot.Y, slot.Z }).ToArray() };
}
