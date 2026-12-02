using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Market;

[Injectable]
internal sealed class LoyaltyBlueprintCrateHandler(IPilotLoyaltyBlueprintCrates crates) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "crateService" || method is not ("GetCrateLocation" or "OpenCrate" or "ClaimLootFromCrateStack" or "ClaimLoot"))
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Invalid blueprint crate options.");
        }
        long pilotId = context.Pilot.PilotId;
        try
        {
            switch (method, args)
            {
                case ("GetCrateLocation", [long crate]) when crate > 0:
                    var location = crates.Location(pilotId, crate);
                    return new LoyaltyCrateLocationReply(location);
                case ("OpenCrate", [long crate]) when crate > 0:
                    var opened = crates.Open(pilotId, crate, 1);
                    Publish(context, opened);
                    return new BlueList<LoyaltyCrateBlueprintReply>(
                        opened.Blueprints.Select(item => new LoyaltyCrateBlueprintReply(item.Id, item.TypeId)).ToArray()
                    );
                case ("ClaimLootFromCrateStack", [long crate, long count])
                    when crate > 0 && count is > 0 and <= LoyaltyBlueprintCrateRules.MaximumOpen:
                    var batch = crates.Open(pilotId, crate, (int)count);
                    Publish(context, batch);
                    return new LoyaltyCrateStackReply(batch.Count, (int)count);
                case ("ClaimLoot", [long item, long locationId, long flag])
                    when item > 0 && locationId > 0 && flag is > 0 and <= int.MaxValue:
                    crates.Claim(pilotId, item, locationId, (int)flag);
                    return PilotCallResult.None;
                default:
                    return new PilotCallResult.Failure("Invalid blueprint crate request.");
            }
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static void Publish(PilotCallContext context, LoyaltyCrateOpening opened)
    {
        foreach (var change in opened.Changes)
        {
            InventoryChangesWire.NotifyItemChange(context, change);
        }
    }
}

internal sealed record LoyaltyCrateLocationReply(LoyaltyCrateLocation Location) : BlueModel
{
    public override object ToBlue() => new object?[] { Location.LocationId, Location.FlagId };
}

internal sealed record LoyaltyCrateBlueprintReply(long ItemId, int TypeId) : BlueModel
{
    // Build 3662168 LootItemFromType.is_copy uses a negative quantity for copies.
    public override object ToBlue() => new object?[] { ItemId, TypeId, -1 };
}

internal sealed record LoyaltyCrateStackReply(int Opened, int Requested) : BlueModel
{
    public override object ToBlue() => new object?[] { Opened, Requested };
}
