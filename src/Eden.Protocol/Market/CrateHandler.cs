using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Market;

[Injectable]
internal sealed class CrateHandler(IPilotCrates crates) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            service != "crateService"
            || method is not ("GetCrateLocation" or "PeekInsideFixedCrate" or "OpenCrate" or "ClaimLootFromCrateStack" or "ClaimLoot")
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Invalid crate options.");
        }
        long pilotId = context.Pilot.PilotId;
        try
        {
            switch (method, args)
            {
                case ("GetCrateLocation", [long crate]) when crate > 0:
                    var location = crates.Location(pilotId, crate);
                    return new CrateLocationReply(location);
                case ("PeekInsideFixedCrate", [long crate]) when crate > 0:
                    var contents = crates.PeekFixed(pilotId, crate);
                    return new BlueList<FixedCrateContentReply>(contents.Select(type => new FixedCrateContentReply(type)).ToArray());
                case ("OpenCrate", [long crate]) when crate > 0:
                    var opened = crates.Open(pilotId, crate, 1);
                    Publish(context, opened);
                    return new BlueList<CrateItemReply>(
                        opened
                            .Loot.Select(item => new CrateItemReply(item.Id, item.TypeId, item.BlueprintCopy ? -1 : item.Quantity))
                            .ToArray()
                    );
                case ("ClaimLootFromCrateStack", [long crate, long count]) when crate > 0 && count is > 0 and <= CrateRules.MaximumOpen:
                    var batch = crates.Open(pilotId, crate, (int)count);
                    Publish(context, batch);
                    return new CrateStackReply(batch.Count, (int)count);
                case ("ClaimLoot", [long item, long locationId, long flag])
                    when item > 0 && locationId > 0 && flag is > 0 and <= int.MaxValue:
                    crates.Claim(pilotId, item, locationId, (int)flag);
                    return PilotCallResult.None;
                default:
                    return new PilotCallResult.Failure("Invalid crate request.");
            }
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static void Publish(PilotCallContext context, CrateOpening opened)
    {
        foreach (var change in opened.Changes)
        {
            InventoryChangesWire.NotifyItemChange(context, change);
        }
    }
}

internal sealed record CrateLocationReply(CrateLocation Location) : BlueModel
{
    public override object ToBlue() => new object?[] { Location.LocationId, Location.FlagId };
}

internal sealed record CrateItemReply(long ItemId, int TypeId, int Quantity) : BlueModel
{
    public override object ToBlue() => new object?[] { ItemId, TypeId, Quantity };
}

internal sealed record FixedCrateContentReply(int TypeId) : BlueModel
{
    // Build 3662168 FixedCrateStackController.PeekInsideFixedCrate takes type, quantity, and optional custom data.
    public override object ToBlue() => new object?[] { TypeId, 1, "" };
}

internal sealed record CrateStackReply(int Opened, int Requested) : BlueModel
{
    public override object ToBlue() => new object?[] { Opened, Requested };
}
