using Eden.Data.Catalog;
using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Market;
using Eden.Data.World.Mining;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Market;
using Eden.Gameplay.Notifications;
using Eden.World.Catalog;
using Eden.World.Mail;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Agents;

internal sealed partial class PilotMissionStore
{
    private const int MaximumOtherMissionRecipients = 9;

    public bool CanShareReward(long pilotId, long agentId, long offerId, int? epicChoice = null, bool remote = false)
    {
        if (LiveWorld.Find(database.Path) is not { } live || fleets.Fleetmates(pilotId).Count == 0)
        {
            return false;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        return live.Economy.Inspect(world =>
        {
            var row = world.Set<SavedMission>().Find(offerId);
            var pilot = world.Pilots.Find(pilotId);
            if (
                pilot is null
                || row is null
                || row.PilotId != pilotId
                || row.AgentId != agentId
                || row.State != MissionState.Accepted
                || row.ClosedAt is not null
                || row.ExpiresAt <= Now
            )
            {
                return false;
            }
            var agent = Agent(agentId);
            if (!AllowsFleetRewards(agent))
            {
                return false;
            }
            var mission = MissionCatalog.Find(catalog, row.MissionId);
            if (mission.Kind == MissionKind.Choice ? !IsEpicArcSuccessor(catalog, mission, epicChoice) : epicChoice.HasValue)
            {
                return false;
            }
            var contact = TurnInAgent(catalog, mission, agent);
            bool locationAllowed =
                remote ? mission.RemoteComplete
                : contact is null ? DockedAt(pilot, row.DestinationStation)
                : AtAgentLocation(pilot, contact);
            return locationAllowed
                && (mission.Kind is not (MissionKind.Combat or MissionKind.Mining) || row.ObjectiveComplete)
                && (
                    mission.CargoType <= 0
                    || Cargo(world, pilot, row, mission, remote).Sum(item => (long)item.Quantity) >= mission.CargoQuantity
                );
        });
    }

    public MissionUpdate CompleteWithFleet(long pilotId, long agentId, long offerId, bool remote = false) =>
        ActResident(
            LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Fleet rewards require an active resident world."),
            pilotId,
            agentId,
            remote ? MissionAction.CompleteRemotely : MissionAction.Complete,
            offerId,
            share: true
        );

    private MissionUpdate ActResident(
        LiveWorld live,
        long pilotId,
        long agentId,
        MissionAction action,
        long? offerId,
        bool share = false,
        int? epicChoice = null,
        bool requireQuitLocation = false,
        long? completedReplayOfferId = null
    )
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        using var transaction = live.Economy.Begin(new(pilots: [pilotId]));
        long now = Now;
        training.Advance(transaction, pilotId, now);
        var pilot = ResidentPilot(transaction, pilotId);
        var agent = Agent(agentId);
        if (share && !AllowsFleetRewards(agent))
        {
            throw new InvalidDataException("This agent's mission rewards are personal.");
        }
        long[] recipients = share ? fleets.Fleetmates(pilotId).Select(p => p.Id).Where(transaction.PilotExists).ToArray() : [];
        if (recipients.Length > MaximumOtherMissionRecipients)
        {
            Random.Shared.Shuffle(recipients.AsSpan());
            recipients = recipients[..MaximumOtherMissionRecipients];
        }
        var result = Act(
            transaction,
            catalog,
            pilot,
            agent,
            action,
            offerId,
            now,
            recipients,
            epicChoice,
            requireQuitLocation,
            completedReplayOfferId
        );
        if (result.ReplayConfirmation is null)
        {
            transaction.Commit();
        }
        return result;
    }

    private static Pilot ResidentPilot(WorldAction world, long pilotId) =>
        world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown mission pilot.");

    private static bool AllowsFleetRewards(CatalogAgent agent) =>
        agent.Type is not (AgentType.FactionalWarfare or AgentType.Research or AgentType.Heraldry or AgentType.Career)
        && (agent.Space is null || agent.Type == AgentType.EpicArc);

    private static bool Expire(
        WorldAction world,
        CatalogDbContext catalog,
        SavedMission mission,
        long now,
        List<MissionStandingChange>? standings = null
    )
    {
        if (mission.ClosedAt is null && now >= mission.ExpiresAt)
        {
            MissionState state = mission.State;
            var agent = world is EconomyTransaction ? NpcDirectory.Agent(catalog, mission.AgentId) : null;
            if (state == MissionState.Accepted && agent is not null)
            {
                var changes = standings ?? [];
                ApplyMissionPenalty(world, catalog, agent, mission, StandingEvent.AgentMissionFailed, now, changes);
                if (standings is null && changes.Count != 0 && LiveWorld.Find(world.WorldPath)?.Fleets is { } notifications)
                {
                    foreach (var change in changes)
                    {
                        world.AfterCommit(() => notifications.NotifyStandingChanged(mission.PilotId, change.SourceId, change.After));
                    }
                }
            }
            Close(world, mission, MissionState.Failed, now);
            if (state is MissionState.Offered or MissionState.Accepted && agent is { Type: not AgentType.EpicArc })
            {
                PilotInboxStore.AddAgentNotice(
                    world,
                    mission.AgentId,
                    mission.PilotId,
                    now,
                    state == MissionState.Accepted ? InboxNotificationType.MissionTimedOut : InboxNotificationType.MissionOfferExpired
                );
            }
            if (standings is null && LiveWorld.Find(world.WorldPath)?.MissionExpiryEvents is { } events)
            {
                MissionExpired expiry = new(
                    mission.PilotId,
                    mission.AgentId,
                    EpicArcCatalog.Find(mission.MissionId)?.EpicArcId is not null,
                    ResearchMissionCatalog.IsResearch(mission.MissionId)
                );
                world.AfterCommit(() => events.Publish(expiry));
            }
            return true;
        }
        return false;
    }

    private static void Close(WorldAction world, SavedMission mission, MissionState state, long now)
    {
        if (world is EconomyTransaction)
        {
            world.RemoveRange(world.Filter<SavedMissionReinforcement>(row => row.MissionId == mission.Id));
        }
        CloseCareerSalvage(world, mission);
        RetireMissionExploration(world, mission);
        if (MissionCatalog.IsMining(mission.MissionId))
        {
            world.RemoveRange(MissionDeposits(world.Set<WorldAsteroid>(), mission.Id));
        }
        long firstContainer = MissionContainerRules.Id(mission.Id, 0);
        // Query the indexed locations in the complete reserved range, including
        // containers from older content revisions, without scanning every saved item.
        var containers = Enumerable.Range(0, MissionRules.NpcsPerMission).Select(index => checked(firstContainer + index)).ToHashSet();
        world.RemoveRange(world.Set<Eden.Data.World.Inventory.OwnedItem>().Where(i => containers.Contains(i.LocationId)));
        mission.State = state;
        mission.ClosedAt = now;
        if (
            ResearchMissionCatalog.IsResearch(mission.MissionId)
            && FindResearchProject(world, mission.PilotId, mission.AgentId) is { } project
        )
        {
            project.InvitationDueAt = ResearchMissionNextAt(mission);
        }
        foreach (
            var npc in world
                .Set<WorldNpc>()
                .Where(n =>
                    n.AnchorKind == Eden.Gameplay.Combat.NpcAnchorKind.Mission
                    && n.EncounterId == MissionRules.FirstSiteId + mission.Id
                    && n.DestroyedAt == null
                    && n.RetiredAt == null
                )
        )
        {
            npc.RetiredAt = now;
        }
    }
}
