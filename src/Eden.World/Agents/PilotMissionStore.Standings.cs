using Eden.Data.Catalog;
using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.FactionWarfare;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.FactionWarfare;
using Eden.World.Runtime.Economy;

namespace Eden.World.Agents;

internal sealed partial class PilotMissionStore
{
    public IReadOnlyDictionary<long, double> StandingGains(long pilotId, MissionOffer offer) =>
        WorldActionScope.Inspect<IReadOnlyDictionary<long, double>>(
            database,
            world =>
            {
                double multiplier = AugmentationModifiers.StandingMultiplier(world, pilotId, Now);
                var standings = world.Set<SavedNpcStanding>();
                double Gain(long source, double fraction) =>
                    (10 - (standings.Find(pilotId, source)?.Value ?? 0)) * fraction * (fraction > 0 ? multiplier : 1);

                Dictionary<long, double> gains = [];
                var agent = offer.Agent;
                if (MissionStandingRules.GrantsAgentStandingOnCompletion(agent.Type))
                {
                    gains[agent.Id] = Gain(agent.Id, offer.Rewards.CorporationFraction);
                }
                gains[agent.CorporationId] = Gain(agent.CorporationId, offer.Rewards.CorporationFraction);
                if (
                    (offer.Storyline || offer.Rewards.FactionFraction > 0)
                    && (offer.EpicArcStandingFactionId ?? agent.FactionId) is int faction
                )
                {
                    gains[faction] = Gain(faction, offer.Rewards.FactionFraction);
                }
                return gains;
            }
        );

    private static bool HasDeclineWindow(CatalogDbContext catalog, AgentType type, int missionId) =>
        type is AgentType.Basic or AgentType.GenericStoryline or AgentType.Storyline or AgentType.FactionalWarfare
        || type == AgentType.EpicArc
            && EpicArcCatalog.Find(missionId)?.EpicArcId is int arcId
            && EpicArcCatalog.HasEntryDeclineStanding(arcId)
            && ReoffersAfterDecline(EpicArcCatalog.RequireArc(catalog, arcId), missionId);

    private static long DeclineWindowEnds(long lastFreeDeclineAt) =>
        lastFreeDeclineAt > 0 ? checked(lastFreeDeclineAt + MissionRules.FreeDeclineInterval.Ticks) : 0;

    private static long LastFreeDeclineAt(WorldAction world, AgentType type, SavedMission offer, SavedAgentDecline? decline, long now)
    {
        if (decline is not null || type != AgentType.EpicArc)
        {
            return decline?.LastFreeDeclineAt ?? 0;
        }

        // Older saves have the free entry decline in mission history without a timer row.
        long windowStart = now - MissionRules.FreeDeclineInterval.Ticks;
        var history = world.Filter<SavedMission>(row =>
            row.PilotId == offer.PilotId
            && row.AgentId == offer.AgentId
            && row.MissionId == offer.MissionId
            && row.State == MissionState.Declined
            && row.ClosedAt > windowStart
        );
        return history.AsEnumerable().Max(row => row.ClosedAt) ?? 0;
    }

    private static void DeclineStanding(
        WorldAction world,
        CatalogDbContext catalog,
        CatalogAgent agent,
        SavedMission mission,
        long now,
        List<MissionStandingChange> changes
    )
    {
        if (!HasDeclineWindow(catalog, agent.Type, mission.MissionId))
        {
            return;
        }
        var decline = world.Set<SavedAgentDecline>().Find(mission.PilotId, agent.Id);
        long lastFree = LastFreeDeclineAt(world, agent.Type, mission, decline, now);
        bool free = now >= DeclineWindowEnds(lastFree);
        if (free || decline is null)
        {
            decline ??= world.Add(new SavedAgentDecline { PilotId = mission.PilotId, AgentId = agent.Id }).Entity;
            decline.LastFreeDeclineAt = free ? now : lastFree;
        }
        if (free)
        {
            return;
        }
        if (world is not EconomyTransaction)
        {
            throw new InvalidDataException("Wait four hours after your last free decline before declining another offer.");
        }
        ApplyMissionPenalty(world, catalog, agent, mission, StandingEvent.AgentMissionDeclined, now, changes);
    }

