using System.Collections.Immutable;
using System.Text.Json;
using Eden.Data.World.Support;
using Eden.Gameplay.Support;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Support;

[Injectable(InjectionType.Singleton)]
internal sealed class PetitionStore(WorldDatabase database, TimeProvider clock) : IPetitions
{
    // Build 3662168 appConst.maxPetitionsPerDay and the native form lengths.
    private const int PetitionsPerDay = 2;
    private const int SubjectLength = 200;
    private const int PetitionLength = 10_000;
    private const int ReplyLength = 1_000;
    private const int MaximumThreadMessages = 100;
    private const int MaximumThreadEvents = 250;
    private const int PageSize = 250;

    private ResidentEconomy Economy =>
        LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidDataException("Petitions require the resident world.");

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public bool MayFile(PetitionActor actor, long pilotId) =>
        Economy.Inspect(world =>
            world.Pilots.Find(pilotId)?.AccountId == actor.AccountId && Recent(world, actor.AccountId, Now).Count() < PetitionsPerDay
        );

    public SupportPetition File(PetitionActor actor, PetitionDraft draft)
    {
        if (!Enum.IsDefined(draft.Category) || !ValidText(draft.Subject, SubjectLength) || !ValidText(draft.Text, PetitionLength))
        {
            throw new InvalidDataException("Enter a subject and description for a supported petition category.");
        }
        using var action = Economy.Begin(TransactionParticipants.None);
        if (action.Pilots.Find(draft.PilotId)?.AccountId != actor.AccountId)
        {
            throw new InvalidDataException("Choose a character on the authenticated account.");
        }
        long now = Now;
        var recent = Recent(action, actor.AccountId, now).ToArray();
        foreach (var prior in recent.Where(row => row.PetitionerId == draft.PilotId && row.Status == (int)PetitionStatus.Open))
        {
            var snapshot = Read(prior);
            if (
                snapshot.Content is { } content
                && content.Category == draft.Category
                && content.Subject == draft.Subject
                && content.Text == draft.Text
                && content.Property == draft.Property
            )
            {
                return snapshot;
            }
        }
        if (recent.Length >= PetitionsPerDay)
        {
            throw new InvalidDataException("This account has reached the daily petition limit.");
        }
        PetitionContent filed = new(
            draft.Category,
            draft.Subject,
            draft.Text,
            draft.Property,
            [],
            [new(PetitionEvent.Created, draft.PilotId, now)]
        );
        SavedSupportPetition row = new()
        {
            Id = action.Next("WorldSupportPetition"),
            OwnerAccountId = actor.AccountId,
            PetitionerId = draft.PilotId,
            Queue = (int)PetitionQueue.General,
            Status = (int)PetitionStatus.Open,
            CreatedAt = now,
            ModifiedAt = now,
            Content = JsonSerializer.Serialize(filed),
        };
        action.Add(row);
        action.Commit();
        return Read(row);
    }

    public IReadOnlyList<SupportPetition> Mine(PetitionActor actor) =>
        Economy.Inspect(world =>
            Mine(world, actor.AccountId)
                .Where(row => row.Status != (int)PetitionStatus.Deleted)
                .OrderByDescending(row => row.ModifiedAt)
                .Take(PageSize)
                .AsEnumerable()
                .Select(Read)
                .ToArray()
        );

    public bool HasOpen(PetitionActor actor) =>
        Economy.Inspect(world => Mine(world, actor.AccountId).Any(row => row.Status == (int)PetitionStatus.Open));

    public IReadOnlyList<SupportPetition> Queue(PetitionActor actor, PetitionQueue queue)
    {
        RequireStaff(actor, queue);
        return Economy.Inspect(world =>
            world
                .Filter<SavedSupportPetition>(row =>
                    row.Status == (int)PetitionStatus.Open && row.AssigneeId == null && row.Queue == (int)queue
                )
                .OrderBy(row => row.CreatedAt)
                .Take(PageSize)
                .AsEnumerable()
                .Select(Read)
                .ToArray()
        );
    }

    public IReadOnlyList<SupportPetition> Claimed(PetitionActor actor)
    {
        long staff = RequireStaff(actor, PetitionQueue.General);
        return Economy.Inspect(world =>
            world
                .Filter<SavedSupportPetition>(row => row.AssigneeId == staff && row.Status == (int)PetitionStatus.Open)
                .OrderBy(row => row.CreatedAt)
                .Take(PageSize)
                .AsEnumerable()
                .Select(Read)
                .ToArray()
        );
    }

