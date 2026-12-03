using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;
using Eden.Gameplay.Redemption;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Redemption;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Agents;

[Injectable(InjectionType.Singleton)]
internal sealed class WarpathChallengesStore(WorldDatabase database, TimeProvider clock, WarpathSchedule schedule) : IWarpathChallenges
{
    private const int FirstTemplate = 3483;
    private const int RepeatableTemplate = 3488;
    private const int LaunchRewardCap = 1000;
    private const int RewardCap = 1500;
    private const string EventType = "agentDungeonMissionCompleted";
    private const string RewardLabel = "Capsuleer Day XXIII: Warpath";
    private const long ObservationChallengeBase = 1L << 40;

    // This hosted task uses the mounted landmark name and the stock Look At action label as separate messages.
    private static readonly WarpathTask s_observationTask = new(
        2_000_000_001,
        548859,
        548859,
        580954,
        1,
        0,
        null,
        0,
        [],
        0,
        true,
        true,
        WarpathLandmark.EventType,
        "Exploration"
    );

    // The published Capsuleer Day XXIII reward track, resolved to pinned catalog type identities.
    private static readonly (int Points, int TypeId, int Quantity)[] GoalRewards =
    [
        (40, WarpathRewardTypes.AdvancingLines, 2),
        (50, WarpathRewardTypes.OperationalIntel, 75),
        (130, 29266, 1),
        (180, 49756, 1),
        (230, WarpathRewardTypes.OperationalIntel, 150),
        (300, 77114, 1),
        (360, MarketDefinitions.PlexTypeId, 25),
        (420, WarpathRewardTypes.OperationalIntel, 225),
        (500, 42685, 1),
        (540, WarpathRewardTypes.ChaoticSkies, 2),
        (600, 49809, 1),
        (660, WarpathRewardTypes.OperationalIntel, 300),
        (750, 3756, 1),
        (820, WarpathRewardTypes.GlamourexCrate, 1),
        (900, MarketDefinitions.PlexTypeId, 50),
        (LaunchRewardCap, 47466, 1),
        (1070, 63824, 1),
        (1150, WarpathRewardTypes.OperationalIntel, 500),
        (1225, WarpathRewardTypes.JitaAscendent, 3),
        (RewardCap, WarpathRewardTypes.CommandIntel, 1),
    ];

    private static readonly CatalogDefinition<WarpathTask[]> Tasks = new("warpath-mission-tasks", (catalog, _) => LoadTasks(catalog));
    private static readonly long ExtensionDelay = TimeSpan.FromDays(26).Ticks;
    private readonly object _presentationGate = new();
    private readonly Lazy<WarpathTask[]> _baseline = new(() => database.Catalog.GlobalDefinition(Tasks));
    private TaskDefinitions? _definitions;
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
    private StaticSpaceObject? Landmark => schedule.ObserveLandmark ? WarpathLandmarkCatalog.Read(database.Catalog) : null;

    private sealed record TaskDefinitions(WarpathTask[] Tasks, long Revision);

    private TaskDefinitions Definitions()
    {
        if (Volatile.Read(ref _definitions) is { } current)
        {
            return current;
        }
        lock (_presentationGate)
        {
            if (_definitions is { } initialized)
            {
                return initialized;
            }
            var baseline = _baseline.Value;
            TaskDefinitions definitions = new(WarpathPresentation.Read(schedule.PresentationPath, baseline) ?? baseline, 0);
            Volatile.Write(ref _definitions, definitions);
            return definitions;
        }
    }

    public bool ReloadPresentation()
    {
        if (schedule.StartsOn is null || schedule.PresentationPath is null || LiveWorld.Find(database.Path) is null)
        {
            return false;
        }
        lock (_presentationGate)
        {
            if (WarpathPresentation.Read(schedule.PresentationPath, _baseline.Value) is not { } tasks)
            {
                return false;
            }
            var current = _definitions;
            if (current is null || !current.Tasks.SequenceEqual(tasks))
            {
                Volatile.Write(ref _definitions, new(tasks, (current?.Revision ?? 0) + 1));
            }
            return true;
        }
    }

    private (long Start, long End)? Active(long now) =>
        schedule is { Start: long start, End: long end } && now >= start && now < end ? (start, end) : null;

    public WarpathProgress? Read(long pilotId) => ReadSeason(pilotId)?.Progress;

    public WarpathSeasonView? ReadSeason(long pilotId)
    {
        long now = Now;
        if (
            Active(now) is not { } season
            || LiveWorld.Find(database.Path) is not { } live
            || Definitions() is not { Tasks.Length: > 0 } definitions
        )
        {
            return null;
        }
        return live.Economy.Inspect<WarpathSeasonView?>(
            world =>
            {
                if (!world.PilotExists(pilotId))
                {
                    return null;
                }
                var state = AvailableState(world, pilotId, season.Start);
                return new(
                    season.Start,
                    season.End,
                    state is null ? null : Snapshot(state, season.End, definitions, now),
                    Landmark is not null
                );
            },
            new(pilots: [pilotId])
        );
    }

