using Eden.Gameplay.Agents;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Exploration;

[Injectable(InjectionType.Scoped)]
internal sealed class CombatAnomalyHandler(
    ICombatAnomalies sites,
    Eden.Gameplay.Agents.IPilotMissions missions,
    TimeProvider clock,
    ProbeScanningHandler? probes = null,
    IDedEscalations? escalations = null,
    IWorldTuning? tuning = null,
    IMilitiaComplexes? complexes = null,
    ResourceWarsMonitor? resourceWars = null
) : ISelectedPilotCallHandler
{
    private int? _system;
    private long _dungeonPilot;
    private TrackedDungeon? _dungeon;
    private long? _ghostCountdown;
    private IReadOnlyList<CombatAnomaly> _known = [];
    private IReadOnlyList<CombatAnomaly> _signatures = [];
    private IReadOnlyList<DedEscalation>? _journal;
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service == "dungeonExplorationMgr" && method == "GetMyEscalatingPathDetails")
        {
            if (args.Length != 0 || keywords is { Count: > 0 })
            {
                return new PilotCallResult.Failure("The escalation journal does not accept arguments.");
            }
            _journal = escalations?.Journal(context.Pilot.PilotId, Now) ?? [];
            return new DedEscalationJournal(_journal);
        }
        if (service == "dungeonInstanceCacheMgr" && method is "GetCombatAnomalyInstances" or "GetCombatAnomaliesCount")
        {
            if (args.Length != 0 || keywords is { Count: > 0 })
            {
                return new PilotCallResult.Failure("Combat anomaly directory requests do not accept arguments.");
            }
            _ = sites.List(context.Pilot.SystemId, Now);
            if (method == "GetCombatAnomalyInstances")
            {
                return new AnomalyDirectory(sites.Directory(Now));
            }
            if (method == "GetCombatAnomaliesCount")
            {
                return new AnomalyCounts(sites.Directory(Now));
            }
        }
        if (service == "scanMgr" && method == "SignalTrackerRegister" && args.Length == 0)
        {
            _system = context.Pilot.SystemId;
            var training = missions.TrainingSites(context.Pilot.PilotId, _system.Value);
            _known = Anomalies(_system.Value, Now, training);
            _signatures = Signatures(_system.Value, Now, training);
            context.Notifications.Add(new SignalTrackerFullState(_system.Value, _known, _signatures));
            probes?.Enter(context);
            RevealSignatures(context, _signatures, []);
            return PilotCallResult.None;
        }
        if (service == "scanMgr" && method == "GetSystemScanMgr" && args.Length == 0)
        {
            return context.Reference("@systemScan", PilotBindingLifetime.Location);
        }
        if (service == "@systemScan" && method == "GetFullState" && args.Length == 0)
        {
            probes?.Enter(context);
            int system = context.Pilot.SystemId;
            var training = missions.TrainingSites(context.Pilot.PilotId, system);
            var signatures = Signatures(system, Now, training);
            RevealSignatures(context, signatures, []);
            return new SignalTrackerState(Anomalies(system, Now, training), signatures);
        }
        return PilotCallResult.Unsupported;
    }

    internal void Advance(PilotCallContext context)
    {
        if (!context.Selected)
        {
            return;
        }
        probes?.Advance(context);
        resourceWars?.Advance(context);
        int system = context.Pilot.SystemId;
        long now = Now;
        if (context.Flight.CanTarget && context.Pilot.Position is { } arrival)
        {
            sites.Arrive(system, arrival, Now);
            sites.ArriveUncloaked(system, arrival, Now);
            missions.Arrive(system, arrival);
            escalations?.Arrive(context.Pilot.PilotId, system, arrival, now);
        }
        var journal = escalations?.Journal(context.Pilot.PilotId, now);
        if (_journal is not null && journal is not null && !ReferenceEquals(journal, _journal))
        {
            foreach (var item in journal.ExceptBy(_journal.Select(e => e.InstanceId), e => e.InstanceId))
            {
                context.Notifications.Add(new EscalatingPathMessage(item.InstanceId));
            }
        }
        _journal = journal;
        // Docked sessions need escalation notifications, but have no space scene.
        // Explicit scanner subscriptions still receive their normal directory updates.
        if (context.Pilot.Position is null && _system != system)
        {
            TrackDungeon(context, null, [], []);
            context.Flight.RefreshAnomalies([]);
            return;
        }
        var position = context.Pilot.Position;
        var missionSites = missions.Sites(system).Where(s => !s.Private || s.PilotId == context.Pilot.PilotId).ToArray();
        bool missionSceneChanged =
            context.Flight.CanTarget
            && position is not null
            && Array.Find(
                missionSites,
                s =>
                    s.PilotId == context.Pilot.PilotId
                    && (
                        s.CareerVisit?.Contains(position, context.Pilot.Flight.ShipRadius) == true
                        || s.CareerHazard?.Contains(position) == true
                    )
            )
                is { } visit
            && missions.VisitCareerSite(context.Pilot.PilotId, system, visit.Id);
        if (context.Flight.CanUseSelfModules && !context.Flight.InWarp && position is not null)
        {
            long pilotId = context.Pilot.PilotId;
            double shipRadius = context.Pilot.Flight.ShipRadius;
            foreach (var site in missionSites)
            {
                if (
                    site.PilotId == pilotId
                    && (
                        site.NearbyReinforcements.Count != 0 && site.NearbyReinforcements.Any(point => point.Contains(position, shipRadius))
                        || site.NearbyNpcReinforcements.Count != 0
                            && site.NearbyNpcReinforcements.Any(point =>
                                context.Flight.VisibleNpcs.Any(npc =>
                                    npc.Id == point.NpcId && point.Contains(position, shipRadius, npc.Position, npc.Radius)
                                )
                            )
                    )
                )
                {
                    missionSceneChanged |= missions.TriggerNearbyReinforcements(pilotId, system, site.Id);
                }
            }
        }
        if (missionSceneChanged)
        {
            missionSites = missions.Sites(system).Where(s => !s.Private || s.PilotId == context.Pilot.PilotId).ToArray();
        }
        var training = missionSites
            .Where(site => site.PilotId == context.Pilot.PilotId)
            .Select(site => site.CareerScanner)
            .OfType<CombatAnomaly>()
            .ToArray();
        var current = Anomalies(system, now, training);
        var signatures = Signatures(system, now, training);
        TrackDungeon(context, position, signatures, missionSites);
        context.Flight.RefreshAnomalies(
            current
                .Concat(signatures)
                .Where(site => !site.CareerTraining)
                .Concat(escalations?.Sites(context.Pilot.PilotId, system, now) ?? [])
                .SelectMany(s => s.Objects)
                .Concat(missionSites.SelectMany(s => s.Objects))
                .Where(o =>
                    position is not null
                    && (
                        o.IncursionBeacon is not null
                        || position.DistanceTo(o.Position)
                            <= (
                                MissionMiningRules.IsDeposit(o.Id)
                                    ? AsteroidDefinitions.VisibilityRange
                                    : Eden.Gameplay.Combat.NpcEncounterDefinitions.VisibilityRange
                            )
                    )
                )
                .Concat(position is null ? [] : missionSites.Select(site => site.PublicBeacon).OfType<StaticSpaceObject>())
                .ToArray()
        );
        if (_system != system)
        {
            _known = [];
            _signatures = [];
            _system = null;
            return;
        }
        var added = current.ExceptBy(_known.Select(s => s.Id), s => s.Id).ToArray();
        var removed = _known.ExceptBy(current.Select(s => s.Id), s => s.Id).Select(s => s.Id).ToArray();
        if (added.Length > 0 || removed.Length > 0)
        {
            context.Notifications.Add(new SignalTrackerAnomalyUpdate(system, added, removed));
        }
        var signatureAdded = signatures.ExceptBy(_signatures.Select(s => s.Id), s => s.Id).ToArray();
        var signatureRemoved = _signatures.ExceptBy(signatures.Select(s => s.Id), s => s.Id).Select(s => s.Id).ToArray();
        if (signatureAdded.Length > 0 || signatureRemoved.Length > 0)
        {
            context.Notifications.Add(new SignalTrackerSignatureUpdate(system, signatureAdded, signatureRemoved));
            RevealSignatures(context, signatureAdded, _signatures.Where(s => signatureRemoved.Contains(s.Id)).ToArray());
        }
        _signatures = signatures;
        _known = current;
    }

    internal CombatAnomaly? FindPositionalSite(long pilotId, int system, long siteId, long now) =>
        Anomalies(system, now, missions.TrainingSites(pilotId, system)).FirstOrDefault(site => site.Id == siteId && !site.IsSignature);

    internal CombatAnomaly? FindScannerSite(long pilotId, int system, long? siteId, string? targetId, long now)
    {
        var training = missions.TrainingSites(pilotId, system);
        return Anomalies(system, now, training)
            .Concat(Signatures(system, now, training))
            .SingleOrDefault(site => targetId is not null ? site.TargetId == targetId : site.Id == siteId);
    }

    private IReadOnlyList<CombatAnomaly> Anomalies(int system, long now, IReadOnlyList<CombatAnomaly> training)
    {
        var ordinary = sites.List(system, now);
        var militia = complexes?.Sites(system, now);
        var incursions = sites.Incursions(system, now);
        return training.Count != 0 || militia is { Count: > 0 } || incursions.Count != 0
            ? ordinary.Concat(militia ?? []).Concat(incursions).Concat(training.Where(site => !site.IsSignature)).ToArray()
            : ordinary;
    }

    private IReadOnlyList<CombatAnomaly> Signatures(int system, long now, IReadOnlyList<CombatAnomaly> training)
    {
        var ordinary = sites.Signatures(system, now);
        return training.Count == 0 ? ordinary : ordinary.Concat(training.Where(site => site.IsSignature)).ToArray();
    }

    private void RevealSignatures(PilotCallContext context, IReadOnlyList<CombatAnomaly> added, IReadOnlyList<CombatAnomaly> removed)
    {
        if (tuning?.Settings.Exploration.AlwaysResolvedSignatures == true && (added.Count > 0 || removed.Count > 0))
        {
            var publicAdded = added.Where(site => !site.CareerTraining).ToArray();
            var publicRemoved = removed.Where(site => !site.CareerTraining).ToArray();
            if (publicAdded.Length != 0 || publicRemoved.Length != 0)
            {
                context.Notifications.Add(new AutomaticSignatureResults(publicAdded, publicRemoved, context.CombatProbeResults()));
            }
        }
    }

    private readonly record struct TrackedDungeon(int DungeonId, int RoomId, long InstanceId, bool Mission);

    private void TrackDungeon(
        PilotCallContext context,
        SpacePosition? position,
        IReadOnlyList<CombatAnomaly> signatures,
        IReadOnlyList<MissionSite> missionSites
    )
    {
        long pilotId = context.Pilot.PilotId;
        if (_dungeonPilot != pilotId)
        {
            _dungeonPilot = pilotId;
            _dungeon = null;
            _ghostCountdown = null;
        }
        if (!context.Flight.InBallpark || context.Flight.InWarp || AbyssalRules.IsSystem(context.Pilot.SystemId))
        {
            position = null;
        }
        var ghost = position is null
            ? null
            : signatures.FirstOrDefault(s => s.Exploration == ExplorationKind.Ghost && GhostSiteRules.IsOnGrid(position, s.Position));
        var mission = ghost is null && position is not null ? MissionDungeonRoom.Find(missionSites, pilotId, position) : null;
        TrackedDungeon? next =
            ghost is not null ? new(ghost.DungeonId, ghost.GhostRoomId, ghost.Id, Mission: false)
            : mission is { } room ? new(room.DungeonId, room.RoomId, room.InstanceId, Mission: true)
            : null;
        if (next != _dungeon)
        {
            if (_dungeon is { } previous && (previous.DungeonId != next?.DungeonId || previous.InstanceId != next?.InstanceId))
            {
                var queue = previous.Mission || next?.Mission == true ? context.NotificationsBeforeFlight : context.Notifications;
                queue.Add(new ExitingExplorationDungeon(previous.DungeonId));
                _ghostCountdown = null;
            }
            if (mission is { } entered)
            {
                // The client needs the room in its tracker before the gate appears in the ballpark.
                context.NotificationsBeforeFlight.Add(new EnteringMissionDungeon(entered));
            }
            else if (ghost is not null)
            {
                context.Notifications.Add(new EnteringGhostDungeon(ghost));
            }
            _dungeon = next;
        }
        // The pinned client ignores entry values if its reconnect lookup already created this dungeon.
        if (ghost is not null && ghost.GhostCountdownEnd != _ghostCountdown)
        {
            context.Notifications.Add(new GhostDungeonValues(ghost.DungeonId, ghost.GhostCountdownEnd));
        }
        _ghostCountdown = ghost?.GhostCountdownEnd;
    }
}
