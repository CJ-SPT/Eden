using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Structures;

[Injectable]
internal sealed class MetenoxHandler(IMetenoxHarvesting harvesting) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "autoMoonMining" || method is not ("RequestMiningDetails" or "RequestMiningCycleOutput"))
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (args.Length != 2 || keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Choose a solar system and Metenox structure.");
            }
            int system = checked((int)BlueRead.PositiveInteger(args[0]));
            long structure = BlueRead.PositiveInteger(args[1]);
            var harvest = harvesting.Read(context.Pilot.PilotId, structure, system);
            return method == "RequestMiningDetails" ? new MetenoxMiningDetailsReply(harvest) : Amounts(harvest.CycleOutput);
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static BlueMap<long, long> Amounts(IReadOnlyDictionary<int, int> items) =>
        new(items.ToDictionary(pair => (long)pair.Key, pair => (long)pair.Value));
}

internal sealed record MetenoxMiningDetailsReply(MetenoxHarvest Harvest) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["moonID"] = (long)Harvest.MoonId,
            ["nextHarvestTime"] = Harvest.NextHarvestAt,
            ["availableFuel"] = Amounts(Harvest.AvailableFuel).ToBlue(),
            ["outputMaterials"] = Amounts(Harvest.OutputMaterials).ToBlue(),
            ["remainingOutputBayCapacity"] = Math.Max(0, Harvest.OutputCapacity - Harvest.OutputUsed),
        };

    private static BlueMap<long, long> Amounts(IReadOnlyDictionary<int, long> items) =>
        new(items.ToDictionary(pair => (long)pair.Key, pair => pair.Value));
}