    public WarpathEnrollment? SelectSeason(long pilotId, long seasonId)
    {
        if (
            !schedule.RequireEnrollment
            || seasonId != WarpathSchedule.SeasonId
            || Active(Now) is null
            || LiveWorld.Find(database.Path) is not { } live
            || Definitions() is not { Tasks.Length: > 0 } definitions
        )
        {
            return null;
        }
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        long now = Now;
        if (Active(now) is not { } season || !world.PilotExists(pilotId))
        {
            return null;
        }
        if (world.Set<SavedWarpathProgress>().Find(pilotId, season.Start) is { } enrolled)
        {
            return new(Snapshot(enrolled, season.End, definitions, now), false);
        }
        var state = world.Add(InitialState(pilotId, season.Start, now)).Entity;
        var progress = Snapshot(state, season.End, definitions, now);
        world.Commit();
        return new(progress, true);
    }

    internal void CountMission(WorldAction world, CatalogAgent agent, SavedMission mission, MissionProfile profile, long now)
    {
        if (
            world is not EconomyTransaction
            || Active(now) is not { } season
            || agent.Type != AgentType.Basic
            || agent.DivisionId != MissionRules.SecurityDivision
            || agent.FactionId is not int faction
            || mission.Storyline
            || profile is not { Kind: MissionKind.Combat, DungeonId: > 0 }
            || _baseline.Value is not { Length: > 0 } tasks
            || AvailableState(world, mission.PilotId, season.Start) is not { } state
        )
        {
            return;
        }
        var task = Task(state, tasks);
        if (state.Points < PointCap(season.Start, now) && state.ReadyAt is null && task.FactionIds.Contains(faction))
        {
            state = SaveState(world, state);
            if (++state.Progress == task.Target)
            {
                state.ReadyAt = now;
            }
        }
    }

    public WarpathProgress? ClaimChallenge(long pilotId, long challengeId)
    {
        long now = Now;
        if (
            Active(now) is not { } season
            || LiveWorld.Find(database.Path) is not { } live
            || Definitions() is not { Tasks.Length: > 0 } definitions
        )
        {
            return null;
        }
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        if (
            world.Set<SavedWarpathProgress>().Find(pilotId, season.Start) is not { ReadyAt: not null } state
            || ChallengeId(state) != challengeId
            || state.Points >= PointCap(season.Start, now)
            || world.Pilots.Find(pilotId) is not { } pilot
        )
        {
            return null;
        }
        var task = Task(state, definitions.Tasks);
        if (task.RewardType is int type)
        {
            Grant(world, pilot, state, $"task:{state.Cycle}", type, task.RewardQuantity, now);
        }
        state.Points = Math.Min(PointCap(season.Start, now), state.Points + task.Points);
        state.Cycle++;
        state.Progress = 0;
        state.StartedAt = now;
        state.ReadyAt = null;
        var progress = Snapshot(state, season.End, definitions, now);
        world.Commit();
        return progress;
    }

    public bool ClaimGoal(long pilotId, int index)
    {
        long now = Now;
        if (index < 0 || index >= GoalRewards.Length || Active(now) is not { } season || LiveWorld.Find(database.Path) is not { } live)
        {
            return false;
        }
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        var goal = GoalRewards[index];
        int mask = 1 << index;
        if (
            world.Set<SavedWarpathProgress>().Find(pilotId, season.Start) is not { } state
            || state.Points < goal.Points
            || goal.Points > PointCap(season.Start, now)
            || (state.ClaimedGoals & mask) != 0
            || world.Pilots.Find(pilotId) is not { } pilot
        )
        {
            return false;
        }
        Grant(world, pilot, state, $"goal:{index}", goal.TypeId, goal.Quantity, now);
        state.ClaimedGoals |= mask;
        world.Commit();
        return true;
    }

    public WarpathProgress? RecordObservation(WarpathLandmarkVisit visit)
    {
        if (
            Active(Now) is null
            || Landmark is not { } landmark
            || LiveWorld.Find(database.Path) is not { } live
            || Definitions() is not { Tasks.Length: > 0 } definitions
        )
        {
            return null;
        }

        using var world = live.Economy.Begin(new(pilots: [visit.PilotId], ships: [visit.ShipId], systems: [WarpathLandmark.SystemId]));
        long now = Now;
        if (
            Active(now) is not { } season
            || world.Pilots.Find(visit.PilotId)?.ActiveShipId != visit.ShipId
            || world.Positions.Find(visit.ShipId) is not { SystemId: WarpathLandmark.SystemId } position
            || !(new SpacePosition(position.X, position.Y, position.Z).DistanceTo(landmark.Position) <= WarpathLandmark.ObservationDistance)
            || AvailableState(world, visit.PilotId, season.Start) is not { LandmarkObservedAt: null } state
        )
        {
            return null;
        }

        state = SaveState(world, state);
        state.LandmarkObservedAt = now;
        var result = Snapshot(state, season.End, definitions, now);
        world.Commit();
        return result;
    }

