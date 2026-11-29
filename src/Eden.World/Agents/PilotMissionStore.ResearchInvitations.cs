using Eden.Data.World.Agents;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Mail;
using Eden.World.Catalog;
using Eden.World.Mail;
using Eden.World.Runtime;

namespace Eden.World.Agents;

internal sealed partial class PilotMissionStore
{
    private const int ResearchInvitationsPerTick = 256;

    void IResearchInvitationTicks.Advance()
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return;
        }
        long now = Now;
        var due = live.Economy.DueResearchInvitations(now, ResearchInvitationsPerTick);
        if (due.Length == 0)
        {
            return;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        foreach (var (projectId, pilotId) in due)
        {
            LiveWorld.Execute(
                database.Path,
                () => DeliverResearchInvitation(live, catalog, projectId, pilotId, now),
                nameof(DeliverResearchInvitation)
            );
        }
    }

    private void DeliverResearchInvitation(LiveWorld live, CatalogDbContext catalog, long projectId, long pilotId, long now)
    {
        using var ownership = live.Enter();
        using var movement = database.EnterMovement();
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        if (world.Set<SavedResearchProject>().Find(projectId) is not { InvitationDueAt: > 0 } project || project.InvitationDueAt > now)
        {
            return;
        }
        var previous = LatestResearchMission(world, pilotId, project.AgentId);
        if (NpcDirectory.Agent(catalog, project.AgentId) is not { } agent || !ResearchMissionCatalog.Supports(agent))
        {
            project.InvitationDueAt = 0;
        }
        else if (previous is not null && !ResearchMissionAvailable(previous, now))
        {
            project.InvitationDueAt = ResearchMissionNextAt(previous);
        }
        else
        {
            if (previous is { ClosedAt: null })
            {
                Expire(world, catalog, previous, now);
            }
            if (!Access(world, catalog, ResidentPilot(world, pilotId), agent, now).Allowed)
            {
                project.InvitationDueAt = ResearchRules.InitialInvitationAt(now);
            }
            else
            {
                project.InvitationDueAt = 0;
                PilotMailStore.Deliver(
                    world,
                    new(
                        agent.Id,
                        null,
                        new MailDraft(
                            [pilotId],
                            "Research assignment available",
                            "Contact me if you can help with a research assignment.",
                            null,
                            null
                        ),
                        [pilotId],
                        now,
                        Automated: true
                    ),
                    Guid.Empty
                );
            }
        }
        world.Commit();
    }
}