    public IReadOnlyList<PetitionMessage> Messages(PetitionActor actor, long id) =>
        Economy.Inspect(world =>
        {
            var row = RequireVisible(world, actor, id);
            return Read(row)
                .Content.Messages.Where(message => !message.Comment || row.OwnerAccountId != actor.AccountId)
                .OrderByDescending(message => message.Id)
                .ToArray();
        });

    public IReadOnlyList<PetitionLog> Log(PetitionActor actor, long id) =>
        Economy.Inspect(world =>
        {
            var row = RequireVisible(world, actor, id);
            RequireStaff(actor, (PetitionQueue)row.Queue);
            if (row.OwnerAccountId == actor.AccountId)
            {
                throw CannotRead();
            }
            return Read(row).Content.Log.Reverse().ToArray();
        });

    public IReadOnlyList<PetitionMessage> Unread(PetitionActor actor) =>
        Economy.Inspect(world =>
            Mine(world, actor.AccountId)
                .Where(row => row.Status != (int)PetitionStatus.Deleted)
                .AsEnumerable()
                .SelectMany(row => Read(row).Content.Messages)
                .Where(message => message is { Staff: true, Comment: false, Read: false })
                .OrderByDescending(message => message.Id)
                .Take(PageSize)
                .ToArray()
        );

    public void MarkRead(PetitionActor actor, long messageId)
    {
        using var action = Economy.Begin(TransactionParticipants.None);
        foreach (var row in Mine(action, actor.AccountId).Where(row => row.Status != (int)PetitionStatus.Deleted))
        {
            var content = Read(row).Content;
            var message = content.Messages.FirstOrDefault(message => message.Id == messageId && message is { Staff: true, Comment: false });
            if (message is { Read: false })
            {
                row.Content = JsonSerializer.Serialize(
                    content with
                    {
                        Messages = content.Messages.Replace(message, message with { Read = true }),
                    }
                );
                action.Commit();
                return;
            }
        }
    }

    public SupportPetition? Change(PetitionActor actor, long id, PetitionAction operation)
    {
        using var action = Economy.Begin(TransactionParticipants.None);
        var row = RequireVisible(action, actor, id);
        var status = (PetitionStatus)row.Status;
        long pilot = row.PetitionerId;
        PetitionEvent recorded;
        switch (operation)
        {
            case PetitionAction.Cancel
                when row.OwnerAccountId == actor.AccountId && status == PetitionStatus.Open && row.AssigneeId is null:
                row.Status = (int)PetitionStatus.Cancelled;
                recorded = PetitionEvent.Cancelled;
                break;
            case PetitionAction.Delete
                when row.OwnerAccountId == actor.AccountId && status is PetitionStatus.Closed or PetitionStatus.Cancelled:
                row.Status = (int)PetitionStatus.Deleted;
                recorded = PetitionEvent.Deleted;
                break;
            case PetitionAction.Claim:
                pilot = RequireOtherStaff(actor, row);
                if (status != PetitionStatus.Open || row.AssigneeId is not null)
                {
                    return null;
                }
                row.AssigneeId = pilot;
                recorded = PetitionEvent.Claimed;
                break;
            case PetitionAction.Unclaim or PetitionAction.Escalate or PetitionAction.Close:
                pilot = RequireAssignedStaff(actor, row);
                if (operation == PetitionAction.Close)
                {
                    row.Status = (int)PetitionStatus.Closed;
                    recorded = PetitionEvent.Closed;
                }
                else if (operation == PetitionAction.Escalate && row.Queue == (int)PetitionQueue.General)
                {
                    row.AssigneeId = null;
                    row.Queue = (int)PetitionQueue.Escalated;
                    recorded = PetitionEvent.Escalated;
                }
                else if (operation == PetitionAction.Unclaim)
                {
                    row.AssigneeId = null;
                    recorded = PetitionEvent.Unclaimed;
                }
                else
                {
                    throw new InvalidDataException("This petition is already escalated.");
                }
                break;
            default:
                throw new InvalidDataException("The petition is unavailable for this action.");
        }
        Write(row, Read(row).Content, new(recorded, pilot, Now));
        action.Commit();
        return Read(row);
    }

    public SupportPetition Send(PetitionActor actor, long id, string text, bool staff, bool comment)
    {
        if (!ValidText(text, ReplyLength) || comment && !staff)
        {
            throw new InvalidDataException("Enter a valid petition reply.");
        }
        using var action = Economy.Begin(TransactionParticipants.None);
        var row = RequireVisible(action, actor, id);
        if (row.Status != (int)PetitionStatus.Open)
        {
            throw new InvalidDataException("The petition is closed.");
        }
        if (!staff && row.OwnerAccountId != actor.AccountId)
        {
            throw CannotRead();
        }
        long sender = staff ? RequireAssignedStaff(actor, row) : row.PetitionerId;
        long now = Now;
        var content = Read(row).Content;
        if (content.Messages.Length >= MaximumThreadMessages)
        {
            throw new InvalidDataException("The petition has reached its reply limit.");
        }
        PetitionMessage message = new(action.Next("WorldSupportPetitionMessage"), id, sender, now, text, staff, comment, !staff || comment);
        Write(row, content with { Messages = content.Messages.Add(message) }, new(PetitionEvent.ReplySent, sender, now));
        action.Commit();
        return Read(row);
    }

