using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed class MissionGateTests
{
    [Fact]
    public void GatedMissionKeepsEntranceEmptyAndStartsCombatOnlyInDestinationRoom()
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision, live: true);
        var mission = Accept(f, 875);
        var sites = f.Missions.Sites(mission.SystemId);
        Assert.Equal(2, sites.Count);
        var entrance = sites.Single(s => s.Position == mission.Position);
        var room = sites.Single(s => s.Position != mission.Position);
        var gate = Assert.Single(entrance.Gates);
        Assert.Equal(room.Position, gate.Destination);
        Assert.True(entrance.Started);
        Assert.False(room.Started);
        f.Missions.Arrive(mission.SystemId, mission.Position);
        using (WorldDbContext world = new(f.Db.Path))
        {
            Assert.Empty(world.Set<SavedMissionMember>());
        }
        f.Missions.Arrive(mission.SystemId, room.Position);
        f.Missions.Arrive(mission.SystemId, room.Position);
        Assert.True(f.Missions.Sites(mission.SystemId).Single(s => s.RoomId == room.RoomId).Started);
        using (WorldDbContext world = new(f.Db.Path))
        {
            Assert.Equal(8, world.Set<SavedMissionMember>().Count(m => m.MissionId == mission.Id));
            Assert.All(
                world.Set<WorldNpc>().Where(n => n.AnchorKind == NpcAnchorKind.Mission),
                // Pinned anchors are approximately 22 km and 63 km from this room's entry.
                n => Assert.InRange(new SpacePosition(n.X, n.Y, n.Z).DistanceTo(room.Position), 19000, 65000)
            );
        }
        Assert.False(f.Missions.Current(MissionFixture.PilotId, MissionFixture.AgentId)!.ObjectiveComplete);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IndependentRoomWavesSurviveCheckpointAndCompletionRequiresFinalRoom(bool clearFirst)
    {
        using MissionFixture f = new(4, MissionRules.SecurityDivision, live: true);
        Standing(f);
        var mission = Accept(f, 2537);
        var sites = f.Missions.Sites(mission.SystemId);
        Assert.Equal(3, sites.Count);
        var first = sites.Single(s => s.RoomId == 17284);
        var last = sites.Single(s => s.RoomId == 17285);
        f.Missions.Arrive(mission.SystemId, first.Position);
        if (clearFirst)
        {
            KillWave(f, mission.Id, 0);
            KillWave(f, mission.Id, 1);
        }
        Assert.False(f.Missions.Current(MissionFixture.PilotId, MissionFixture.AgentId)!.ObjectiveComplete);
        using (WorldDbContext world = new(f.Db.Path))
        {
            Assert.Equal(clearFirst ? 21 : 13, world.Set<SavedMissionMember>().Count(m => m.MissionId == mission.Id));
            Assert.Equal(clearFirst ? 1 : 0, world.Set<SavedMissionRoom>().Find(mission.Id, first.RoomId)!.Wave);
            Assert.Null(world.Set<SavedMissionRoom>().Find(mission.Id, last.RoomId));
        }
        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        f.StopResident();
        WorldInitialization.Initialize(new(f.Db.Path), f.Clock);
        using var reopened = Eden.Server.ServerServices.Build(new(f.Db.Path), f.Clock);
        var missions = reopened.GetRequiredService<IPilotMissions>();
        missions.Arrive(mission.SystemId, first.Position);
        using (WorldDbContext world = new(f.Db.Path))
        {
            Assert.Equal(clearFirst ? 21 : 13, world.Set<SavedMissionMember>().Count(m => m.MissionId == mission.Id));
        }
        missions.Arrive(mission.SystemId, last.Position);
        if (!clearFirst)
        {
            // An earlier room's delayed trigger must still work after a later room has started.
            KillWave(f, mission.Id, 0);
            using WorldDbContext world = new(f.Db.Path);
            Assert.Equal(1, world.Set<SavedMissionRoom>().Find(mission.Id, first.RoomId)!.Wave);
            Assert.Equal(2, world.Set<SavedMissionRoom>().Find(mission.Id, last.RoomId)!.Wave);
        }
        for (int wave = 2; wave <= 4; wave++)
        {
            KillWave(f, mission.Id, wave);
            if (wave < 4)
            {
                Assert.False(missions.Current(MissionFixture.PilotId, MissionFixture.AgentId)!.ObjectiveComplete);
            }
        }
        Assert.True(missions.Current(MissionFixture.PilotId, MissionFixture.AgentId)!.ObjectiveComplete);
        Assert.Equal(3, missions.Sites(mission.SystemId).Count);
        Assert.All(missions.Sites(mission.SystemId), s => Assert.True(s.Started));
        if (!clearFirst)
        {
            using WorldDbContext world = new(f.Db.Path);
            Assert.Contains(world.Set<WorldNpc>(), n => n.AnchorKind == NpcAnchorKind.Mission && n.DestroyedAt == null);
        }
        var paid = missions.Act(MissionFixture.PilotId, MissionFixture.AgentId, MissionAction.Complete, mission.Id);
        Assert.Empty(missions.Sites(mission.SystemId));
        Assert.Equal(mission.Rewards.IskCents, paid.Offer!.Rewards.IskCents);
        Assert.Throws<InvalidDataException>(() =>
            missions.Act(MissionFixture.PilotId, MissionFixture.AgentId, MissionAction.Complete, mission.Id)
        );
    }

    [Fact]
    public void GateAuthorityRejectsDistanceWrongSystemCapsulesAndClosedSitesWithoutChangingProgress()
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision);
        var mission = Accept(f, 875);
        var gate = Assert.Single(f.Missions.Sites(mission.SystemId).SelectMany(s => s.Gates));
        Move(f, mission.SystemId, gate.Position + new SpacePosition(1_000_000, 0, 0));
        Assert.Throws<InvalidDataException>(() => f.Missions.Gate(MissionFixture.PilotId, gate.Id));
        Move(f, 30000144, gate.Position);
        Assert.Throws<InvalidDataException>(() => f.Missions.Gate(MissionFixture.PilotId, gate.Id));
        Move(f, mission.SystemId, gate.Position);
        Assert.Equal(gate, f.Missions.Gate(MissionFixture.PilotId, gate.Id));
        int shipType = f.Context.Pilot.ShipTypeId;
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Set<Ship>().Find(f.Context.Pilot.ShipId)!.TypeId = 670;
            world.SaveChanges();
        }
        Assert.Throws<InvalidDataException>(() => f.Missions.Gate(MissionFixture.PilotId, gate.Id));
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Set<Ship>().Find(f.Context.Pilot.ShipId)!.TypeId = shipType;
            world.SaveChanges();
            Assert.Empty(world.Set<SavedMissionMember>());
            Assert.Empty(world.Set<SavedMissionRoom>());
            Assert.False(world.Set<SavedMission>().Find(mission.Id)!.ObjectiveComplete);
        }
        f.Dock(MissionFixture.StationId);
        f.Missions.Act(MissionFixture.PilotId, MissionFixture.AgentId, MissionAction.Quit, mission.Id);
        Move(f, mission.SystemId, gate.Position);
        Assert.Throws<InvalidDataException>(() => f.Missions.Gate(MissionFixture.PilotId, gate.Id));
    }

    [Fact]
    public void LegacySingleRoomSaveUpgradesWithoutRespawningKilledEnemies()
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision);
        var mission = f.Accept(f.Request());
        f.Missions.Arrive(mission.SystemId, mission.Position);
        using (WorldDbContext world = new(f.Db.Path))
        {
            f.Kill(world.Set<SavedMissionMember>().First().NpcId);
            world.Database.ExecuteSqlRaw("DROP TABLE WorldMissionRoom; PRAGMA user_version=123;");
        }
        WorldInitialization.Initialize(new(f.Db.Path), f.Clock);
        WorldInitialization.Initialize(new(f.Db.Path), f.Clock);
        f.Missions.Arrive(mission.SystemId, mission.Position);
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(9, saved.Set<SavedMissionMember>().Count());
        Assert.Equal(8, saved.Set<WorldNpc>().Count(n => n.AnchorKind == NpcAnchorKind.Mission && n.DestroyedAt == null));
        Assert.Empty(saved.Set<SavedMissionRoom>());
        Assert.Equal(mission.Rewards.IskCents, saved.Set<SavedMission>().Find(mission.Id)!.IskCents);
        Assert.Equal(WorldMigration.CurrentVersion, saved.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void WarpDisruptionBlocksGateEvenWhenOrdinaryWarpCoreStrengthWouldAllowWarp(bool stabilized, bool whileAligning)
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision);
        var mission = Accept(f, 875);
        var gate = Assert.Single(f.Missions.Sites(mission.SystemId).SelectMany(s => s.Gates));
        Move(f, mission.SystemId, gate.Position);
        var disruption = new DisruptedShip(f.Context.Pilot.ShipId, stabilized) { Active = !whileAligning };
        using var flight = new FlightSession(f.Db.Store, f.Context.Pilot, f.Clock, new(), [], tackle: disruption, missions: f.Missions);
        flight.Snapshot();
        var result = flight.Execute(new FlightCommand.ActivateAccelerationGate(gate.Id));
        if (whileAligning)
        {
            Assert.IsType<PilotCallResult.Success>(result);
            disruption.Active = true;
            flight.RefreshTackle(true);
            Assert.Contains(flight.Updates, u => u.Command is DestinyCommand.Stop);
        }
        else
        {
            Assert.IsType<PilotCallResult.Failure>(result);
            Assert.DoesNotContain(flight.Updates, u => u.Command is DestinyCommand.WarpTo);
        }
        f.Clock.Seconds += 120;
        flight.Checkpoint();
        Assert.InRange(flight.Pilot.Position!.DistanceTo(gate.Position), 0, 2000);
        Assert.False(flight.InWarp);
        using WorldDbContext world = new(f.Db.Path);
        Assert.Empty(world.Set<SavedMissionRoom>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeGateCallStartsWarpAndRejectsInvalidOrUnavailableGates(bool resident)
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision, live: resident);
        var mission = Accept(f, 875);
        var gate = Assert.Single(f.Missions.Sites(mission.SystemId).SelectMany(s => s.Gates));
        Assert.IsType<PilotCallResult.Failure>(f.Call("keeper", "ActivateAccelerationGate", [gate.Id]));
        Move(f, mission.SystemId, gate.Position);
        var monitor = new CombatAnomalyHandler(f.Services.GetRequiredService<ICombatAnomalies>(), f.Missions, f.Clock);
        monitor.Advance(f.Context);
        var gateSlim = Assert.Single(
            f.Context.Flight.Updates.Select(u => u.Command)
                .OfType<DestinyCommand.AddBalls>()
                .SelectMany(addition => addition.Addition.Slims)
                .OfType<StaticSlimItem>(),
            slim => slim.Body.Id == gate.Id
        );
        var slimFields = BlueRead.Fields(Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(gateSlim))).State);
        var axis = Assert.IsType<object?[]>(slimFields["dunDirection"]);
        Assert.Equal(3, axis.Length);
        var modelDirection = new SpacePosition(
            Assert.IsType<double>(axis[0]),
            Assert.IsType<double>(axis[1]),
            Assert.IsType<double>(axis[2])
        );
        Assert.Equal(1, modelDirection.Length, 10);
        foreach (var args in new object?[][] { [], [null], ["gate"], [gate.Id, 1L], [-1L] })
        {
            Assert.IsType<PilotCallResult.Failure>(f.Call("keeper", "ActivateAccelerationGate", args));
        }
        Assert.IsType<PilotCallResult.Failure>(f.Call("keeper", "ActivateAccelerationGate", [gate.Id], new() { ["extra"] = 1L }));
        Assert.Null(MissionFixture.Reply(f.Call("keeper", "ActivateAccelerationGate", [gate.Id], new())));
        Assert.Null(MissionFixture.Reply(f.Call("keeper", "ActivateAccelerationGate", [gate.Id])));
        var warp = Assert.Single(f.Context.Flight.Updates.Select(u => u.Command).OfType<DestinyCommand.WarpTo>());
        var landing = new SpacePosition(warp.X, warp.Y, warp.Z);
        Assert.InRange(landing.DistanceTo(gate.Destination), 0, 2000);
        Assert.Equal(-1, modelDirection.Dot((landing - gate.Position).Unit), 10);
        f.Clock.Seconds += 120;
        f.Context.Flight.Checkpoint();
        Assert.InRange(f.Context.Pilot.Position!.DistanceTo(gate.Destination), 0, 2000);
        f.Missions.Arrive(mission.SystemId, f.Context.Pilot.Position!);
        using WorldDbContext world = new(f.Db.Path);
        Assert.Equal(8, world.Set<SavedMissionMember>().Count(m => m.MissionId == mission.Id));
    }

    [Fact]
    public void MissionDungeonTrackingRestoresCurrentRoomAndPublishesLiveTransitions()
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision, live: true);
        var mission = Accept(f, 875);
        var rooms = f.Missions.Sites(mission.SystemId);
        var entrance = Assert.Single(rooms, room => room.Position == mission.Position);
        var destination = Assert.Single(rooms, room => room.Position != mission.Position);
        var tracker = f.Handler<CombatAnomalyHandler>();
        Assert.Null(Current());

        f.Db.Store.SetPosition(f.Context.Pilot.ShipId, entrance.Position, mission.SystemId);
        f.Context.ChangeShip(f.Db.Store.FindPilot(1000001)!);
        Assert.False(f.Context.Flight.InBallpark);
        AssertCurrent(entrance);
        f.Context.Flight.Snapshot();
        tracker.Advance(f.Context);
        AssertEntry(entrance);

        tracker.Advance(f.Context);
        Assert.Empty(f.Context.NotificationsBeforeFlight);

        Move(f, mission.SystemId, destination.Position);
        tracker.Advance(f.Context);
        AssertCurrent(destination);
        AssertEntry(destination);

        f.Missions.Act(MissionFixture.PilotId, mission.Agent.Id, MissionAction.Quit, mission.Id);
        tracker.Advance(f.Context);
        Assert.Null(Current());
        var exit = Assert.IsType<ExitingExplorationDungeon>(Assert.Single(f.Context.NotificationsBeforeFlight));
        Assert.Equal(entrance.DungeonId, exit.Dungeon);

        object? Current() => MissionFixture.Reply(f.Call("keeper", "GetCurrentDungeonForCharacter", []));

        void AssertCurrent(MissionSite expected)
        {
            var reply = BlueRead.Tuple(Current(), 4);
            Assert.Equal((long?)expected.DungeonId, reply[0]);
            Assert.Equal((long)expected.RoomId, reply[1]);
            Assert.Equal(MissionRules.FirstSiteId + mission.Id, reply[2]);
            Assert.Empty(BlueRead.Fields(reply[3]));
        }

        void AssertEntry(MissionSite expected)
        {
            var entry = Assert.IsType<EnteringMissionDungeon>(Assert.Single(f.Context.NotificationsBeforeFlight));
            var args = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(entry.Arguments)), 5);
            Assert.Equal((long?)expected.DungeonId, args[0]);
            Assert.Equal((long)expected.RoomId, args[1]);
            Assert.Equal(new object?[] { expected.Position.X, expected.Position.Y, expected.Position.Z }, BlueRead.Tuple(args[2], 3));
            Assert.Equal(MissionRules.FirstSiteId + mission.Id, args[3]);
            Assert.Empty(BlueRead.Fields(args[4]));
            f.Context.NotificationsBeforeFlight.Clear();
        }
    }

    [Fact]
    public void NativeGateCallReportsDefendersAndOpensAfterRoomClears()
    {
        using MissionFixture f = new(
            3,
            MissionRules.SecurityDivision,
            live: true,
            configure: catalog => catalog.Database.ExecuteSqlRaw("DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key<>'2470'")
        );
        Standing(f);
        var mission = Accept(f, 2470);
        var guardedPocket = Assert.Single(f.Missions.Sites(mission.SystemId), site => site.Gates.Any(candidate => candidate.RequiresClear));
        var gate = Assert.Single(guardedPocket.Gates, candidate => candidate.RequiresClear);
        f.Missions.Arrive(mission.SystemId, guardedPocket.Position);
        Move(f, mission.SystemId, gate.Position);

        var denial = Assert.IsType<PilotCallResult.NamedFailure>(f.Call("keeper", "ActivateAccelerationGate", [gate.Id]));
        Assert.Equal("DunGateNPCsAround", denial.Name);
        Assert.Empty(BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(denial.Values))));
        Assert.False(f.Context.Flight.InWarp);
        Assert.DoesNotContain(f.Context.Flight.Updates, update => update.Command is DestinyCommand.WarpTo);

        KillWave(f, mission.Id, 0);
        Assert.Null(MissionFixture.Reply(f.Call("keeper", "ActivateAccelerationGate", [gate.Id])));
        var warp = Assert.Single(f.Context.Flight.Updates.Select(update => update.Command).OfType<DestinyCommand.WarpTo>());
        Assert.InRange(new SpacePosition(warp.X, warp.Y, warp.Z).DistanceTo(gate.Destination), 0, 2000);
    }

    [Fact]
    public void DeadspaceWarpsRedirectToEntranceAndRejectInternalBypassesUntilSiteCloses()
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision, live: true);
        var mission = Accept(f, 875);
        var rooms = f.Missions.Sites(mission.SystemId);
        var inner = rooms.Single(s => s.Position != mission.Position);
        var outside = mission.Position + new SpacePosition(MissionGateRules.RoomSpacing * 4, 0, 0);
        Assert.Equal(mission.Position, f.Missions.WarpDestination(mission.SystemId, outside, inner.Position));
        Assert.Throws<InvalidDataException>(() => f.Missions.WarpDestination(mission.SystemId, mission.Position, inner.Position));
        Assert.Throws<InvalidDataException>(() => f.Missions.WarpDestination(mission.SystemId, inner.Position, mission.Position));
        Assert.Equal(outside, f.Missions.WarpDestination(mission.SystemId, inner.Position, outside));
        Assert.Equal(inner.Position, f.Missions.WarpDestination(mission.SystemId + 1, outside, inner.Position));
        var warmed = f.Missions.Sites(mission.SystemId);
        using (var measure = Eden.Infrastructure.Diagnostics.SessionPerformance.Begin("warm deadspace", _ => { }, force: true)!)
        {
            Assert.Equal(mission.Position, f.Missions.WarpDestination(mission.SystemId, outside, inner.Position));
            Assert.Same(warmed, f.Missions.Sites(mission.SystemId));
            Assert.Equal(0, measure.Commands);
            Assert.Equal(0, measure.Connections);
            Assert.Equal(0, measure.FittingCalculations);
        }
        f.Missions.Act(MissionFixture.PilotId, MissionFixture.AgentId, MissionAction.Quit, mission.Id);
        Assert.Equal(inner.Position, f.Missions.WarpDestination(mission.SystemId, outside, inner.Position));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RemoteQuitInvalidatesWarmedMissionSiteAndCombat(bool spawned)
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision, live: true);
        var mission = Accept(f, 875);
        var inner = f.Missions.Sites(mission.SystemId).Single(room => room.Position != mission.Position);
        var outside = mission.Position + new SpacePosition(MissionGateRules.RoomSpacing * 4, 0, 0);
        if (spawned)
        {
            f.Missions.Arrive(mission.SystemId, inner.Position);
        }
        var live = LiveWorld.Find(f.Db.Path)!;
        long? npcId = spawned
            ? live.Economy.Inspect(world => world.Filter<SavedMissionMember>(member => member.MissionId == mission.Id).First().NpcId)
            : null;
        f.Dock(MissionFixture.DestinationId);
        int remoteSystem = f.Context.Pilot.SystemId;
        Assert.NotEqual(mission.SystemId, remoteSystem);
        Assert.DoesNotContain(mission.SystemId, live.ParticipantSystems(new(pilots: [MissionFixture.PilotId])));

        var combat = live.CombatForSystem(mission.SystemId)!;
        LiveWorld.Execute(
            f.Db.Path,
            mission.SystemId,
            () =>
            {
                var rooms = f.Missions.Sites(mission.SystemId);
                Assert.Contains(rooms, room => room.Id == mission.Id && room.Gates.Count != 0);
                Assert.Same(rooms, f.Missions.Sites(mission.SystemId));
                if (npcId is long id)
                {
                    Assert.True(combat.RattingNpc(id, f.Clock.Now)?.Available);
                }
                Assert.Equal(mission.Position, f.Missions.WarpDestination(mission.SystemId, outside, inner.Position));
            },
            nameof(RemoteQuitInvalidatesWarmedMissionSiteAndCombat)
        );

        var quit = LiveWorld.Execute(
            f.Db.Path,
            remoteSystem,
            () => f.Missions.Act(MissionFixture.PilotId, mission.Agent.Id, MissionAction.Quit, mission.Id),
            nameof(RemoteQuitInvalidatesWarmedMissionSiteAndCombat)
        );
        Assert.Equal(MissionState.Quit, quit.Offer!.State);

        LiveWorld.Execute(
            f.Db.Path,
            mission.SystemId,
            () =>
            {
                if (npcId is long id)
                {
                    Assert.False(combat.RattingNpc(id, f.Clock.Now)?.Available == true);
                }
                Assert.Empty(f.Missions.Sites(mission.SystemId));
                Assert.Equal(inner.Position, f.Missions.WarpDestination(mission.SystemId, outside, inner.Position));
            },
            nameof(RemoteQuitInvalidatesWarmedMissionSiteAndCombat)
        );
    }

    [Fact]
    public async Task RemoteQuitDiscardsDeferredNpcStateBeforeSqlProjection()
    {
        const int repairableNpcType = 16981;
        const int repairDurationMilliseconds = 10000;
        using MissionFixture f = new(
            division: MissionRules.SecurityDivision,
            live: true,
            configure: catalog =>
            {
                foreach (
                    var (attribute, value) in new[]
                    {
                        (DogmaAttributeId.EntityArmorRepairAmount, 4),
                        (DogmaAttributeId.EntityArmorRepairDuration, repairDurationMilliseconds),
                        (DogmaAttributeId.EntityArmorRepairDelayChance, 0),
                    }
                )
                {
                    catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO DogmaAttribute VALUES ({(int)attribute},{attribute.ToString()})");
                    catalog.Database.ExecuteSql(
                        $"INSERT OR REPLACE INTO TypeAttribute VALUES ({repairableNpcType},{(int)attribute},{value})"
                    );
                }
            }
        );
        var mission = Accept(f, 875);
        int siteSystem = mission.SystemId;
        var pocket = f.Missions.Sites(siteSystem).Single(room => room.Position != mission.Position);
        f.Missions.Arrive(siteSystem, pocket.Position);
        var live = LiveWorld.Find(f.Db.Path)!;
        long npcId;
        using (var action = live.Economy.Begin(new(systems: [siteSystem])))
        {
            var npc = action
                .Set<WorldNpc>()
                .Where(n => n.EncounterId == MissionRules.FirstSiteId + mission.Id && n.TypeId == repairableNpcType)
                .OrderBy(n => n.Id)
                .First();
            npc.ArmorDamage = 1;
            npcId = npc.Id;
            action.Commit();
        }

        f.Dock(MissionFixture.DestinationId);
        int remoteSystem = f.Context.Pilot.SystemId;
        Assert.NotEqual(siteSystem, remoteSystem);
        Assert.DoesNotContain(siteSystem, live.ParticipantSystems(new(pilots: [MissionFixture.PilotId])));
        long now = f.Clock.Now;
        var combat = live.CombatForSystem(siteSystem)!;
        var repair = LiveWorld.Execute(
            f.Db.Path,
            siteSystem,
            () => combat.RattingNpc(npcId, now),
            nameof(RemoteQuitDiscardsDeferredNpcStateBeforeSqlProjection)
        );
        Assert.Equal(now + repairDurationMilliseconds * TimeSpan.TicksPerMillisecond, repair!.RepairState.ArmorReadyAt);
        Assert.Equal(0, live.Economy.Peek<WorldNpc>(npcId)!.ArmorRepairAt);

        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ManualResetEventSlim release = new();
        var holder = Task.Run(() =>
        {
            using var owner = live.Enter("paused mission site", siteSystem);
            entered.SetResult();
            Assert.True(release.Wait(TimeSpan.FromSeconds(15)));
        });
        Task<MissionUpdate>? quit = null;
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            quit = Task.Run(() =>
                LiveWorld.Execute(
                    f.Db.Path,
                    remoteSystem,
                    () => f.Missions.Act(MissionFixture.PilotId, mission.Agent.Id, MissionAction.Quit, mission.Id),
                    nameof(RemoteQuitDiscardsDeferredNpcStateBeforeSqlProjection)
                )
            );
            Assert.Equal(MissionState.Quit, (await quit.WaitAsync(TimeSpan.FromSeconds(5))).Offer!.State);
        }
        finally
        {
            release.Set();
            await holder.WaitAsync(TimeSpan.FromSeconds(10));
            if (quit is not null)
            {
                await quit.WaitAsync(TimeSpan.FromSeconds(10));
            }
        }

        // This legacy SQL read projects dirty combat before the site runs another frame.
        using WorldDbContext world = new(f.Db.Path) { Participants = new(systems: [siteSystem]) };
        var retired = world.Set<WorldNpc>().Single(n => n.Id == npcId);
        Assert.Equal(now, retired.RetiredAt);
        Assert.Equal(0, retired.ArmorRepairAt);
    }

    [Theory]
    [InlineData(1084, 2, true)]
    [InlineData(2926, 1, false)]
    public void UngatedMissionAllowsDirectWarpInAndAppliesItsInternalWarpPolicy(int missionId, int level, bool deadspace)
    {
        using MissionFixture f = new(
            level,
            MissionRules.SecurityDivision,
            live: true,
            configure: catalog =>
                catalog.Database.ExecuteSql($"DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key!={missionId}")
        );
        Standing(f);
        var mission = f.Accept(f.Request());
        Assert.Equal(missionId, mission.MissionId);
        var room = Assert.Single(f.Missions.Sites(mission.SystemId));
        Assert.Empty(room.Gates);
        Assert.Equal(deadspace, room.Deadspace);
        var offset = new SpacePosition(200_000, 0, 0);
        var origin = room.Position - offset;
        var destination = room.Position + offset;
        var outside = room.Position + new SpacePosition(1_000_000, 0, 0);
        Assert.Equal(destination, f.Missions.WarpDestination(mission.SystemId, outside, destination));
        Assert.Equal(outside, f.Missions.WarpDestination(mission.SystemId, origin, outside));
        if (deadspace)
        {
            Assert.Throws<InvalidDataException>(() => f.Missions.WarpDestination(mission.SystemId, origin, destination));
        }
        else
        {
            Assert.Equal(destination, f.Missions.WarpDestination(mission.SystemId, origin, destination));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FlightOwnerRedirectsInnerWarpIncludingStandoffAcrossThePocketBoundary(bool boundary)
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision);
        var mission = Accept(f, 875);
        var inner = f.Missions.Sites(mission.SystemId).Single(s => s.Position != mission.Position);
        var origin = inner.Position + new SpacePosition(MissionGateRules.RoomSpacing * 4, 0, 0);
        Move(f, mission.SystemId, origin);
        var anchor = boundary ? inner.Position - new SpacePosition(300_000, 0, 0) : inner.Position;
        double range = boundary ? 100_000 : 0;
        float radius = f.Context.Pilot.Flight.ShipRadius;
        FlightCommand.WarpToPoint order = new(-1, anchor, range);
        // The requested boundary anchor is outside the pocket, but its standoff would land inside it.
        Assert.Same(PilotCallResult.None, f.Context.Flight.Execute(order));
        var warp = Assert.Single(f.Context.Flight.Updates.Select(u => u.Command).OfType<DestinyCommand.WarpTo>());
        SpacePosition landing = new(warp.X, warp.Y, warp.Z);
        var nominal = WarpCourse.NominalLandingPoint(radius, origin, mission.Position, 0);
        Assert.InRange(landing.DistanceTo(nominal), 0, WarpCourse.LandingVariance);
        Assert.True(landing.DistanceTo(inner.Position) > 1_000_000);
        f.Context.Flight.Updates.Clear();
        Assert.Same(PilotCallResult.None, f.Context.Flight.Execute(order));
        Assert.Empty(f.Context.Flight.Updates);
    }

    [Theory]
    [InlineData(2500, 25, false, true)]
    [InlineData(2500.01, 25, false, false)]
    [InlineData(0, 29, false, false)]
    [InlineData(0, 485, false, false)]
    [InlineData(0, 25, true, false)]
    public void TypedGateRulesEnforceRangeShipAndRoomLocks(double gap, int shipGroup, bool locked, bool allowed)
    {
        MissionGate gate = new(1, SpacePosition.Zero, 100, new(1_000_000, 0, 0), locked);
        void Validate() => MissionGateRules.Validate(new(100 + 10 + gap, 0, 0), 10, shipGroup, gate, cleared: false);
        if (allowed)
        {
            Validate();
        }
        else
        {
            Assert.Throws<InvalidDataException>(Validate);
        }
    }

    [Fact]
    public void TypedRoomProgressWaitsForRequiredWavesAndHandlesLateOrRepeatedTriggers()
    {
        MissionEnemyProgress trigger = new(1, 0, true, true, false);
        MissionEnemyProgress survivor = new(2, 0, false, true, false);
        Assert.Equal(new(true, false), MissionEncounterRules.Killed(trigger, 0, 1, [trigger, survivor], new HashSet<long> { 2 }, false));
        Assert.Equal(new(false, false), MissionEncounterRules.Killed(trigger, 1, null, [trigger, survivor], new HashSet<long> { 2 }, true));
        Assert.Equal(new(false, false), MissionEncounterRules.Killed(survivor, 0, null, [trigger, survivor], new HashSet<long>(), false));
        Assert.Equal(new(false, true), MissionEncounterRules.Killed(survivor, 0, null, [trigger, survivor], new HashSet<long>(), true));
        Assert.Equal(
            new(false, true),
            MissionEncounterRules.Killed(
                trigger with
                {
                    CompletesMission = true,
                },
                0,
                1,
                [trigger, survivor],
                new HashSet<long> { 2 },
                false
            )
        );
    }

    private sealed class DisruptedShip(long shipId, bool stabilized) : IPilotTackle
    {
        public bool Active { get; set; } = true;

        public IReadOnlyList<TackleEffect> Incoming(long target) =>
            Active
                ?
                [
                    new(
                        1,
                        2,
                        new(3, 4, DogmaEffect.WarpDisruptor, 10000, 0, 20000, 1, 0, 0, 0),
                        new(shipId, TackleTargetKind.Ship),
                        0,
                        long.MaxValue
                    ),
                ]
                : [];

        public IReadOnlyDictionary<DogmaAttributeId, double> ShipAttributes(long pilotId) =>
            new Dictionary<DogmaAttributeId, double>
            {
                [DogmaAttributeId.WarpScrambleStatus] = stabilized || !Active ? 0 : 1,
                [DogmaAttributeId.MaxVelocity] = 100,
            };

        public void Sweep(long now) { }

        public void Stop(long pilotId, long ship, long moduleId) { }

        public void Cancel(long pilotId, long ship) { }

        public void Disconnect(long pilotId, long ship) { }

        public TackleActivation Activate(
            long pilotId,
            long moduleId,
            DogmaEffect effect,
            TackleTarget? target,
            IReadOnlySet<long> lockedTargets,
            long now
        ) => throw new NotSupportedException();
    }

    private static MissionOffer Accept(MissionFixture f, int missionId)
    {
        for (int i = 0; i < 10; i++)
        {
            var offer = f.Accept(f.Request());
            if (offer.MissionId == missionId)
            {
                return offer;
            }
            f.Missions.Act(MissionFixture.PilotId, MissionFixture.AgentId, MissionAction.Quit, offer.Id);
        }
        throw new InvalidOperationException("Mission is absent from the agent pool.");
    }

    private static void Standing(MissionFixture f)
    {
        using WorldDbContext world = new(f.Db.Path);
        world.Add(
            new SavedNpcStanding
            {
                PilotId = MissionFixture.PilotId,
                SourceId = 1000044,
                Value = 8,
            }
        );
        world.SaveChanges();
    }

    private static void KillWave(MissionFixture f, long missionId, int wave)
    {
        using WorldDbContext world = new(f.Db.Path);
        var ids = world.Set<SavedMissionMember>().Where(m => m.MissionId == missionId && m.Wave == wave).Select(m => m.NpcId).ToArray();
        Assert.NotEmpty(ids);
        foreach (long id in ids)
        {
            f.Kill(id);
        }
    }

    private static void Move(MissionFixture f, int systemId, SpacePosition position)
    {
        f.Db.Store.SetPosition(f.Context.Pilot.ShipId, position, systemId);
        f.Context.ChangeShip(f.Db.Store.FindPilot(1000001)!);
        f.Context.Flight.Snapshot();
    }
}
