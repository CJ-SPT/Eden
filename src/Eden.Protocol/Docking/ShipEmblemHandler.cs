using Eden.Gameplay.Docking;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Gateway;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Docking;

[Injectable]
internal sealed class ShipEmblemHandler(IPilotShipEmblems emblems) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (service != "shipCosmeticsMgr" || method != "GetEnabledCosmetics")
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Choose a ship to inspect its emblems.");
        }
        try
        {
            var args = BlueRead.Tuple(arguments, 1);
            // The native selector requests the empty fitting after clearing session.shipid.
            if (!context.Selected && args[0] is null)
            {
                return BlueEmpty.Dictionary;
            }
            long shipId = BlueRead.PositiveInteger(args[0]);
            long? pilotId = context.Selected ? context.Pilot.PilotId : null;
            return emblems.Read(context.AccountId, pilotId, shipId) is { } fitting
                ? new EnabledShipEmblems(fitting)
                : new PilotCallResult.Failure("That ship is outside this character's access.");
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}

internal sealed record EnabledShipEmblems(ShipEmblemFitting Fitting) : BlueModel
{
    public override object ToBlue() =>
        new BlueMap<int, int>(Fitting.Slots.ToDictionary(slot => slot.Index, slot => (int)slot.Kind)).ToBlue();
}

internal sealed record ShipEmblemChanged(long ShipId, int Slot, ShipEmblemKind? Kind) : PilotNotification("OnShipCosmeticChanged")
{
    public override object?[] Arguments => [ShipId, Slot, (int?)Kind ?? 0];
}

internal sealed record ShipEmblemsChanged(long PilotId, ShipEmblemFitting Fitting) : PilotNotification("OnShipCosmeticsChanged", PilotId)
{
    public override object?[] Arguments => [Fitting.ShipId, new EnabledShipEmblems(Fitting)];
}

[Injectable(InjectionType.Scoped)]
internal sealed class ShipEmblemMonitor(IPilotShipEmblems emblems, ShipLogoGateway gateway) : IDisposable
{
    private ShipLogoGateway.Subscription? _subscription;

    internal void Enter(PilotCallContext context)
    {
        if (_subscription?.ForPilot(context.Pilot.PilotId) == true)
        {
            return;
        }
        Dispose();
        _subscription = gateway.Subscribe(context.AccountId, context.Pilot.PilotId);
    }

    internal void Advance(PilotCallContext context)
    {
        if (_subscription?.Drain() is not { Length: > 0 } changes)
        {
            return;
        }
        foreach (var change in changes)
        {
            context.Notifications.Add(new ShipEmblemChanged(change.ShipId, change.Slot, change.Kind));
        }
        foreach (long shipId in changes.Select(change => change.ShipId).Distinct())
        {
            if (emblems.Read(context.AccountId, context.Pilot.PilotId, shipId) is { } fitting)
            {
                context.Notifications.Add(new ShipEmblemsChanged(context.Pilot.PilotId, fitting));
                context.Flight.RefreshEmblems(fitting);
            }
        }
    }

    public void Dispose()
    {
        _subscription?.Dispose();
        _subscription = null;
    }
}
