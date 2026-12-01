using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Characters;

[Injectable]
internal sealed class CharacterAppearanceHandler(ICharacterAppearance appearance, ICharacterPortraits portraits) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        try
        {
            return (service, method) switch
            {
                ("charMgr", "GetPaperdollState") => args is [] && keywords is not { Count: > 0 }
                    ? (int)appearance.State(context.AccountId, context.Pilot.PilotId)
                    : new PilotCallResult.Failure("Paperdoll state does not accept arguments."),
                ("userSvc", "ActivateCharacterReSculpt") => ActivateResculpt(context, args, keywords),
                ("charUnboundMgr", "UpdateCharacterGender") => SetGender(context, args, keywords),
                ("charUnboundMgr", "UpdateCharacterBloodline") => ConfirmBloodline(context, args, keywords),
                ("paperDollServer", "UpdateExistingCharacterFull") => Save(
                    context,
                    CharacterAppearanceSaveRequest.Read(args, keywords, true)
                ),
                ("paperDollServer", "UpdateExistingCharacterLimited") => Save(
                    context,
                    CharacterAppearanceSaveRequest.Read(args, keywords, false)
                ),
                _ => PilotCallResult.Unsupported,
            };
        }
        catch (CharacterApparelUnavailable error)
        {
            return new PilotCallResult.NamedFailure(
                "ItemNotAtStation",
                new BlueMap<string, long>(new Dictionary<string, long> { ["item"] = error.TypeId })
            );
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static PilotCallResult ConfirmBloodline(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords) =>
        context.Pilot.Position is null
        && args is [long characterId, long bloodline]
        && characterId == context.Pilot.PilotId
        && bloodline == context.Pilot.Profile.BloodlineId
        && keywords is not { Count: > 0 }
            ? PilotCallResult.None
            : new PilotCallResult.Failure("The selected character keeps their existing bloodline.");

    private PilotCallResult ActivateResculpt(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (args is not [long and > 0 and var itemId] || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Supply one body resculpt certificate item ID.");
        }
        if (appearance.ActivateResculpt(context.AccountId, context.Pilot.PilotId, itemId) is { } change)
        {
            InventoryChangesWire.NotifyItemChange(context, change);
        }
        context.Notifications.Add(new PaperdollStateChanged());
        return true;
    }

    private PilotCallResult SetGender(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (
            args is not [long characterId, long and (0 or 1) and var gender]
            || characterId != context.Pilot.PilotId
            || keywords is { Count: > 0 }
        )
        {
            return new PilotCallResult.Failure("Choose a valid body gender for the selected character.");
        }
        if (
            context.Pilot.Position is not null
            || (
                gender != context.Pilot.Profile.GenderId
                && appearance.State(context.AccountId, characterId) != CharacterAppearanceState.Resculpt
            )
        )
        {
            return new PilotCallResult.Failure("Dock and activate a body resculpt certificate before changing your character's body.");
        }
        // The native client calls this immediately before the full appearance save.
        context.PendingResculptGender = (int)gender;
        return PilotCallResult.None;
    }

    private PilotCallResult Save(PilotCallContext context, CharacterAppearanceSaveRequest request)
    {
        long pilotId = context.Pilot.PilotId;
        if (request.CharacterId != pilotId)
        {
            return new PilotCallResult.Failure("Choose the selected character's appearance.");
        }
        var previous = request.Full ? null : portraits.Read([pilotId]).SingleOrDefault();
        int gender = appearance.Save(context.AccountId, pilotId, request.Edit(previous, context.PendingResculptGender));
        context.PendingResculptGender = null;
        if (gender != context.Pilot.Profile.GenderId)
        {
            context.Flight.UpdateGender(gender);
        }
        if (request.Full)
        {
            context.Notifications.Add(new PaperdollStateChanged());
        }
        return PilotCallResult.None;
    }
}

internal sealed record PaperdollStateChanged() : PilotNotification("OnCharacterHandler")
{
    public override object?[] Arguments => [];
}
