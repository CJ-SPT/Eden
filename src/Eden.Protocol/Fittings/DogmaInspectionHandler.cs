using System.Globalization;
using Eden.Gameplay.Dogma;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Development;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Fittings;

[Injectable]
internal sealed class DogmaInspectionHandler(IPilotDogmaInspection inspection) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "dogmaIM" || method is not ("FullyDescribeAttribute" or "QueryAttributeValue" or "QueryAllAttributesForItem"))
        {
            return PilotCallResult.Unsupported;
        }
        if (!DeveloperItemInspector.CanInspect(context))
        {
            return new PilotCallResult.Failure("Dogma inspection requires a game master or world moderator.");
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Dogma inspection uses positional arguments.");
        }
        var pilot = context.Pilot;
        try
        {
            return (method, args) switch
            {
                ("FullyDescribeAttribute", [var item, var attribute, var reason]) => Describe(
                    pilot.PilotId,
                    pilot.ShipId,
                    ReadItem(item),
                    ReadAttribute(attribute),
                    BlueRead.Text(reason)
                ),
                ("QueryAttributeValue", [var item, var attribute]) => inspection.Value(
                    pilot.PilotId,
                    pilot.ShipId,
                    ReadItem(item),
                    ReadAttribute(attribute)
                ),
                ("QueryAllAttributesForItem", [var item]) => new BlueMap<DogmaAttributeId, double>(
                    inspection.Attributes(pilot.PilotId, pilot.ShipId, ReadItem(item))
                ),
                _ => new PilotCallResult.Failure("Supply the item, attribute, and reason required by this query."),
            };
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure(error is OverflowException ? "Use valid item and attribute identifiers." : error.Message);
        }
    }

    private DogmaDescriptionReply Describe(long pilot, long ship, DogmaInspectionItem item, DogmaAttributeId attribute, string reason) =>
        new(inspection.Describe(pilot, ship, item, attribute), reason);

    private static DogmaAttributeId ReadAttribute(object? value) => (DogmaAttributeId)checked((int)BlueRead.PositiveInteger(value));

    private static DogmaInspectionItem ReadItem(object? value) =>
        value is object?[] charge
            ? new DogmaInspectionItem.Charge(
                BlueRead.PositiveInteger(BlueRead.Tuple(charge, 3)[0]),
                checked((int)BlueRead.PositiveInteger(charge[1])),
                checked((int)BlueRead.PositiveInteger(charge[2]))
            )
            : new DogmaInspectionItem.Item(BlueRead.PositiveInteger(value));
}

internal sealed record DogmaDescriptionReply(DogmaAttributeInspection Inspection, string Reason) : BlueModel
{
    public override object ToBlue()
    {
        // Build 3662168 AttributeInspector indexes the value, original value and graph heading at 2, 3 and 4.
        string stackable = Inspection.Stackable ? "Stackable" : "Not stackable";
        string direction = Inspection.HighIsGood ? "higher" : "lower";
        string[] adjustments =
            Inspection.Value != Inspection.Graph.Root.Value
                ? [$"Fitting rules applied after the graph yield {Number(Inspection.Value)}."]
                : [];
        return new BlueList<string>([
            $"Full description requested for attribute {Inspection.AttributeName} on item {Inspection.ItemName}, reason: {Reason}",
            $"{stackable}, {direction} value is better.",
            $"Value:{Number(Inspection.Value)}",
            $"Original Value:{(Inspection.TypeValue is double value ? Number(value) : "No idea!")}",
            "Attribute modification graph:",
            Describe(Inspection.Graph.Root),
            .. adjustments,
            .. Inspection.Graph.Incoming.Select(modifier => Describe(modifier, "Incoming")),
            .. Inspection.Graph.Outgoing.Select(modifier => Describe(modifier, "Outgoing")),
        ]).ToBlue();
    }

    private static string Describe(DogmaGraphModifier modifier, string direction)
    {
        string sources = string.Join(", ", modifier.Sources.Select(Describe));
        string stacking = modifier.ExemptFromStacking ? " (exempt from stacking)" : string.Empty;
        return $"{direction} level {modifier.Depth}: {modifier.Operation} {Number(modifier.Operand)}{stacking}"
            + $" [{sources}] on {Describe(modifier.Target)}";
    }

    private static string Describe(DogmaGraphAttribute node) =>
        $"item {node.Address.ItemId} attribute {(int)node.Address.AttributeId}, base={Number(node.BaseValue)}, value={Number(node.Value)}";

    private static string Number(double value)
    {
        string number = value.ToString("G12", CultureInfo.InvariantCulture);
        return number.Contains('.') || number.Contains('E') ? number.Replace('E', 'e') : number + ".0";
    }
}
