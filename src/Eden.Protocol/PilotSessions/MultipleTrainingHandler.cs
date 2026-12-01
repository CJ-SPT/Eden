using Eden.Gameplay.Characters;
using Eden.Gameplay.Redemption;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.Redemption;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class MultipleTrainingHandler(
    IAccountEntitlements entitlements,
    AccountEntitlementMonitor monitor,
    RedemptionHandler redemption
) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (
            service != "userSvc"
            || method
                is not (
                    "GetMultiCharactersTrainingSlots"
                    or "GetUpdatedMultiCharacterTraining"
                    or "InvalidateMultiCharacterTrainingCache"
                    or "ActivateMultiTraining"
                    or "ActivateSoulboundMultiTraining"
                )
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (arguments is not object?[] args)
        {
            return new PilotCallResult.Failure("Invalid Multiple Character Training arguments.");
        }
        try
        {
            switch (method, args)
            {
                case ("GetMultiCharactersTrainingSlots", []) when keywords is not { Count: > 0 }:
                    return new BlueMap<int, long>(monitor.Read(context).ActiveTrainingSlots);
                case ("GetUpdatedMultiCharacterTraining", [bool]) when keywords is not { Count: > 0 }:
                    return Slots(monitor.Read(context));
                case ("InvalidateMultiCharacterTrainingCache", [long account])
                    when account == context.AccountId && keywords is not { Count: > 0 }:
                    monitor.Read(context);
                    return PilotCallResult.None;
                case ("ActivateMultiTraining", [long certificate]) when context.Selected && certificate > 0:
                    var itemRequest = ActivationOptions.Read(keywords, false);
                    monitor.Read(context);
                    var change = entitlements.ActivateTraining(context.AccountId, context.Pilot.PilotId, certificate, itemRequest.Slot);
                    InventoryChangesWire.NotifyItemChange(context, change);
                    return Slots(monitor.Read(context));
                case ("ActivateSoulboundMultiTraining", [long pilot, List<object?> requested]) when pilot > 0:
                    var accountRequest = ActivationOptions.Read(keywords, true);
                    var certificates = requested.Select(ReadCertificate).ToArray();
                    monitor.Read(context);
                    entitlements.ActivateTraining(context.AccountId, pilot, certificates, accountRequest.Slot);
                    redemption.Changed(context);
                    return Slots(monitor.Read(context));
                default:
                    return new PilotCallResult.Failure("Invalid Multiple Character Training request.");
            }
        }
        catch (Exception error) when (error is AccountEntitlementRejected or InvalidDataException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static RedeemSelection ReadCertificate(object? value) =>
        BlueRead.Tuple(value, 2) is [long id, null] && id > 0
            ? new(id, AccountEntitlementRules.AccountBoundTrainingCertificateType)
            : throw new InvalidDataException("Choose an issued personal Multiple Character Training certificate.");

    private static PilotCallResult Slots(AccountEntitlementState state) =>
        new BlueList<TrainingSlot>(state.ActiveTrainingSlots.Select(pair => new TrainingSlot(pair.Key, pair.Value)).ToArray());

    private sealed record ActivationOptions(int? Slot)
    {
        internal static ActivationOptions Read(Dictionary<string, object?>? keywords, bool soulbound)
        {
            int? slot = null;
            foreach (var pair in keywords ?? [])
            {
                switch (pair)
                {
                    case { Key: "trainingID", Value: null }:
                    case { Key: "useHomeStation", Value: bool } when soulbound:
                        break;
                    case { Key: "trainingID", Value: long id }
                        when id is AccountEntitlementRules.FirstPaidTrainingSlot or AccountEntitlementRules.SecondPaidTrainingSlot:
                        slot = (int)id;
                        break;
                    default:
                        throw new InvalidDataException("Invalid Multiple Character Training options.");
                }
            }
            return new(slot);
        }
    }

    private sealed record TrainingSlot(int Id, long Expiry) : BlueModel
    {
        public override object ToBlue() => new object?[] { Id, Expiry };
    }
}