    private static void ApplyMissionPenalty(
        WorldAction world,
        CatalogDbContext catalog,
        CatalogAgent agent,
        SavedMission mission,
        StandingEvent reason,
        long now,
        List<MissionStandingChange>? changes
    )
    {
        if (world is not EconomyTransaction)
        {
            return;
        }
        if (MilitiaMissionCatalog.Issuer(mission.MissionId) is { } faction)
        {
            if (world.Pilots.Find(mission.PilotId) is { } pilot)
            {
                MilitiaProgressionStore.AdjustStanding(
                    world,
                    pilot,
                    faction,
                    -MilitiaProgressionRules.MissionFailureFraction,
                    reason,
                    mission.SystemId,
                    now,
                    changes
                );
            }
            return;
        }
        bool decline = reason == StandingEvent.AgentMissionDeclined;
        if (
            agent.Type is not (AgentType.Basic or AgentType.GenericStoryline or AgentType.Storyline or AgentType.Event)
            && !(decline && agent.Type == AgentType.EpicArc)
        )
        {
            return;
        }
        int missionTitleId = checked((int)(catalog.Read(CatalogData.Client.Missions, (long)mission.MissionId)?.NameID ?? 0));
        ApplyMissionStanding(
            world,
            mission.PilotId,
            agent.Id,
            -(decline ? MissionStandingRules.DeclineAgentFraction : MissionStandingRules.QuitAgentFraction),
            now,
            agent.CorporationId,
            mission.SystemId,
            changes,
            reason,
            missionTitleId: missionTitleId
        );
        ApplyMissionStanding(
            world,
            mission.PilotId,
            agent.CorporationId,
            -(decline ? MissionStandingRules.DeclineCorporationFraction : MissionStandingRules.QuitCorporationFraction),
            now,
            agent.CorporationId,
            mission.SystemId,
            changes,
            reason,
            missionTitleId: missionTitleId
        );
        if (
            reason == StandingEvent.AgentMissionFailed
            && mission is { Storyline: true, State: MissionState.Accepted }
            && agent.Type is AgentType.GenericStoryline or AgentType.Storyline
            && agent.FactionId is int storylineFaction
        )
        {
            double fraction = -MissionStandingRules.StorylineFailureFactionFraction;
            ApplyMissionStanding(
                world,
                mission.PilotId,
                storylineFaction,
                fraction,
                now,
                agent.CorporationId,
                mission.SystemId,
                changes,
                reason,
                missionTitleId: missionTitleId
            );
            ApplyStorylineDerivedStandings(world, catalog, agent, mission, storylineFaction, fraction, now, changes);
        }
    }

    private static void ApplyStorylineDerivedStandings(
        WorldAction world,
        CatalogDbContext catalog,
        CatalogAgent agent,
        SavedMission mission,
        int faction,
        double factionFraction,
        long now,
        List<MissionStandingChange>? changes
    )
    {
        if (
            world is not EconomyTransaction
            || agent.Type is not (AgentType.GenericStoryline or AgentType.Storyline)
            || factionFraction == 0
        )
        {
            return;
        }
        bool failed = factionFraction < 0;
        foreach (var relation in MissionFactionStandingCatalog.ForFaction(catalog, faction))
        {
            if (failed && relation.Standing <= 0)
            {
                continue;
            }
            double fraction = MissionStandingRules.DerivedFraction(factionFraction, relation.Standing, relation.SizeRatio);
            ApplyMissionStanding(
                world,
                mission.PilotId,
                relation.FactionId,
                fraction,
                now,
                agent.CorporationId,
                mission.SystemId,
                changes,
                fraction > 0 ? StandingEvent.DerivedModificationPositive : StandingEvent.DerivedModificationNegative,
                failed ? null : relation.Standing
            );
        }
    }

    private static void ApplyMissionStanding(
        WorldAction world,
        long pilotId,
        long source,
        double fraction,
        long now,
        int corporation,
        int system,
        List<MissionStandingChange>? changes,
        StandingEvent reason = StandingEvent.AgentMissionCompleted,
        double? derivedCap = null,
        int missionTitleId = 0
    )
    {
        if (fraction == 0)
        {
            return;
        }
        var standing = world.Set<SavedNpcStanding>().Find(pilotId, source);
        double before = standing?.Value ?? 0;
        if (fraction > 0 && reason == StandingEvent.AgentMissionCompleted)
        {
            fraction *= AugmentationModifiers.StandingMultiplier(world, pilotId, now);
        }
        double after = fraction > 0 ? MissionRules.Gain(before, fraction) : StandingRules.FactionLoss(before, -fraction);
        if (derivedCap is double cap)
        {
            after = MissionStandingRules.ApplyDerivedCap(before, after, cap);
        }
        if (before == after)
        {
            return;
        }
        standing ??= world.Add(new SavedNpcStanding { PilotId = pilotId, SourceId = source }).Entity;
        standing.Value = after;
        world.Add(
            new SavedStandingTransaction
            {
                PilotId = pilotId,
                SourceId = source,
                Time = now,
                Event = reason,
                Before = before,
                After = after,
                VictimCorporationId = corporation,
                SystemId = system,
                VictimTypeId = missionTitleId,
            }
        );
        changes?.Add(new(source, before, after));
    }
}
