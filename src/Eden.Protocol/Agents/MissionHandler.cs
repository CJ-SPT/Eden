using System.Globalization;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Characters;
using Eden.Protocol.Docking;
using Eden.Protocol.Fleets;
using Eden.Protocol.Inventory;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Agents;

[Injectable(InjectionType.Scoped)]
internal sealed partial class MissionHandler(
    IPilotMissions missions,
    IPilotResearch research,
    INpcDirectory directory,
    IStationDirectory stations,
    IPilotInteractionHistory history,
    LoyaltyWalletHandler loyalty,
    CooperativeFleetHandler fleets,
    TimeProvider clock
) : ISelectedPilotCallHandler
{
    // Build 3662168 UI/Agents/EpicArcs/QuitMissionTerminateArc (235786).
    private const string ArcAbandonmentWarning = "UI/Agents/EpicArcs/QuitMissionTerminateArc";
    private const string QuitConfirmationPreference = "AgtQuitMission";

    // Build 3662168 UI/Agents/DefaultMessages/MissionCanOnlyAcceptInPresence.
    private const int AcceptInPersonMessage = 236712;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        bool bound = service.StartsWith("@agent:", StringComparison.Ordinal);
        if (!bound && service != "agentMgr")
        {
            return PilotCallResult.Unsupported;
        }
        if (!bound && service == "agentMgr" && method is not ("GetMyJournalDetails" or "GetDisabledMissions"))
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            long pilotId = context.Pilot.PilotId;
            // Build 3662168 Opportunities supplies charID for a fleet mission link.
            // ignoreLocateCheck is independent of fleet membership authorization.
            if (
                keywords is { Count: > 0 }
                && (
                    !bound
                    || method != "GetMissionObjectiveInfo"
                    || keywords.Any(pair =>
                        pair.Key switch
                        {
                            "ignoreLocateCheck" => pair.Value is not bool,
                            "charID" => pair.Value is not (null or long and > 0),
                            _ => true,
                        }
                    )
                )
            )
            {
                throw new InvalidDataException("Unexpected mission keyword arguments.");
            }
            if (!bound)
            {
                return method switch
                {
                    "GetMyJournalDetails" when args.Length == 0 => new MissionJournal(
                        missions.Journal(pilotId),
                        research.Research(pilotId)
                    ),
                    "GetDisabledMissions" when args.Length == 0 => BlueEmpty.List,
                    _ => new PilotCallResult.Failure("Invalid agent mission directory request."),
                };
            }
            if (
                !long.TryParse(service.AsSpan("@agent:".Length), NumberStyles.None, CultureInfo.InvariantCulture, out long agentId)
                || directory.Agent(agentId) is not { } agent
            )
            {
                throw new InvalidDataException("Unknown bound NPC agent.");
            }
            if (method == "GetMyJournalDetails" && args.Length == 0)
            {
                return new MissionJournal(missions.Journal(pilotId, agentId), research.Research(pilotId, agentId));
            }
            if (method == "GetInfoServiceDetails")
            {
                return args.Length == 0
                    ? new AgentServiceDetailsReply(missions.Information(pilotId, agentId))
                    : new PilotCallResult.Failure("Read agent information without additional arguments.");
            }
            if (method is "IsCheatingWithAgent" or "ShouldAlwaysAllowReplay" && args.Length == 0)
            {
                // Build 3662168's mission three-dot menu reads both developer flags
                // before displaying its entries. Eden has no mission cheat overrides.
                return false;
            }
            if (method == "GetDungeonShipRestrictions")
            {
                if (
                    args is not ([long] or [long, null or long])
                    || (long)args[0]! is <= 0 or > int.MaxValue
                    || args.Length == 2 && args[1] is long gate && gate <= 0
                )
                {
                    throw new InvalidDataException("Choose a mission dungeon and optional catalog gate ID.");
                }
                return new MissionShipRestrictionsReply(
                    missions.ShipRestrictions(pilotId, agentId, checked((int)(long)args[0]!), args.Length == 2 ? (long?)args[1] : null)
                );
            }
            if (method == "GetEntryPoint")
            {
                // Epic-arc previews ask before an offer exists. Only an accepted
                // mission's resident entrance is exposed; absent/expired sites return None.
                return args.Length != 0 ? new PilotCallResult.Failure("Read the mission entrance without additional arguments.")
                    : missions.EntryPoint(pilotId, agentId) is { } position ? new MissionEntryPoint(position)
                    : PilotCallResult.None;
            }
            if (method == "GetAgentLocationWrap" && args.Length == 0)
            {
                if (agent.Space is not null)
                {
                    return new SpaceAgentLocation(agent);
                }
                // Build 3662168 AgentDialogueWindow.GetAgentHeader reads this before
                // rendering the briefing, independently of whether an offer exists.
                var station = stations.Read().Stations.FirstOrDefault(s => s.Id == agent.StationId);
                return station is null
                    ? new PilotCallResult.Failure("This agent has no supported station location.")
                    : new AgentLocation(station);
            }
            if (method == "GetReplayTimestamp")
            {
                // Build 3662168 dockedUI.AgentsPanel calls Agents.GetAgentTimers
                // for every row before rendering it.
                if (args is not [long timerPilot] || timerPilot != pilotId)
                {
                    return new PilotCallResult.Failure("Read only your own agent replay timestamp.");
                }
                long? replayAt = agent.Type switch
                {
                    AgentType.Heraldry => missions.Information(pilotId, agentId).ReplayAt,
                    AgentType.EpicArc => missions.EpicArcReplayAt(pilotId, agentId),
                    _ => null,
                };
                if (replayAt is long timestamp)
                {
                    return timestamp;
                }
                return PilotCallResult.None;
            }
            if (method == "DoAction" && args is [var action] && action is null or long)
            {
                if (agent.Type == AgentType.Research)
                {
                    return ResearchActionCall(context, agentId, action);
                }
                if (
                    agent.Type == AgentType.EpicArc
                    && action is null or (long)MissionAction.Request or (long)MissionAction.View
                    && missions.PendingEpicArcHandoff(pilotId, agentId) is { } handoff
                )
                {
                    PilotCallResult FinishHandoff(bool share)
                    {
                        loyalty.Enter(context);
                        var update = share
                            ? missions.CompleteWithFleet(pilotId, handoff.AgentId, handoff.OfferId)
                            : missions.Act(pilotId, handoff.AgentId, MissionAction.Complete, handoff.OfferId);
                        Notify(context, handoff.AgentId, update);
                        return Conversation(pilotId, agent, missions.Current(pilotId, agentId), "");
                    }
                    return missions.CanShareReward(pilotId, handoff.AgentId, handoff.OfferId)
                        ? FleetTurnInDialog(
                            handoff.AgentId,
                            handoff.MissionId,
                            FinishHandoff,
                            // The native conversation automatically follows a sole Request action after opening.
                            () => new MissionConversation(null, "", "Mission turn-in cancelled.") { SuppressRequest = true }
                        )
                        : FinishHandoff(false);
                }
                if (action is null)
                {
                    if (agent.Type == AgentType.Heraldry && missions.Information(pilotId, agentId).ReplayAt is long replayAt)
                    {
                        return ParagonCooldown(null, replayAt);
                    }
                    var current = missions.Current(pilotId, agentId);
                    return Conversation(pilotId, agent, current, "");
                }
                long token = (long)action;
                if (token < 0)
                {
                    throw new InvalidDataException("Invalid mission action token.");
                }
                if (EpicArcReplayAction.Read(token) is { } replay)
                {
                    if (agent.Type != AgentType.EpicArc)
                    {
                        throw new InvalidDataException("Choose a replay from the starting agent's conversation.");
                    }
                    if (replay.Choice == EpicArcReplayChoice.No)
                    {
                        return Conversation(pilotId, agent, missions.Current(pilotId, agentId), "");
                    }
                    var update = missions.ConfirmEpicArcReplay(pilotId, agentId, replay.CompletedOfferId);
                    Notify(context, agentId, update);
                    return UpdatedConversation(pilotId, agent, update);
                }
                if (EpicArcChoiceAction.Read(token) is { } selected)
                {
                    if (agent.Type != AgentType.EpicArc)
                    {
                        throw new InvalidDataException("Choose a branch from an active epic arc offer.");
                    }
                    PilotCallResult FinishChoice(bool share)
                    {
                        loyalty.Enter(context);
                        var update = missions.ChooseEpicArc(pilotId, agentId, selected.OfferId, selected.MissionId, share);
                        Notify(context, agentId, update);
                        return update.Continuation is { State: MissionState.Accepted } next && next.Agent.Id == agentId
                            ? Conversation(pilotId, agent, next, "accepted")
                            : UpdatedConversation(pilotId, agent, update);
                    }
                    return missions.CanShareReward(pilotId, agentId, selected.OfferId, selected.MissionId)
                        ? FleetTurnInDialog(
                            agentId,
                            missions.Current(pilotId, agentId)?.MissionId,
                            FinishChoice,
                            () => Conversation(pilotId, agent, missions.Current(pilotId, agentId), "", "Mission turn-in cancelled.")
                        )
                        : FinishChoice(false);
                }
                long instanceId = token / MissionRules.ActionStride;
                var operation = (MissionAction)(token % MissionRules.ActionStride);
                if (operation is not (MissionAction.Request or MissionAction.View or MissionAction.Defer) && instanceId == 0)
                {
                    throw new InvalidDataException("Use the action from the current mission offer.");
                }
                if (
                    operation == MissionAction.Accept
                    && agent.Type == AgentType.EpicArc
                    && missions.Current(pilotId, agentId)
                        is { State: MissionState.Offered, RemoteAccept: false, AtAgentLocation: false } local
                    && local.Id == instanceId
                )
                {
                    return Conversation(pilotId, agent, local, "") with { AgentMessageId = AcceptInPersonMessage };
                }
                bool remote = operation == MissionAction.CompleteRemotely;
                bool localQuit = operation == MissionAction.Quit && MissionRules.RequiresLocalQuit(agent.Type);
                bool arcAbandonment = agent.Type == AgentType.EpicArc && operation is MissionAction.Decline or MissionAction.Quit;
                PilotCallResult Finish(bool share)
                {
                    loyalty.Enter(context);
                    var update =
                        share ? missions.CompleteWithFleet(pilotId, agentId, instanceId, remote)
                        : localQuit ? missions.QuitAtAgent(pilotId, agentId, instanceId)
                        : missions.Act(pilotId, agentId, operation, instanceId == 0 ? null : instanceId);
                    if (update.ReplayConfirmation is { } confirmation)
                    {
                        return new MissionConversation(null, "", "") { ReplayConfirmation = confirmation };
                    }
                    Notify(context, agentId, update);
                    if (
                        agent.Type == AgentType.Heraldry
                        && update.Event == "completed"
                        && missions.Information(pilotId, agentId).ReplayAt is long replayAt
                    )
                    {
                        return ParagonCooldown(update.Offer, replayAt);
                    }
                    return UpdatedConversation(pilotId, agent, update);
                }
                if (
                    (localQuit || arcAbandonment)
                    && missions.Current(pilotId, agentId) is { } abandoned
                    && (localQuit || abandoned.WarnOnArcAbandonment)
                    && abandoned.Id == instanceId
                    && abandoned.State == (operation == MissionAction.Decline ? MissionState.Offered : MissionState.Accepted)
                )
                {
                    if (localQuit && !abandoned.AtAgentLocation)
                    {
                        return Conversation(pilotId, agent, abandoned, "");
                    }

                    string prompt =
                        operation == MissionAction.Decline ? "DeclineMission"
                        : localQuit && abandoned.Storyline ? "QuitImportantMission"
                        : "QuitMission";
                    return ConfirmMissionAction(
                        abandoned,
                        $"{prompt}Title",
                        localQuit ? $"UI/Agents/StandardMission/{prompt}Message" : ArcAbandonmentWarning,
                        () => Finish(false),
                        () => Conversation(pilotId, agent, missions.Current(pilotId, agentId), ""),
                        localQuit ? QuitConfirmationPreference : null
                    );
                }
                if (localQuit)
                {
                    return new PilotCallResult.Failure("Use Quit Mission on the current accepted offer.");
                }
                if (
                    operation is MissionAction.Complete or MissionAction.CompleteRemotely
                    && missions.CanShareReward(pilotId, agentId, instanceId, remote: remote)
                )
                {
                    return FleetTurnInDialog(
                        agentId,
                        missions.Current(pilotId, agentId)?.MissionId,
                        Finish,
                        () => new MissionConversation(missions.Current(pilotId, agentId), "", "Mission turn-in cancelled.")
                    );
                }
                return Finish(false);
            }
            MissionOffer? MissionFor(long ownerId) =>
                ownerId == pilotId ? missions.Current(pilotId, agentId) : missions.SharedMission(pilotId, ownerId, agentId);

            if (method == "GetMissionObjectiveInfo")
            {
                if (args.Length != 0)
                {
                    throw new InvalidDataException("Read mission objectives without positional arguments.");
                }
                var objective = MissionFor((long?)keywords?.GetValueOrDefault("charID") ?? pilotId);
                return objective is null
                    ? BlueEmpty.Dictionary
                    : new MissionObjectives(objective, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
            }
            if (method == "GetMissionJournalInfo")
            {
                if (args is not [null or long and > 0, null or long])
                {
                    throw new InvalidDataException("Use a pilot ID and mission content ID or None to read mission journal information.");
                }
                var journal = MissionFor((long?)args[0] ?? pilotId);
                if (args[1] is long contentId && contentId != journal?.MissionId)
                {
                    throw new InvalidDataException("Choose the current mission's content ID.");
                }
                return journal is null
                    ? PilotCallResult.None
                    : new MissionJournalInfo(journal, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
            }
            if (method == "GetMissionKeywords")
            {
                if (args is [long and > 0 and <= int.MaxValue and var content])
                {
                    if (missions.Current(pilotId, agentId, (int)content) is { } keywordOffer)
                    {
                        return new MissionKeywords(keywordOffer);
                    }
                    if (agent.Type == AgentType.EpicArc && missions.IsPendingEpicArcReplay(pilotId, agentId, (int)content))
                    {
                        return new EpicArcReplayKeywords(pilotId);
                    }
                }
                return new PilotCallResult.Failure("Choose a mission this agent issued to you.");
            }
            var offer = missions.Current(pilotId, agentId);
            if (method == "GetMissionBriefingInfo" && args.Length == 0)
            {
                return offer is null ? PilotCallResult.None : new MissionBriefing(offer, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
            }
            if (method == "GetStandingGainsForMission" && args is [long missionId] && offer?.MissionId == missionId)
            {
                return StandingGains(pilotId, offer);
            }
            if (method == "RemoveOfferFromJournal" && args.Length == 0 && offer?.State == MissionState.Offered)
            {
                PilotCallResult RemoveOffer()
                {
                    var update = missions.Act(pilotId, agentId, MissionAction.Decline, offer.Id);
                    Notify(context, agentId, update);
                    return PilotCallResult.None;
                }
                return offer.WarnOnArcAbandonment
                    ? ConfirmMissionAction(offer, "DeclineMissionTitle", ArcAbandonmentWarning, RemoveOffer, () => PilotCallResult.None)
                    : RemoveOffer();
            }
            if (method == "GotoLocation")
            {
                // Build 3662168 ApproachLocation passes the agent bookmark's role, slot and optional referral.
                if (
                    args is not [string or byte[], 0L, var referringAgent]
                    || referringAgent is not null && !Equals(referringAgent, agentId)
                    || context.Pilot.Position is null
                )
                {
                    throw new InvalidDataException("Choose a mission approach from space.");
                }
                var destination =
                    BookmarkDestination(offer, args[0], context.Pilot.SystemId)
                    ?? throw new InvalidDataException("Approach your accepted mission destination in its solar system.");
                var result = context.Flight.Execute(
                    new FlightCommand.ApproachBookmark(destination.Point is null ? destination.TargetId : null, destination.Point)
                );
                if (result is PilotCallResult.Success)
                {
                    fleets.CancelMovementOrders(pilotId);
                }
                return result is PilotCallResult.UnsupportedCall
                    ? new PilotCallResult.Failure("Your ship cannot approach this mission destination right now.")
                    : result;
            }
            if (method == "WarpToLocation")
            {
                if (
                    args is not [string or byte[], 0L, var distance, false or 0L or true or 1L, var referringAgent, var formation]
                    || distance is not (double or long)
                    || referringAgent is not null && !Equals(referringAgent, agentId)
                    || context.Pilot.Position is null
                )
                {
                    throw new InvalidDataException("Choose a mission warp from space.");
                }
                var destination =
                    BookmarkDestination(offer, args[0], context.Pilot.SystemId)
                    ?? throw new InvalidDataException("Warp to your accepted mission destination in its solar system.");
                double range = Convert.ToDouble(distance);
                FlightCommand warp = destination.Point is { } point
                    ? new FlightCommand.WarpToPoint(destination.TargetId, point, range)
                    : new FlightCommand.WarpTo(destination.TargetId, range);
                if (args[3] is true or 1L)
                {
                    return fleets.Warp(context, warp, formation);
                }
                fleets.CancelMovementOrders(pilotId);
                return context.Flight.Execute(warp);
            }
            return new PilotCallResult.Failure("Invalid or unsupported agent mission request.");
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
        catch (OverflowException)
        {
            return new PilotCallResult.Failure("Mission reward or action exceeds the supported limit.");
        }
    }

    private static MissionBookmarkDestination? BookmarkDestination(MissionOffer? offer, object? location, int systemId)
    {
        MissionBookmarkRole? role = BlueRead.Text(location) switch
        {
            "dungeon" => MissionBookmarkRole.Dungeon,
            "objective" => MissionBookmarkRole.Objective,
            "objective.source" => MissionBookmarkRole.Pickup,
            "objective.destination" => MissionBookmarkRole.Destination,
            _ => null,
        };
        return role is { } recognized ? MissionBookmarkRules.Resolve(offer, recognized, systemId) : null;
    }

    private BlueModel StandingGains(long pilotId, MissionOffer offer)
    {
        var current = history.Standings(pilotId).ToDictionary(s => s.SourceId, s => s.Value);
        Dictionary<long, double> gains = [];
        if (MissionStandingRules.GrantsAgentStandingOnCompletion(offer.Agent.Type))
        {
            gains[offer.Agent.Id] = (10 - current.GetValueOrDefault(offer.Agent.Id)) * offer.Rewards.CorporationFraction;
        }
        gains[offer.Agent.CorporationId] = (10 - current.GetValueOrDefault(offer.Agent.CorporationId)) * offer.Rewards.CorporationFraction;
        if (
            (offer.Storyline || offer.Rewards.FactionFraction > 0)
            && (offer.EpicArcStandingFactionId ?? offer.Agent.FactionId) is int faction
        )
        {
            gains[faction] = (10 - current.GetValueOrDefault(faction)) * offer.Rewards.FactionFraction;
        }
        return new MissionStandingGains(gains);
    }

    private static object?[] StandardMissionLabel(string name) => [$"UI/Agents/StandardMission/{name}", BlueEmpty.Dictionary];

    private static PilotCallResult ConfirmMissionAction(
        MissionOffer offer,
        string title,
        string body,
        Func<PilotCallResult> confirm,
        Func<PilotCallResult> cancel,
        string? suppressPreference = null
    ) =>
        new PilotCallResult.ClientCall(
            new ResearchDialog(
                "YesNo",
                [
                    StandardMissionLabel(title),
                    new object?[] { body, BlueEmpty.Dictionary },
                    offer.Agent.Id,
                    offer.MissionId,
                    suppressPreference,
                ],
                [],
                answer => answer is true ? confirm() : cancel()
            )
        );

    private static PilotCallResult FleetTurnInDialog(
        long agentId,
        int? missionId,
        Func<bool, PilotCallResult> finish,
        Func<MissionConversation> cancel
    ) =>
        new PilotCallResult.ClientCall(
            new ResearchDialog(
                "SingleChoiceBox",
                [
                    "",
                    StandardMissionLabel("CompleteShareWithFleetMessage"),
                    new List<object?> { StandardMissionLabel("ShareWithFleetYes"), StandardMissionLabel("ShareWithFleetNo") },
                    agentId,
                    missionId,
                    null,
                ],
                [],
                answer => ResearchDialog.Choice(answer, 2) is int choice ? finish(choice == 0) : cancel()
            )
        );

    private MissionConversation UpdatedConversation(long pilotId, CatalogAgent agent, MissionUpdate update) =>
        Conversation(pilotId, agent, update.Offer, update.Event, "Request a mission from this agent.") with
        {
            HasContinuation = update.Continuation is not null,
        };

    private MissionConversation Conversation(long pilotId, CatalogAgent agent, MissionOffer? offer, string action, string? greeting = null)
    {
        bool epic = agent.Type == AgentType.EpicArc;
        bool eventWithoutActiveMission =
            agent.Type == AgentType.Event && offer?.State is not (MissionState.Offered or MissionState.Accepted);
        bool gated = epic || agent.Type == AgentType.Career || eventWithoutActiveMission;
        var access = gated || greeting is null ? missions.Access(pilotId, agent.Id) : null;
        long? replayDelay =
            epic && missions.EpicArcReplayAt(pilotId, agent.Id) is long replay
                ? replay - clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()
                : null;
        return new(offer, action, greeting ?? access!.Reason)
        {
            SuppressRequest = gated && access?.Allowed == false,
            ReplayDelay = replayDelay is > 0 ? replayDelay : null,
            EpicChoices =
                epic && offer is { Kind: MissionKind.Choice, State: MissionState.Accepted }
                    ? missions.EpicArcChoices(pilotId, agent.Id)
                    : [],
        };
    }

    private MissionConversation ParagonCooldown(MissionOffer? offer, long replayAt) =>
        new(offer, "", "IRIS is on cooldown.") { ReplayDelay = Math.Max(1, replayAt - clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()) };

    private void Notify(PilotCallContext context, long agentId, MissionUpdate update)
    {
        foreach (var change in update.Items)
        {
            InventoryChangesWire.NotifyItemChange(context, change);
        }
        foreach (var standing in update.Standings)
        {
            context.Notifications.Add(new NpcStandingSet(standing.SourceId, context.Pilot.PilotId, standing.After));
        }
        if (update.BalanceCents is long balance)
        {
            context.Notifications.Add(new AccountBalanceChanged(context.Pilot.PilotId, balance / (double)MarketDefinitions.CentsPerIsk));
        }
        if (update.Offer is { } offer && (update.BalanceCents is not null || update.PointsBefore != update.PointsAfter))
        {
            loyalty.Notify(context, offer.Agent.CorporationId, update.PointsBefore, update.PointsAfter);
            if (update.CorporationPointsAfter is long points)
            {
                loyalty.NotifyCorporation(context, offer.Agent.CorporationId, points);
            }
        }
        if ((update.Event.Length > 0 || update.Continuation is not null) && update.Offer?.EpicArcId is not null)
        {
            context.Notifications.Add(new EpicArcJournalChanged());
        }
        if (update.Event.Length > 0)
        {
            context.Notifications.Add(new AgentMissionChanged(update.Expired ? AgentMissionChanged.OfferExpired : update.Event, agentId));
            if (update.Offer?.Agent.Type == AgentType.Research)
            {
                context.Notifications.Add(new ResearchChanged("research_update_ppd"));
            }
        }
        foreach (long retired in update.RetiredAgentIds)
        {
            context.Notifications.Add(new AgentMissionChanged("offer_removed", retired));
        }
        if (update.Continuation is { } continuation)
        {
            // Build 3662168 keys Opportunities mission cards by agent. Refresh the card before updating its state.
            context.Notifications.Add(new AgentMissionChanged("offered", continuation.Agent.Id));
            if (continuation.State == MissionState.Accepted)
            {
                context.Notifications.Add(new AgentMissionChanged("accepted", continuation.Agent.Id));
            }
        }
        if (update.StorylineAgentId is long storylineAgentId)
        {
            context.Notifications.Add(new AgentMissionChanged("offered", storylineAgentId));
        }
    }
}

internal sealed record MissionStandingGains(IReadOnlyDictionary<long, double> Gains) : BlueModel
{
    public override object ToBlue() => Gains.ToDictionary(p => p.Key, p => (object?)p.Value);
}
