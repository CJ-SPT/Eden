using Eden.Gameplay.Corporations;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Corporations;

[Injectable]
internal sealed class CorporationWarAdministrationHandler(ICorporationWarAdministration wars, CorporationWarMonitor monitor)
    : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) is ("corpRegistry" or "warRegistry", "UnBind"))
        {
            if (args.Length != 0 || keywords is { Count: > 0 })
            {
                return new PilotCallResult.Failure("Organization unbind does not accept arguments.");
            }
            context.ReleaseReference(service);
            return PilotCallResult.None;
        }
        if (
            service != "warRegistry"
            || method
                is not (
                    "GMActivateDefender"
                    or "GMDeactivateDefender"
                    or "GMExtendAllyContract"
                    or "GMJoinDefender"
                    or "GMSetDeclareTime"
                    or "GMSetWarFinishTime"
                )
            || (context.Roles & (long)PilotRole.GameMasterLow) == 0
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Unexpected war administration arguments.");
        }

        long pilot = context.Pilot.PilotId;
        try
        {
            long war = BlueRead.PositiveInteger(args.FirstOrDefault());
            monitor.Watch(context);
            switch (method, args)
            {
                case ("GMSetDeclareTime", [_, long time]):
                    wars.SetDeclarationTime(pilot, war, time);
                    break;
                case ("GMSetWarFinishTime", [_, long time]):
                    wars.SetFinishTime(pilot, war, time);
                    break;
                case ("GMJoinDefender", [_, long attacker, long owner]) when OwnerId(attacker) && OwnerId(owner):
                    wars.JoinDefender(pilot, war, (int)attacker, (int)owner);
                    break;
                case ("GMActivateDefender", [_, long ally]) when OwnerId(ally):
                    wars.AdjustAlly(pilot, war, (int)ally, CorporationWarAllyAdjustment.Activate);
                    break;
                case ("GMDeactivateDefender", [_, long ally]) when OwnerId(ally):
                    wars.AdjustAlly(pilot, war, (int)ally, CorporationWarAllyAdjustment.Deactivate);
                    break;
                case ("GMExtendAllyContract", [_, long ally, CorporationWarRules.BillingPeriod]) when OwnerId(ally):
                    wars.AdjustAlly(pilot, war, (int)ally, CorporationWarAllyAdjustment.ExtendOneWeek);
                    break;
                default:
                    return new PilotCallResult.Failure("Choose valid war administration arguments.");
            }
            monitor.Advance(context);
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static bool OwnerId(long id) => id is > 0 and <= int.MaxValue;
}
