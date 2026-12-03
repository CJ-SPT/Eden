using System.Collections.Immutable;

namespace Eden.Gameplay.Support;

public enum PetitionCategory
{
    Gameplay = 1001,
    Account = 1002,
}

public enum PetitionQueue
{
    General = 1,
    Escalated = 2,
}

public enum PetitionStatus
{
    Open,
    Closed,
    Cancelled,
    Deleted,
}

public enum PetitionStaff
{
    None,
    Support,
    Senior,
}

// Build 3662168 client/petitionevents IDs used by the native staff log.
public enum PetitionEvent
{
    Created = 1,
    Cancelled = 2,
    Deleted = 3,
    Claimed = 4,
    Unclaimed = 5,
    Escalated = 6,
    Closed = 7,
    ReplySent = 15,
}

public enum PetitionAction
{
    Cancel,
    Delete,
    Claim,
    Unclaim,
    Escalate,
    Close,
}

public readonly record struct PetitionActor(long AccountId, long? PilotId, PetitionStaff Staff);

public sealed record PetitionProperty(int LabelId, string DisplayValue);

public sealed record PetitionDraft(long PilotId, PetitionCategory Category, string Subject, string Text, PetitionProperty? Property = null);

public sealed record PetitionMessage(
    long Id,
    long PetitionId,
    long SenderId,
    long SentAt,
    string Text,
    bool Staff,
    bool Comment,
    bool Read
);

public sealed record PetitionLog(PetitionEvent Event, long PilotId, long At);

public sealed record PetitionRating(int Response, int Helpfulness, int Attitude, string Comment, long At);

public sealed record PetitionContent(
    PetitionCategory Category,
    string Subject,
    string Text,
    PetitionProperty? Property,
    ImmutableArray<PetitionMessage> Messages,
    ImmutableArray<PetitionLog> Log,
    PetitionRating? Rating = null
);

public sealed record SupportPetition(
    long Id,
    long OwnerAccountId,
    long PetitionerId,
    long? AssigneeId,
    PetitionQueue Queue,
    PetitionStatus Status,
    long CreatedAt,
    long ModifiedAt,
    PetitionContent Content
);

public interface IPetitions
{
    bool MayFile(PetitionActor actor, long pilotId);
    SupportPetition File(PetitionActor actor, PetitionDraft draft);
    IReadOnlyList<SupportPetition> Mine(PetitionActor actor);
    bool HasOpen(PetitionActor actor);
    IReadOnlyList<SupportPetition> Queue(PetitionActor actor, PetitionQueue queue);
    IReadOnlyList<SupportPetition> Claimed(PetitionActor actor);
    IReadOnlyList<PetitionMessage> Messages(PetitionActor actor, long id);
    IReadOnlyList<PetitionLog> Log(PetitionActor actor, long id);
    IReadOnlyList<PetitionMessage> Unread(PetitionActor actor);
    void MarkRead(PetitionActor actor, long messageId);
    SupportPetition? Change(PetitionActor actor, long id, PetitionAction operation);
    SupportPetition Send(PetitionActor actor, long id, string text, bool staff, bool comment);
    void Rate(PetitionActor actor, long id, PetitionRating rating, bool update);
}
