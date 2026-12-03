using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Ammunition;

[Injectable]
internal sealed class ClearChargesHandler(
    IPilotAmmunition ammunition,
    IPilotInventory inventory,
    IEnumerable<IModuleEffectSource> effects,
    MagazineWire magazines,
    TimeProvider clock
) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        var pilot = context.Pilot;
        if (
            method != "ClearCharges"
            || InventoryHandler.ShipContainer(service, pilot) != pilot.ShipId
            || (context.Roles & (long)PilotRole.GameMasterLow) == 0
        )
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            long flag = BlueRead.PositiveInteger(BlueRead.Tuple(args, 1)[0]);
            if (flag is < (long)InventoryFlag.LowSlot0 or > (long)InventoryFlag.HighSlot7 || keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Choose a fitted module slot.");
            }
            long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
            magazines.Advance(context);
            var activeModules = inventory
                .List(pilot.PilotId, pilot.ShipId)
                .Where(item =>
                    InventoryDefinitions.IsFittedSlot(item.FlagId) && effects.Any(effect => effect.ActiveEffect(pilot, item.Id) is not null)
                )
                .Select(item => item.Id)
                .ToHashSet();
            var changes = ammunition.ClearCharges(pilot.PilotId, pilot.ShipId, (int)flag, activeModules, now);
            magazines.NotifyChanges(context, changes);
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
