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
using Eden.Gameplay.Corporations;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;
using Eden.Gameplay.Notifications;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Corporations;
using Eden.World.FactionWarfare;
using Eden.World.Mail;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Agents;

internal sealed partial class PilotMissionStore
{
    private sealed record MissionPayment(long? BalanceCents, long PointsBefore, long PointsAfter)
    {
        internal long? CorporationPointsAfter { get; init; }
    }

    private SavedMission Offer(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        CatalogAgent agent,
        int level,
        bool storyline,
        long now,
        MissionProfile? continuation = null,
        int? courierDestination = null
    )
    {
        if (agent.Type == AgentType.Heraldry)
        {
            return OfferParagon(world, catalog, pilot, agent, now);
        }
        bool fixedAgent = agent.Type == AgentType.Event && MissionCatalog.ForFixedAgent(catalog, agent.Id).Any();
        if (fixedAgent)
        {
            FixedAgentRules.RequireAvailable(
                world is EconomyTransaction,
                true,
                world.Filter<SavedMission>(m => m.PilotId == pilot.Id && m.AgentId == agent.Id && m.ClosedAt != null).Any()
            );
            storyline = true;
        }
        if (
            !storyline
            && agent.Type
                is not (AgentType.Basic or AgentType.FactionalWarfare or AgentType.Research or AgentType.Career or AgentType.EpicArc)
        )
        {
            throw new InvalidDataException("This special agent does not offer ordinary missions.");
        }
        bool research = agent.Type == AgentType.Research;
        bool career = agent.Type == AgentType.Career;
        bool epic = agent.Type == AgentType.EpicArc;
        bool special = research || career || epic;
        if (!storyline && !special && agent.Type != AgentType.FactionalWarfare && MissionRules.KindForDivision(agent.DivisionId) is null)
        {
            throw new InvalidDataException("This agent's mission division is not implemented.");
        }
        var profiles = special
            ? []
            : OfferProfiles(catalog, agent, level, storyline, world is EconomyTransaction)
                .OrderBy(p => p.Definition.OfferOrder)
                .ThenBy(p => p.Definition.Gates.IsEmpty ? 0 : 1)
                .ThenBy(p => p.Definition.PirateVariantOf ?? p.Definition.MissionId)
                .ToArray();
        if (!special && continuation is null && profiles.Length == 0)
        {
            throw new InvalidDataException("No supported mission content is available for this agent and level yet.");
        }
        int sequence = special ? 0 : world.Set<SavedMission>().Count(m => m.PilotId == pilot.Id && m.AgentId == agent.Id);
        var profile =
            continuation
            ?? (
                agent.Type switch
                {
                    AgentType.Research => ResearchMissionProfile(world, catalog, pilot, agent, now),
                    AgentType.Career => CareerOfferProfile(world, catalog, pilot, agent, now),
                    AgentType.EpicArc => throw new InvalidDataException("Choose the available epic arc stage before issuing an offer."),
                    _ => profiles[sequence % profiles.Length],
                }
            );
        var skill = profile.Kind switch
        {
            MissionKind.Combat => MissionSocialSkill.SecurityConnections,
            MissionKind.Mining => MissionSocialSkill.MiningConnections,
            _ => MissionSocialSkill.DistributionConnections,
        };
        var reward = MissionRules.Reward(
            level,
            profile.Definition.Difficulty,
            Skill(world, catalog, pilot, MissionSocialSkill.Negotiation, now),
            Skill(world, catalog, pilot, skill, now),
            Skill(world, catalog, pilot, MissionSocialSkill.Social, now),
            storyline
        );
        reward = WorldTuningRules.Mission(reward, world.Settings.Rewards);
        if (research)
        {
            reward = reward with { IskCents = 0, LoyaltyPoints = 0, FactionFraction = 0 };
        }
        if (career)
        {
            reward = reward with { LoyaltyPoints = 0, FactionFraction = profile.CareerFactionFraction };
        }
        if (epic)
        {
            int social = Skill(world, catalog, pilot, MissionSocialSkill.Social, now);
            double fraction = (profile.ArcStandings?.Values.Sum() ?? 0) / 100 * (1 + social * 0.05);
            reward = reward with { IskCents = profile.ArcIsk, LoyaltyPoints = 0, FactionFraction = fraction };
        }
        var station = agent.Space is null
            ? catalog.FindStation(agent.StationId!.Value) ?? throw new InvalidDataException("The agent's station is unavailable.")
            : null;
        var destination = station;
        int? pickupStation = null;
        int? warzoneDestination =
            agent.Type == AgentType.FactionalWarfare
                ? MilitiaDestination(world, catalog, station!.SolarSystemId, (MilitiaFaction)agent.FactionId!.Value, sequence)
                : null;
        if (profile.Definition.PickupFromRemoteStation)
        {
            pickupStation = NearbyCourierStation(catalog, station!, agent.CorporationId).Id;
        }
        else if (profile.Kind == MissionKind.Courier && courierDestination is int selected)
        {
            destination = catalog.RequireStation(selected);
        }
        else if (profile.Kind == MissionKind.Courier && profile.Definition.DeliveryStationId is int authoredStation)
        {
            destination = catalog.RequireStation(authoredStation);
        }
        else if (profile.Kind == MissionKind.Courier && epic)
        {
            destination =
                profile.Definition.DeliverToAgent && agent.Space is not null
                    ? null
                    : station ?? catalog.RequireStation(agent.StationId!.Value);
        }
        else if (profile.Kind == MissionKind.Courier)
        {
            destination = NearbyCourierStation(catalog, station!, agent.CorporationId);
        }
        long serial = world.Next("WorldMission");
        var space = profile.Kind == MissionKind.Courier && destination is not null ? null : agent.Space;
        int systemId = warzoneDestination ?? profile.Definition.SiteSystemId ?? space?.SystemId ?? destination!.SolarSystemId;
        var position = profile.DungeonId.HasValue
            ? MissionPlacementRules.Place(PlacementAnchor(catalog, systemId), serial)
            : space?.Position ?? new SpacePosition(destination!.X, destination.Y, destination.Z);
        var row = new SavedMission
        {
            PilotId = pilot.Id,
            AgentId = agent.Id,
            MissionId = profile.Definition.MissionId,
            Level = level,
            Storyline = storyline,
            State = MissionState.Offered,
            OfferedAt = now,
            ExpiresAt = Deadline(profile, now),
            DestinationStation = destination?.Id ?? 0,
            PickupStation = pickupStation,
            SystemId = systemId,
            X = position.X,
            Y = position.Y,
            Z = position.Z,
            IskCents = reward.IskCents,
            BonusIskCents = epic ? profile.ArcBonus : MissionBonusRules.Quote(reward.IskCents),
            BonusWindowTicks =
                research || epic && profile.CareerBonusTicks == 0 ? 0
                : profile.CareerBonusTicks > 0 ? profile.CareerBonusTicks
                : MissionBonusRules.Window.Ticks,
            LoyaltyPoints = reward.LoyaltyPoints,
            CorporationFraction = reward.CorporationFraction,
            FactionFraction = reward.FactionFraction,
        };
        if (profile.Definition.ItemReward is { } itemReward)
        {
            var quoted = MissionItemRewardRules.Quote(itemReward.Types, itemReward.Quantity, Random.Shared.Next(itemReward.Types.Length));
            row.ItemRewardTypeId = quoted.TypeId;
            row.ItemRewardQuantity = quoted.Quantity;
        }
        world.Add(row);
        return row;
    }