    public void Rate(PetitionActor actor, long id, PetitionRating rating, bool update)
    {
        if (
            !RatingScore(rating.Response)
            || !RatingScore(rating.Helpfulness)
            || !RatingScore(rating.Attitude)
            || rating.Comment.Length > ReplyLength
            || rating.Comment.Contains('\0')
        )
        {
            throw new InvalidDataException("Choose valid petition ratings.");
        }
        using var action = Economy.Begin(TransactionParticipants.None);
        var row = RequireVisible(action, actor, id);
        var content = Read(row).Content;
        var previous = content.Rating;
        long now = Now;
        if (
            row.OwnerAccountId != actor.AccountId
            || row.Status != (int)PetitionStatus.Closed
            || row.AssigneeId is null
            || update != (previous is not null)
            || previous is not null && now >= previous.At + 7 * TimeSpan.TicksPerDay
        )
        {
            throw new InvalidDataException("This petition is unavailable for rating.");
        }
        row.Content = JsonSerializer.Serialize(content with { Rating = rating with { At = previous?.At ?? now } });
        action.Commit();
    }

    private static IQueryable<SavedSupportPetition> Mine(WorldAction world, long account) =>
        world.Filter<SavedSupportPetition>(row => row.OwnerAccountId == account);

    private static IEnumerable<SavedSupportPetition> Recent(WorldAction world, long account, long now) =>
        Mine(world, account).Where(row => row.CreatedAt > now - TimeSpan.TicksPerDay);

    private static long RequireStaff(PetitionActor actor, PetitionQueue queue) =>
        actor.PilotId is long pilot
        && (actor.Staff == PetitionStaff.Senior || actor.Staff == PetitionStaff.Support && queue == PetitionQueue.General)
            ? pilot
            : throw CannotRead();

    private static long RequireOtherStaff(PetitionActor actor, SavedSupportPetition row) =>
        row.OwnerAccountId != actor.AccountId ? RequireStaff(actor, (PetitionQueue)row.Queue) : throw CannotRead();

    private static long RequireAssignedStaff(PetitionActor actor, SavedSupportPetition row)
    {
        long staff = RequireOtherStaff(actor, row);
        if (row.AssigneeId != staff || row.Status != (int)PetitionStatus.Open)
        {
            throw new InvalidDataException("Claim the open petition before acting on it.");
        }
        return staff;
    }

    private static SavedSupportPetition RequireVisible(WorldAction world, PetitionActor actor, long id)
    {
        var row = world.Set<SavedSupportPetition>().Find(id);
        if (row is null || row.Status == (int)PetitionStatus.Deleted)
        {
            throw CannotRead();
        }
        if (row.OwnerAccountId != actor.AccountId)
        {
            long staff = RequireStaff(actor, (PetitionQueue)row.Queue);
            if (row.AssigneeId is long assignee && assignee != staff)
            {
                throw CannotRead();
            }
        }
        return row;
    }

    private static InvalidDataException CannotRead() => new("The petition is unavailable for this account.");

    private static bool RatingScore(int score) => score is >= 0 and <= 100 && score % 10 == 0;

    private static bool ValidText(string text, int maximum) =>
        text.Length <= maximum && !string.IsNullOrWhiteSpace(text) && !text.Contains('\0');

    private static SupportPetition Read(SavedSupportPetition row) =>
        new(
            row.Id,
            row.OwnerAccountId,
            row.PetitionerId,
            row.AssigneeId,
            (PetitionQueue)row.Queue,
            (PetitionStatus)row.Status,
            row.CreatedAt,
            row.ModifiedAt,
            JsonSerializer.Deserialize<PetitionContent>(row.Content) ?? throw new InvalidDataException("Saved petition content is invalid.")
        );

    private static void Write(SavedSupportPetition row, PetitionContent content, PetitionLog entry)
    {
        row.ModifiedAt = entry.At;
        row.Content = JsonSerializer.Serialize(
            content with
            {
                Log = content.Log.TakeLast(MaximumThreadEvents - 1).Append(entry).ToImmutableArray(),
            }
        );
    }
}
