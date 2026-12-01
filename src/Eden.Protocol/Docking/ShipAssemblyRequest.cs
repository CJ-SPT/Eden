using Eden.Protocol.Serialization;

namespace Eden.Protocol.Docking;

internal sealed record ShipAssemblyRequest(IReadOnlyList<long> Items, string? Name, IReadOnlyList<long> Subsystems, bool Single)
{
    internal static ShipAssemblyRequest Read(object?[] args, Dictionary<string, object?>? keywords)
    {
        // The pinned modular assembly prompt passes one hull ID and a list of subsystem item IDs.
        long[] subsystems = keywords?.GetValueOrDefault("subSystems") switch
        {
            null => [],
            List<object?> values => BlueRead.PositiveIds(values, "subsystem IDs"),
            _ => throw new InvalidDataException("Invalid subsystem selection."),
        };
        string? name = keywords?.GetValueOrDefault("name") switch
        {
            null => null,
            string or byte[] => BlueMarshal.Text(keywords!["name"]),
            _ => throw new InvalidDataException("Invalid ship name."),
        };
        return args switch
        {
            [long ship] when subsystems.Length > 0 => new([BlueRead.PositiveInteger(ship)], name, subsystems, true),
            [List<object?> items] when subsystems.Length == 0 => new(BlueRead.PositiveIds(items, "ship IDs"), name, subsystems, false),
            _ => throw new InvalidDataException("Invalid ship assembly request."),
        };
    }
}