    private static CatalogStationDefinition NearbyCourierStation(CatalogDbContext catalog, CatalogStationDefinition origin, int owner)
    {
        var neighbors = catalog.GatesInSystem(origin.SolarSystemId).Select(g => g.DestinationSystemId).ToHashSet();
        return catalog
                .Stations()
                .Where(station => station.Id != origin.Id && neighbors.Contains(station.SolarSystemId))
                .OrderByDescending(station => station.OwnerId == owner)
                .ThenBy(station => station.Id)
                .FirstOrDefault()
            ?? catalog.StationsInSystem(origin.SolarSystemId).FirstOrDefault(station => station.Id != origin.Id)
            ?? NearestCourierStation(catalog, origin, owner)
            ?? throw new InvalidDataException("This agent has no supported courier destination.");
    }

    private static CatalogStationDefinition? NearestCourierStation(CatalogDbContext catalog, CatalogStationDefinition origin, int owner)
    {
        var distances = Distances(catalog, origin.SolarSystemId);
        return catalog
            .Stations()
            .Where(station => station.Id != origin.Id && distances.ContainsKey(station.SolarSystemId))
            .OrderBy(station => distances[station.SolarSystemId])
            .ThenByDescending(station => station.OwnerId == owner)
            .ThenBy(station => station.Id)
            .FirstOrDefault();
    }

    private static SpacePosition PlacementAnchor(CatalogDbContext catalog, int systemId)
    {
        const int planetGroup = 7;
        var bodies = catalog.CelestialsInSystem(systemId);
        if ((bodies.FirstOrDefault(body => body.GroupId == planetGroup) ?? bodies.FirstOrDefault()) is { } anchor)
        {
            return new(anchor.X, anchor.Y, anchor.Z);
        }
        return catalog.StationsInSystem(systemId).FirstOrDefault() is { } station
            ? new(station.X, station.Y, station.Z)
            : SpacePosition.Zero;
    }

