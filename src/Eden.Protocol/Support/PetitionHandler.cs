using System.Globalization;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Support;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Support;

[Injectable]
internal sealed class PetitionHandler(IPetitions petitions, IPilotLookup pilots, IUniversalSearch search, PetitionNotices notices)
    : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (service != "petitioner" || arguments is not object?[] args)
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 } && (method != "CreatePetition" || keywords.Keys.Any(key => key is not ("chatLog" or "combatLog"))))
        {
            return new PilotCallResult.Failure("Unexpected petition arguments.");
        }
        PetitionActor actor = new(context.AccountId, context.Selected ? context.Pilot.PilotId : null, Staff(context.Roles));
        try
        {
            switch (method, args)
            {
                // Eden's support form uses the local petition service for every hosted language.
                case ("IsZendeskSwapEnabled" or "IsZendeskEnabled" or "IsSerenity", []):
                    return false;
                case ("HasOpenTickets", []):
                    return petitions.HasOpen(actor);
                case ("GetCategories", []):
                    return LocalPetitionCategories.Categories;
                case ("GetCategoryHierarchicalInfo", []):
                    return LocalPetitionCategories.Hierarchy;
                case ("GetUserCatalogCountry", []):
                    // Local categories carry no country-dependent billing redirects.
                    return "";
                case ("GetCategoryProperties", [long category]):
                    return new BlueList<int>([PropertyId(Category(category))]);
                case ("PropertyPopulationInfo", [var name, var pilot]) when BlueRead.Text(name) == "UserCharacters":
                    if (
                        pilot is not null
                        && !pilots.ListPilots(actor.AccountId).Any(candidate => candidate.PilotId == PilotId(pilot, actor))
                    )
                    {
                        throw new InvalidDataException("Choose a character on the authenticated account.");
                    }
                    return new BlueList<PetitionPickerRow>(
                        pilots
                            .ListPilots(actor.AccountId)
                            .Select(candidate => new PetitionPickerRow(candidate.PilotId, candidate.Name, LabelFirst: false))
                            .ToArray()
                    );
                case ("GetClientPickerInfo", [var query, var name]) when BlueRead.Text(name) == "Character":
                    var matches = search.SearchEntries(new(BlueRead.Text(query), [SearchCategory.Character], HideNpc: true));
                    return new BlueList<PetitionPickerRow>(
                        matches
                            .Take(25)
                            .Select(candidate => new PetitionPickerRow(candidate.Id, candidate.Name, LabelFirst: true))
                            .ToArray()
                    );
                case ("MayPetition", [long category, var pilot]):
                    _ = Category(category);
                    return petitions.MayFile(actor, PilotId(pilot, actor)) ? 1 : -4;
                case ("CreatePetition", [var subject, var text, long category, _, var pilot, ..]) when args.Length is 5 or 8:
                    var selectedCategory = Category(category);
                    var property = ReadProperty(actor, selectedCategory, args.Length == 8 ? args[7] : null);
                    petitions.File(
                        actor,
                        new(PilotId(pilot, actor), selectedCategory, BlueRead.Text(subject), BlueRead.Text(text), property)
                    );
                    return true;
                case ("GetMyPetitionsEx", []):
                    return Rows(petitions.Mine(actor));
                case ("GetQueues", []) when actor.PilotId.HasValue && actor.Staff != PetitionStaff.None:
                    return new BlueList<PetitionQueueRow>(
                        actor.Staff == PetitionStaff.Senior
                            ? [new(PetitionQueue.General, "Eden support"), new(PetitionQueue.Escalated, "Escalated")]
                            : [new(PetitionQueue.General, "Eden support")]
                    );
                case ("GetQueues", []):
                    return new PilotCallResult.Failure("The petition queues require a support character.");
                case ("GetPetitionQueue", [long queue]) when queue is (long)PetitionQueue.General or (long)PetitionQueue.Escalated:
                    return Rows(petitions.Queue(actor, (PetitionQueue)queue));
                case ("GetClaimedPetitions", []):
                    return Rows(petitions.Claimed(actor));
                case ("GetPetitionMessages", [long id and > 0]):
                    return Messages(petitions.Messages(actor, id));
                case ("GetUnreadMessages", []):
                    return Messages(petitions.Unread(actor));
                case ("GetLog", [long id and > 0]):
                    return new BlueList<PetitionLogRow>(petitions.Log(actor, id).Select(log => new PetitionLogRow(log)).ToArray());
                case ("MarkAsRead", [long id and > 0]):
                    petitions.MarkRead(actor, id);
                    return PilotCallResult.None;
                case ("ClaimPetition", [long id and > 0]):
                    return Change(actor, id, PetitionAction.Claim) ? 1 : 0;
                case ("CancelPetition" or "DeletePetition" or "UnClaimPetition" or "ClosePetition", [long id and > 0]):
                    Change(
                        actor,
                        id,
                        method switch
                        {
                            "CancelPetition" => PetitionAction.Cancel,
                            "DeletePetition" => PetitionAction.Delete,
                            "UnClaimPetition" => PetitionAction.Unclaim,
                            _ => PetitionAction.Close,
                        }
                    );
                    return PilotCallResult.None;
                case ("EscalatePetition", [long id and > 0, (long)PetitionQueue.Escalated]):
                    Change(actor, id, PetitionAction.Escalate);
                    return PilotCallResult.None;
                case ("PetitionerChat", [long id and > 0, var message]):
                    petitions.Send(actor, id, BlueRead.Text(message), staff: false, comment: false);
                    return PilotCallResult.None;
                case ("PetitioneeChat", [long id and > 0, var message, ..]) when args.Length == 2 || args is [_, _, bool or 0L or 1L]:
                    var posted = petitions.Send(
                        actor,
                        id,
                        BlueRead.Text(message),
                        staff: true,
                        comment: args.ElementAtOrDefault(2) is true or 1L
                    );
                    var latest = posted.Content.Messages[^1];
                    if (!latest.Comment)
                    {
                        notices.Publish(posted.OwnerAccountId, new PetitionReplyNotice(latest));
                    }
                    return PilotCallResult.None;
                case (
                    "AddPetitionRating"
                        or "UpdatePetitionRating",
                    [long id and > 0, long response, long helpfulness, long attitude, var comment, ..]
                ) when args.Length == (method == "AddPetitionRating" ? 6 : 5):
                    petitions.Rate(
                        actor,
                        id,
                        new(Score(response), Score(helpfulness), Score(attitude), BlueRead.Text(comment), 0),
                        update: method == "UpdatePetitionRating"
                    );
                    return PilotCallResult.None;
                default:
                    return PilotCallResult.Unsupported;
            }
        }
        catch (InvalidDataException error)
        {
            // Preserve the named error used by the reply window for closed threads.
            if (error.Message == "The petition is closed.")
            {
                return new PilotCallResult.NamedFailure("PetitionClosed", BlueEmpty.Dictionary);
            }
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private bool Change(PetitionActor actor, long id, PetitionAction action)
    {
        if (petitions.Change(actor, id, action) is not { } ticket)
        {
            return false;
        }
        if (action == PetitionAction.Close)
        {
            notices.Publish(ticket.OwnerAccountId, new PetitionClosedNotice(id));
        }
        else if (action is PetitionAction.Claim or PetitionAction.Unclaim or PetitionAction.Escalate)
        {
            notices.Publish(ticket.OwnerAccountId, new PetitionAssignedNotice(id, ticket.AssigneeId));
        }
        return true;
    }

    private PetitionProperty? ReadProperty(PetitionActor actor, PetitionCategory category, object? raw)
    {
        if (raw is null or List<object?> { Count: 0 })
        {
            if (category == PetitionCategory.Gameplay)
            {
                return null;
            }
            throw new InvalidDataException("Choose an owned character for the account petition.");
        }
        if (
            raw is not List<object?> { Count: 1 } rows
            || rows[0] is not List<object?> { Count: 2 } property
            || !Equals(property[0], (long)PropertyId(category))
        )
        {
            throw new InvalidDataException("Invalid petition form property.");
        }
        var value = property[1];
        if (category == PetitionCategory.Gameplay && (value is null || value is string or byte[] && BlueRead.Text(value).Length == 0))
        {
            return null;
        }
        long id =
            value is long integer ? integer
            : long.TryParse(BlueRead.Text(value), NumberStyles.None, CultureInfo.InvariantCulture, out long parsed) ? parsed
            : 0;
        string? name =
            category == PetitionCategory.Account
                ? pilots.ListPilots(actor.AccountId).FirstOrDefault(candidate => candidate.PilotId == id)?.Name
                : search.Owners([id]).FirstOrDefault(candidate => candidate is { Category: SearchCategory.Character, IsNpc: false })?.Name;
        return name is not null
            ? new(
                category == PetitionCategory.Account
                    ? LocalPetitionCategories.OwnedCharacterLabel
                    : LocalPetitionCategories.CharacterPickerLabel,
                name
            )
            : throw new InvalidDataException("Choose a valid character in the petition form.");
    }

    private static int PropertyId(PetitionCategory category) =>
        category == PetitionCategory.Account ? LocalPetitionCategories.OwnedCharacter : LocalPetitionCategories.CharacterPicker;

    private static PetitionCategory Category(long value) =>
        value switch
        {
            (long)PetitionCategory.Gameplay => PetitionCategory.Gameplay,
            (long)PetitionCategory.Account => PetitionCategory.Account,
            _ => throw new InvalidDataException("Choose a supported petition category."),
        };

    private static long PilotId(object? value, PetitionActor actor) =>
        value switch
        {
            long and > 0 and var id => id,
            null when actor.PilotId is long current => current,
            _ => throw new InvalidDataException("Choose a character before filing a petition."),
        };

    private static PetitionStaff Staff(long roles) =>
        (roles & (long)PilotRole.GameMasterHigh) != 0 ? PetitionStaff.Senior
        : (roles & (long)PilotRole.GameMasterLow) != 0 ? PetitionStaff.Support
        : PetitionStaff.None;

    private static int Score(long value) =>
        value is >= 0 and <= 100 ? (int)value : throw new InvalidDataException("Invalid petition rating.");

    private static BlueList<PetitionRow> Rows(IReadOnlyList<SupportPetition> values) =>
        new(values.Select(row => new PetitionRow(row)).ToArray());

    private static BlueList<PetitionMessageRow> Messages(IReadOnlyList<PetitionMessage> values) =>
        new(values.Select(row => new PetitionMessageRow(row)).ToArray());
}
