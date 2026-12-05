using System.Linq;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Market;
using Eden.Gameplay.Skills;
using Eden.Infrastructure.Operations;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Characters;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class CharacterSelectionHandler(
    IPilotLookup pilots,
    ICharacterCreation creation,
    ICharacterNameSuggestion nameSuggestion,
    ICharacterDeletion deletion,
    IPilotSkillReader skills,
    IPilotTraining training,
    IPilotWalletReader wallet,
    ICharacterAppearance appearance,
    IAccountEntitlements entitlements,
    TimeProvider clock,
    IGroupedLogins? groupedLogins = null
) : IPilotCallHandler
{
    private const string GroupAdmissionFailure = "Concurrent login in this account group requires Omega on every participating account.";

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (service == "charUnboundMgr" && method == "SelectCharacterID")
        {
            var id = arguments is object?[] { Length: > 0 } args ? args[0] : keywords?.GetValueOrDefault("charID");
            context.Roster = pilots.ListPilots(context.AccountId);
            if (context.Selected || context.Roster.FirstOrDefault(p => Equals(p.PilotId, id)) is not { } selected)
            {
                return new PilotCallResult.Failure("Unknown pilot for this account");
            }
            if (deletion.Read(context.AccountId, selected.PilotId) is not null)
            {
                return new PilotCallResult.Failure("Cancel biomass preparation before selecting this pilot.");
            }
            if (groupedLogins?.Admit(context.AccountId, context.SessionId) == false)
            {
                return new PilotCallResult.Failure(GroupAdmissionFailure);
            }
            context.Select(selected);
            return PilotCallResult.None;
        }
        if (service == "charUnboundMgr" && method is "PrepareCharacterForDelete" or "CancelCharacterDeletePrepare" or "DeleteCharacter")
        {
            return DeleteCharacter(context, method, arguments, keywords);
        }
        if (service == "charUnboundMgr" && method == "CreateCharacterWithDoll" && !context.Selected)
        {
            if (
                arguments is not object?[] { Length: 10 } fields
                || fields[0] is not (byte[] or string)
                || fields[8] is not null
                || fields[9] is not null
                || new[] { 1, 2, 3, 4, 7 }.Any(i => fields[i] is not long number || number < 0 || number > int.MaxValue)
            )
            {
                return new PilotCallResult.Failure("Invalid character creation arguments");
            }
            int Number(int index) => (int)(long)fields[index]!;
            try
            {
                NewCharacter character = new(
                    BlueMarshal.Text(fields[0]),
                    Number(1),
                    Number(2),
                    Number(3),
                    Number(4),
                    AvatarWire.Encode(fields[5]),
                    AvatarWire.Encode(fields[6]),
                    Number(7)
                );
                if (groupedLogins?.Admit(context.AccountId, context.SessionId) == false)
                {
                    return new PilotCallResult.Failure(GroupAdmissionFailure);
                }
                long id = creation.Create(context.AccountId, character);
                context.Roster = pilots.ListPilots(context.AccountId);
                return id;
            }
            catch (InvalidDataException error)
            {
                return new PilotCallResult.Failure(error.Message);
            }
        }
        return (service, method) switch
        {
            ("charUnboundMgr", "GetNumCharacters") => arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 }
                ? pilots.CountPilots(context.AccountId)
                : new PilotCallResult.Failure("Character count does not accept arguments."),
            ("charUnboundMgr", "GetCharacterInfo") when !context.Selected => arguments is object?[] { Length: 0 }
            && keywords is not { Count: > 0 }
                ? new AccountCharacterRoster(pilots.ListPilots(context.AccountId))
                : new PilotCallResult.Failure("Account character information does not accept arguments."),
            ("charUnboundMgr", "GetCharacterSelectionData") => CharacterSelection(context),
            // ccSvc._QAPickStarterSystem skips its optional QA override when the server offers no systems.
            ("charUnboundMgr", "GetQAStarterSystemIDs") when (context.Roles & (long)PilotRole.QualityAssurance) != 0 => BlueEmpty.List,
            ("charUnboundMgr", "ValidateNameEx") when arguments is object?[] { Length: > 0 } name && name[0] is byte[] or string =>
                CharacterNameWire.Code(creation.ValidateName(BlueMarshal.Text(name[0]))),
            ("charUnboundMgr", "GetCohortsForUser") => BlueEmpty.List,
            ("charUnboundMgr", "GetSuggestedNames") when arguments is object?[] { Length: >= 2 } fields
                && fields[0] is long bloodline && fields[1] is long gender
                => new BlueList<string>(
                    nameSuggestion.SuggestNames(
                        checked((int)bloodline),
                        checked((int)gender),
                        fields.Length > 2 && fields[2] is long faction ? checked((int?)faction) : null,
                        fields.Length > 3 && fields[3] is long requested ? checked((int)requested) : 5
                    )
                ),
            // GetValidRandomName receives the player's chosen bloodlineID from the client
            // (the compiled client sends it as the sole positional argument). The server
            // stores it in the session context and derives faction from the bloodline's
            // corporation so suggestions are faction- and bloodline-appropriate.
            ("charUnboundMgr", "GetValidRandomName") when arguments is object?[] { Length: > 0 } args
                && args[0] is long bloodline
                => SuggestValidRandomName(context, checked((int)bloodline)),
            // Backward-compatible fallback: no parameters → legacy random name.
            ("charUnboundMgr", "GetValidRandomName") => $"Eden {Guid.NewGuid().ToString("N")[..8]}",
            // CharacterSelection._HandleSubscriptionDowngradeStatus tests reply truthiness.
            ("charUnboundMgr", "GetCharOmegaDowngradeStatus") => arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 }
                ? entitlements.Read(context.AccountId).OmegaLapsed
                : new PilotCallResult.Failure("Omega downgrade status does not accept arguments."),
            ("charUnboundMgr", "GetCharacterLockType") => PilotCallResult.None,
            _ => PilotCallResult.Unsupported,
        };
    }

    private PilotCallResult DeleteCharacter(
        PilotCallContext context,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (
            context.Selected
            || arguments is not object?[] { Length: 1 } args
            || args[0] is not long id
            || id <= 0
            || keywords is { Count: > 0 }
        )
        {
            return new PilotCallResult.Failure("Biomass requires one owned character ID at character selection.");
        }
        try
        {
            if (method == "PrepareCharacterForDelete")
            {
                return deletion.Prepare(context.AccountId, id);
            }
            if (method == "CancelCharacterDeletePrepare")
            {
                deletion.Cancel(context.AccountId, id);
            }
            else
            {
                deletion.Delete(context.AccountId, id);
            }
            context.Roster = pilots.ListPilots(context.AccountId);
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private CharacterSelectionReply CharacterSelection(PilotCallContext context)
    {
        context.Roster = pilots.ListPilots(context.AccountId);
        return new(context.Account, context.Roster.Select(p => Card(context.AccountId, p)).ToArray());
    }

    private CharacterSelectionCard Card(long accountId, DockedPilot pilot)
    {
        var queue = training.Advance(pilot.PilotId).Queue;
        var head = queue.FirstOrDefault();
        var active = head?.StartTime is not null ? head : null;
        long points =
            skills.ReadSkills(pilot.PilotId).Sum(skill => skill.Points)
            + (active is null ? 0 : active.PointsAt(clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()) - active.StartPoints);
        return new(
            pilot,
            points,
            active,
            queue.LastOrDefault()?.EndTime,
            wallet.Balance(pilot.PilotId),
            deletion.Read(accountId, pilot.PilotId)?.ReadyAt,
            appearance.State(accountId, pilot.PilotId)
        );
    }

    private PilotCallResult SuggestValidRandomName(PilotCallContext context, int bloodlineId)
    {
        // Persist the chosen bloodline so later CreateCharacterWithDoll processing can see it.
        context.PendingBloodlineId = bloodlineId;
        // Gender is not sent by GetValidRandomName; pass null so agents of either gender qualify.
        var suggestions = nameSuggestion.SuggestNames(bloodlineId, null, null, 5);
        // The compiled client expects GetValidRandomName to return a single name string,
        // not a list. Pick one random suggestion so repeated clicks vary the result.
        var suggestion = suggestions.Count > 0
            ? suggestions[Random.Shared.Next(suggestions.Count)]
            : $"Eden {Guid.NewGuid().ToString("N")[..8]}";
        return suggestion;
    }
}