    public IReadOnlyList<int> PlausibleMissionIds(long agentId)
    {
        if (
            directory.Agent(agentId)
            is not {
                Type: AgentType.Basic or AgentType.Event or AgentType.FactionalWarfare or AgentType.Storyline or AgentType.GenericStoryline,
            } agent
        )
        {
            return [];
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        bool storyline = agent.Type is AgentType.Storyline or AgentType.GenericStoryline;
        return OfferProfiles(catalog, agent, agent.Level, storyline, LiveWorld.Find(database.Path) is not null)
            .Select(profile => profile.Definition.MissionId)
            .Distinct()
            .Order()
            .ToArray();
    }

    private static IEnumerable<MissionProfile> OfferProfiles(
        CatalogDbContext catalog,
        CatalogAgent agent,
        int level,
        bool storyline,
        bool resident
    ) =>
        ProfilesForAgent(catalog, agent, level, storyline)
            .Where(profile =>
                resident
                || profile.Definition.Chain is null
                    && !profile.MiningCombatRequired
                    && profile.Kind != MissionKind.Trade
                    && profile.Definition.ItemReward is null
            );

    private static IEnumerable<MissionProfile> ProfilesForAgent(CatalogDbContext catalog, CatalogAgent agent, int level, bool storyline)
    {
        if (agent.Type == AgentType.Event)
        {
            return MissionCatalog.ForFixedAgent(catalog, agent.Id).Where(p => p.Definition.Level == level && p.AvailableTo(agent));
        }
        if (agent.Type == AgentType.FactionalWarfare)
        {
            return MissionCatalog.ForMilitia(catalog, agent).Where(profile => profile.AvailableTo(agent));
        }
        var kind = MissionRules.KindForDivision(agent.DivisionId);
        var profiles = MissionCatalog
            .ForLevel(catalog, level, storyline)
            .Where(profile =>
                (storyline || profile.Kind == kind)
                && !profile.AttacksFaction(agent.FactionId)
                && profile.AvailableTo(agent)
                && (profile.Definition.Chain is null || profile.Definition.Chain.PreviousMissionId == 0)
                && MissionCatalog.ChainAvailable(catalog, profile, agent)
            );
        return kind == MissionKind.Mining && !storyline
            ? profiles
                .GroupBy(p => p.Definition.PirateVariantOf ?? p.Definition.MissionId)
                .Select(group => group.MaxBy(p => p.Definition.PirateVariantOf.HasValue)!)
            : profiles;
    }

    private static int MilitiaDestination(WorldAction world, CatalogDbContext catalog, int start, MilitiaFaction faction, int sequence)
    {
        var opponent = MilitiaRules.Opponent(faction);
        var distances = Distances(catalog, start);
        var systems = FactionWarzoneCatalog
            .Roster.Where(seed =>
                distances.ContainsKey(seed.SystemId)
                && FactionWarzoneStore.Occupier(world, seed.SystemId) == opponent
                && FactionWarzoneStore.System(world, seed.SystemId)!.PendingTransferAt is null
            )
            .OrderBy(seed => distances[seed.SystemId])
            .ThenBy(seed => seed.SystemId)
            .Take(5)
            .ToArray();
        return systems.Length > 0
            ? systems[sequence % systems.Length].SystemId
            : throw new InvalidDataException("This station has no reachable opposing warzone destination.");
    }

    private MissionPayment Pay(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        CatalogAgent agent,
        SavedMission mission,
        int missionTitleId,
        long now,
        List<MissionStandingChange> standings,
        IReadOnlyList<long> sharers
    )
    {
        int count = sharers.Count + 1;
        int corporation = agent.CorporationId;
        long iskShare = mission.IskCents / count;
        long bonus = Bonus(mission)?.Payable(now) ?? 0;
        long bonusShare = bonus / count;
        long lpShare = mission.LoyaltyPoints / count;
        double standingShare = mission.CorporationFraction / count;
        double agentGain = MissionStandingRules.GrantsAgentStandingOnCompletion(agent.Type) ? mission.CorporationFraction : 0;
        bool splitAgentGain = !mission.Storyline && agentGain > 0;
        foreach (long recipient in sharers)
        {
            Credit(world, recipient, agent, mission, now, iskShare, bonusShare, lpShare);
            List<MissionStandingChange> gains = [];
            ApplyMissionStanding(
                world,
                recipient,
                agent.Id,
                splitAgentGain ? standingShare : 0,
                now,
                corporation,
                mission.SystemId,
                gains,
                missionTitleId: missionTitleId
            );
            ApplyMissionStanding(
                world,
                recipient,
                corporation,
                standingShare,
                now,
                corporation,
                mission.SystemId,
                gains,
                missionTitleId: missionTitleId
            );
            if (agent.Type == AgentType.EpicArc)
            {
                ApplyEpicArcStandings(world, catalog, agent, mission, recipient, count, now, gains);
            }
            foreach (var gain in gains)
            {
                world.AfterCommit(() => fleets.NotifyStandingChanged(recipient, gain.SourceId, gain.After));
            }
        }
        var payment = Credit(
            world,
            pilot.Id,
            agent,
            mission,
            now,
            mission.IskCents - iskShare * sharers.Count,
            bonus - bonusShare * sharers.Count,
            mission.LoyaltyPoints - lpShare * sharers.Count
        );
        ApplyMissionStanding(
            world,
            pilot.Id,
            agent.Id,
            splitAgentGain ? standingShare : agentGain,
            now,
            corporation,
            mission.SystemId,
            standings,
            missionTitleId: missionTitleId
        );
        if (MilitiaMissionCatalog.Issuer(mission.MissionId) is { } militia)
        {
            MilitiaProgressionStore.AdjustStanding(
                world,
                pilot,
                militia,
                standingShare,
                StandingEvent.AgentMissionCompleted,
                mission.SystemId,
                now,
                standings
            );
        }
        else
        {
            ApplyMissionStanding(
                world,
                pilot.Id,
                corporation,
                standingShare,
                now,
                corporation,
                mission.SystemId,
                standings,
                missionTitleId: missionTitleId
            );
        }
        if ((mission.Storyline || agent.Type == AgentType.Career) && agent.FactionId is int faction)
        {
            ApplyMissionStanding(
                world,
                pilot.Id,
                faction,
                mission.FactionFraction,
                now,
                corporation,
                mission.SystemId,
                standings,
                missionTitleId: missionTitleId
            );
            if (mission.FactionFraction > 0)
            {
                double directFraction = mission.FactionFraction * AugmentationModifiers.StandingMultiplier(world, pilot.Id, now);
                ApplyStorylineDerivedStandings(world, catalog, agent, mission, faction, directFraction, now, standings);
            }
        }
        if (agent.Type == AgentType.EpicArc)
        {
            ApplyEpicArcStandings(world, catalog, agent, mission, pilot.Id, count, now, standings);
        }
        return payment;
    }

    private static MissionPayment Credit(
        WorldAction world,
        long pilotId,
        CatalogAgent agent,
        SavedMission mission,
        long now,
        long isk,
        long bonus,
        long points
    )
    {
        var wallet = world.Set<PilotWallet>().Find(pilotId) ?? world.Add(new PilotWallet { PilotId = pilotId }).Entity;
        wallet.Cents = checked(wallet.Cents + isk);
        world.Add(
            new SavedMarketPayment
            {
                PilotId = pilotId,
                CounterpartyId = agent.Id,
                OrderId = mission.Id,
                Kind = WalletEntryType.AgentMissionReward,
                AmountCents = isk,
                BalanceCents = wallet.Cents,
                Time = now,
            }
        );
        if (bonus > 0)
        {
            wallet.Cents = checked(wallet.Cents + bonus);
            world.Add(
                new SavedMarketPayment
                {
                    PilotId = pilotId,
                    CounterpartyId = agent.Id,
                    OrderId = mission.Id,
                    Kind = WalletEntryType.AgentMissionTimeBonusReward,
                    AmountCents = bonus,
                    BalanceCents = wallet.Cents,
                    Time = now,
                }
            );
        }
        var faction = MilitiaMissionCatalog.Issuer(mission.MissionId);
        int issuer = faction is { } militia ? MilitiaRules.Corporation(militia) : agent.CorporationId;
        var lp = world.Set<SavedLoyaltyBalance>().Find(pilotId, issuer);
        long before = lp?.Points ?? 0;
        if (faction is { } side)
        {
            MilitiaLoyalty.Credit(world, side, world.Pilots.Find(pilotId)!, points, MilitiaLoyaltySource.Mission, mission.Id, now);
        }
        else
        {
            lp ??= world.Add(new SavedLoyaltyBalance { PilotId = pilotId, IssuerCorporationId = issuer }).Entity;
            lp.Points = checked(lp.Points + points);
            ProjectContributions.Record(
                world,
                new(
                    ProjectContributionKind.EarnLoyaltyPoints,
                    pilotId,
                    points,
                    SolarSystemId: mission.SystemId,
                    TargetId: mission.Id,
                    TargetCorporationId: issuer
                ),
                now
            );
        }
        return new(wallet.Cents, before, world.Set<SavedLoyaltyBalance>().Find(pilotId, issuer)?.Points ?? 0);
    }

    private long? Progress(WorldAction world, CatalogDbContext catalog, Pilot pilot, CatalogAgent agent, int level, long now)
    {
        if (agent.FactionId is not int faction || agent.SystemId is not int system || level > 4)
        {
            return null;
        }
        var progress =
            world.Filter<SavedMissionProgress>(p => p.PilotId == pilot.Id && p.FactionId == faction && p.Level == level).SingleOrDefault()
            ?? world
                .Add(
                    new SavedMissionProgress
                    {
                        PilotId = pilot.Id,
                        FactionId = faction,
                        Level = level,
                    }
                )
                .Entity;
        progress.Completed++;
        if (progress.Completed < MissionRules.StorylineInterval)
        {
            return null;
        }
        // Native storyline agents are level one. The offer inherits the completed mission's level.
        var active = world.Filter<SavedMission>(m => m.PilotId == pilot.Id && m.ClosedAt == null).ToArray();
        var busy = active.Where(m => !Expire(world, catalog, m, now)).Select(m => m.AgentId).ToHashSet();
        var distances = Distances(catalog, system);
        bool highSecurity = (catalog.Read(CatalogData.Client.Systems, (long)system)?.SecurityStatus ?? 0) >= CrimewatchRules.HighSecurity;
        var next = directory
            .Agents()
            .Where(a =>
                a.FactionId == faction
                && a.StationId.HasValue
                && a.SystemId.HasValue
                && a.Type is AgentType.GenericStoryline or AgentType.Storyline
                && !busy.Contains(a.Id)
                && distances.ContainsKey(a.SystemId.Value)
                && (
                    !highSecurity
                    || (catalog.Read(CatalogData.Client.Systems, (long)a.SystemId.Value)?.SecurityStatus ?? 0)
                        >= CrimewatchRules.HighSecurity
                )
            )
            .OrderBy(a => distances[a.SystemId!.Value])
            .ThenBy(a => a.Id)
            // Missing or supplier-restricted storyline content must not roll back
            // the ordinary mission's cargo consumption and earned rewards.
            .Where(a => ProfilesForAgent(catalog, a, level, true).Any())
            .FirstOrDefault();
        if (next is null)
        {
            return null;
        }
        _ = Offer(world, catalog, pilot, next, level, true, now);
        progress.Completed -= MissionRules.StorylineInterval;
        PilotInboxStore.AddAgentNotice(world, next.Id, pilot.Id, now, InboxNotificationType.StorylineMissionAvailable);
        return next.Id;
    }

    private static Dictionary<int, int> Distances(CatalogDbContext catalog, int system)
    {
        Dictionary<int, int> result = new() { [system] = 0 };
        Queue<int> pending = new();
        pending.Enqueue(system);
        while (pending.TryDequeue(out int current))
        {
            foreach (var gate in catalog.GatesInSystem(current))
            {
                if (result.TryAdd(gate.DestinationSystemId, result[current] + 1))
                {
                    pending.Enqueue(gate.DestinationSystemId);
                }
            }
        }
        return result;
    }

    private static bool Expire(WorldDbContext world, SavedMission mission, long now)
    {
        if (
            mission.ClosedAt is null
            && now >= mission.ExpiresAt
            && (MissionCatalog.IsFixed(mission.MissionId) || ResearchMissionCatalog.IsResearch(mission.MissionId))
        )
        {
            throw new InvalidDataException("This mission's expiry requires the resident world.");
        }
        if (mission.ClosedAt is null && now >= mission.ExpiresAt)
        {
            Close(world, mission, MissionState.Failed, now);
            return true;
        }
        return false;
    }

    private static void Close(WorldDbContext world, SavedMission mission, MissionState state, long now)
    {
        if (MissionCatalog.IsMining(mission.MissionId))
        {
            MissionDeposits(world.Set<WorldAsteroid>(), mission.Id).ExecuteDelete();
        }
        long firstContainer = MissionContainerRules.Id(mission.Id, 0);
        long endContainer = checked(firstContainer + MissionRules.NpcsPerMission);
        world
            .Set<Eden.Data.World.Inventory.OwnedItem>()
            .Where(i => i.LocationId >= firstContainer && i.LocationId < endContainer)
            .ExecuteDelete();
        mission.State = state;
        mission.ClosedAt = now;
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
