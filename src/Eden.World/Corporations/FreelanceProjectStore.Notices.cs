using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Corporations;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Corporations;

internal sealed partial class FreelanceProjectStore
{
    public IReadOnlyList<FreelanceProjectChange> DrainNotices(long accountId) =>
        LiveWorld.Find(database.Path)?.FreelanceProjectNotices.Drain(accountId) ?? [];

    private static void Publish(
        WorldAction world,
        SavedFreelanceProject row,
        FreelanceProject project,
        FreelanceProjectChangeKind kind,
        long now,
        FreelanceParticipant? participant = null,
        long actor = 0
    )
    {
        if (LiveWorld.Find(world.WorldPath)?.FreelanceProjectNotices is not { } notices)
        {
            return;
        }
        HashSet<long> recipients = [project.CreatorId];
        if (actor > 0)
        {
            recipients.Add(actor);
        }
        if (participant is not null)
        {
            recipients.Add(participant.CharacterId);
        }
        if (
            kind
            is FreelanceProjectChangeKind.Created
                or FreelanceProjectChangeKind.Closed
                or FreelanceProjectChangeKind.Completed
                or FreelanceProjectChangeKind.Expired
                or FreelanceProjectChangeKind.AccessListDeleted
        )
        {
            if (world is EconomyTransaction transaction)
            {
                foreach (var selected in transaction.SelectedHumanPilots)
                {
                    if (
                        (kind != FreelanceProjectChangeKind.Created && Participant(world, row, selected.PilotId) is not null)
                        || world.Pilots.Find(selected.PilotId) is { } pilot && CanManage(world, pilot, project.CorporationId)
                    )
                    {
                        recipients.Add(selected.PilotId);
                    }
                }
            }
        }
        var audience = recipients
            .Select(id => world.Pilots.Find(id))
            .OfType<Pilot>()
            .Where(pilot => pilot.AccountId > 0)
            .Select(pilot => (pilot.AccountId, pilot.Id))
            .ToArray();
        var change = new FreelanceProjectChange(kind, project, now, 0, participant);
        world.AfterCommit(() => notices.Publish(audience, change, static (value, pilot) => value with { RecipientId = pilot }));
    }

    internal static void AccessListDeleted(WorldAction world, long listId, long now)
    {
        foreach (var row in world.Filter<SavedFreelanceProject>(candidate => candidate.Deadline > now).AsEnumerable())
        {
            var job = row.Snapshot();
            if (job.Draft.AccessListId == listId)
            {
                Publish(world, row, job, FreelanceProjectChangeKind.AccessListDeleted, now);
            }
        }
    }
}