    private void Grant(WorldAction world, Pilot pilot, SavedWarpathProgress state, string reward, int type, int quantity, long now)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        AccountRedemptionStore.Grant(
            world,
            catalog,
            new(pilot.AccountId, $"warpath:{state.SeasonStart}:{state.PilotId}:{reward}", type, quantity, RewardLabel),
            now
        );
    }

    private static WarpathTask[] LoadTasks(CatalogDbContext catalog)
    {
        var source = catalog.Definitions.Pin(CatalogData.Client.Challenges);
        List<WarpathTask> tasks = [];
        for (int type = FirstTemplate; type <= RepeatableTemplate; type++)
        {
            var row = source.GetValueOrDefault((long)type);
            if (
                row
                    is not {
                        AchievementEventType: EventType,
                        ChallengeCategory: "PvE",
                        ChallengeSecurity: "Any",
                        MaxProgress: > 0 and <= int.MaxValue,
                        PointsAwarded: > 0 and <= RewardCap,
                        EventConditions.FactionID: { IsDefaultOrEmpty: false } factions,
                        DisplayNameId: > 0 and <= int.MaxValue,
                        MessageTextId: > 0 and <= int.MaxValue,
                        ProgressTextId: > 0 and <= int.MaxValue
                    }
                || row.NextChallenge != Math.Min(type + 1, RepeatableTemplate)
            )
            {
                return [];
            }
            tasks.Add(
                new(
                    type,
                    (int)row.DisplayNameId.Value,
                    (int)row.MessageTextId.Value,
                    (int)row.ProgressTextId.Value,
                    (int)row.MaxProgress.Value,
                    (int)row.PointsAwarded.Value,
                    (int?)row.Reward?.TypeId,
                    (int)(row.Reward?.Amount ?? 0),
                    factions.Select(id => checked((int)id)).ToArray(),
                    (int)row.NextChallenge.Value,
                    row.ShouldBeActiveOnSeasonStart == 1,
                    row.ShouldOnlyAppearOncePerSeason == 1
                )
            );
        }
        return [.. tasks];
    }

    private SavedWarpathProgress? AvailableState(WorldAction world, long pilotId, long start) =>
        world.Set<SavedWarpathProgress>().Find(pilotId, start) ?? (schedule.RequireEnrollment ? null : InitialState(pilotId, start, start));

    private static SavedWarpathProgress InitialState(long pilotId, long start, long receivedAt) =>
        new()
        {
            PilotId = pilotId,
            SeasonStart = start,
            StartedAt = receivedAt,
        };

    private static SavedWarpathProgress SaveState(WorldAction world, SavedWarpathProgress state) =>
        world.Set<SavedWarpathProgress>().Find(state.PilotId, state.SeasonStart) ?? world.Add(state).Entity;

    private static WarpathTask Task(SavedWarpathProgress state, WarpathTask[] tasks) => tasks[Math.Min(state.Cycle, tasks.Length - 1)];

    private static long ChallengeId(SavedWarpathProgress state) =>
        checked(DateOnly.FromDateTime(DateTime.FromFileTimeUtc(state.SeasonStart)).DayNumber * 1000L + state.Cycle);

    private static int PointCap(long start, long now) => now - start >= ExtensionDelay ? RewardCap : LaunchRewardCap;

    private WarpathProgress Snapshot(SavedWarpathProgress state, long end, TaskDefinitions definitions, long now) =>
        new(
            state.PilotId,
            state.SeasonStart,
            end,
            definitions.Revision,
            state.Points,
            GoalRewards
                .TakeWhile(goal => goal.Points <= PointCap(state.SeasonStart, now))
                .Select(
                    (goal, index) =>
                        new WarpathGoal(
                            index,
                            goal.Points,
                            goal.TypeId,
                            goal.Quantity,
                            state.Points >= goal.Points,
                            (state.ClaimedGoals & (1 << index)) != 0
                        )
                )
                .ToArray(),
            state.Points >= PointCap(state.SeasonStart, now)
                ? null
                : new(ChallengeId(state), Task(state, definitions.Tasks), state.Progress, state.StartedAt, state.ReadyAt),
            Landmark is not null
                ? new(
                    ObservationChallengeBase + DateOnly.FromDateTime(DateTime.FromFileTimeUtc(state.SeasonStart)).DayNumber,
                    s_observationTask,
                    state.LandmarkObservedAt is null ? 0 : 1,
                    state.SeasonStart,
                    null,
                    state.LandmarkObservedAt
                )
                : null
        );
}
