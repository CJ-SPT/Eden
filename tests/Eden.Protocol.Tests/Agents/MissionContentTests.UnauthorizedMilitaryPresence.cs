using Eden.Data.World.Agents;
using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Server;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class MissionContentTests
{
    private const long PresencePilot = MissionFixture.PilotId;
    private const int GuristasPresenceOne = 2389;
    private const int GallentePresenceOne = 2392;
    private const int AmmatarPresenceTwo = 2395;
    private const int AngelPresenceTwo = 2396;
    private const int BloodPresenceTwo = 2397;
    private const int SerpentisPresenceThree = 2399;
    private const int BloodPresenceFour = 2402;
    private const int AngelPresenceFour = 2403;
    private const int GallentePresenceFour = 2404;
    private const int CaldariPresenceFour = 2405;
    private const int GallenteIssuerCorporation = 1000120;
    private const int PithiInvader = 16997;
    private const int PithiSaboteur = 17002;
    private const int PithiDespoiler = 16987;
    private const int PresenceMarines = 3810;
    private const int PresenceMilitants = 25373;
    private const int PresenceCargoQuantity = 10;

    private static bool IsUnauthorizedMilitaryPresence(int id) =>
        id
            is GuristasPresenceOne
                or GallentePresenceOne
                or AmmatarPresenceTwo
                or AngelPresenceTwo
                or BloodPresenceTwo
                or SerpentisPresenceThree
                or BloodPresenceFour
                or AngelPresenceFour
                or GallentePresenceFour
                or CaldariPresenceFour;

    [Theory]
    [InlineData(GuristasPresenceOne)]
    [InlineData(GallentePresenceOne)]
    [InlineData(AmmatarPresenceTwo)]
    [InlineData(AngelPresenceTwo)]
    [InlineData(BloodPresenceTwo)]
    [InlineData(SerpentisPresenceThree)]
    [InlineData(BloodPresenceFour)]
    [InlineData(AngelPresenceFour)]
    [InlineData(GallentePresenceFour)]
    [InlineData(CaldariPresenceFour)]
    public void UnauthorizedMilitaryPresenceUsesPinnedGatesAndTransportWreckForTurnIn(int id)
    {
        var expected = UnauthorizedPresence(id);
        using var fixture = Create(
            id,
            expected.Level,
            MissionRules.SecurityDivision,
            live: true,
            issuerCorporation: id == CaldariPresenceFour ? GallenteIssuerCorporation : null
        );
        var mission = fixture.Accept(fixture.Request());
        Assert.Equal(id, mission.MissionId);
        Assert.Equal(expected.Dungeon, mission.DungeonId);
        Assert.Equal(expected.Faction, mission.EnemyFactionId);
        Assert.Null(mission.Cargo);
        var objective = Assert.IsType<MissionRetrieval>(mission.Retrieval);
        Assert.Equal(expected.Cargo, objective.TypeId);
        Assert.Equal(PresenceCargoQuantity, objective.Quantity);
        Assert.False(objective.HasCargo);

        var missions = fixture.Missions;
        var rooms = UnauthorizedPresenceRooms(missions, mission, expected);
        ArriveAtPresenceRoom(fixture, missions, mission, rooms[0]);
        for (int index = 0; index < expected.Gates.Length; index++)
        {
            var gate = AssertContentGate(rooms[index], rooms[index + 1], expected.Gates[index], expected.LockedGate);
            if (expected.LockedGate)
            {
                PlaceInGatedMission(fixture, mission.SystemId, gate.Position);
                long[] guards = PresenceMembers(fixture, mission.Id).Where(npc => npc.Required).Select(npc => npc.Id).ToArray();
                Assert.Equal(7, guards.Length);
                Assert.Throws<InvalidDataException>(() => missions.Gate(PresencePilot, gate.Id));
                foreach (long guard in guards.SkipLast(1))
                {
                    fixture.Kill(guard);
                }
                Assert.Throws<InvalidDataException>(() => missions.Gate(PresencePilot, gate.Id));
                fixture.Kill(guards[^1]);
                Assert.False(Current(fixture).CombatComplete);
            }
            else if (id == GallentePresenceOne && index == 1)
            {
                Assert.Equal(12, PresenceMembers(fixture, mission.Id).Count(npc => npc.Required && npc.Alive));
            }
            EnterPresenceGate(fixture, missions, mission, gate, rooms[index + 1]);
        }

        if (expected.ConvoyDelay > 0)
        {
            Assert.DoesNotContain(PresenceMembers(fixture, mission.Id), npc => npc.TypeId == expected.Transport);
            fixture.Clock.Seconds += expected.ConvoyDelay;
            fixture.Services.GetRequiredService<IMissionReinforcements>().Advance();
        }
        if (id == GuristasPresenceOne)
        {
            var saboteur = Assert.Single(PresenceMembers(fixture, mission.Id), npc => npc.TypeId == PithiSaboteur);
            fixture.Kill(saboteur.Id);
        }
        var roster = PresenceMembers(fixture, mission.Id);
        Assert.Equal(expected.Required, roster.Count(npc => npc.Required));
        var transports = roster.Where(npc => npc.TypeId == expected.Transport).ToArray();
        Assert.Equal(id == CaldariPresenceFour ? 2 : 1, transports.Length);
        Assert.All(transports, npc => Assert.True(npc.Required));
        Assert.False(Current(fixture).CombatComplete);

        long ship = fixture.Context.Pilot.ShipId;
        var inventory = fixture.Services.GetRequiredService<IPilotInventory>();
        Assert.DoesNotContain(inventory.List(PresencePilot, ship), item => item.TypeId == expected.Cargo);
        var wrecks = fixture.Services.GetRequiredService<IWrecks>();
        if (transports.Length == 2)
        {
            var first = DestroyPresenceTransport(fixture, mission, wrecks, transports[0].Id);
            Assert.DoesNotContain(first.Items, item => item.TypeId == expected.Cargo);
            Assert.False(Current(fixture).CombatComplete);
        }
        var recovered = DestroyPresenceTransport(fixture, mission, wrecks, transports[^1].Id);
        var cargo = Assert.Single(recovered.Items, item => item.TypeId == expected.Cargo);
        Assert.Equal(PresenceCargoQuantity, cargo.Quantity);
        Assert.DoesNotContain(inventory.List(PresencePilot, ship), item => item.TypeId == expected.Cargo);
        Assert.False(Current(fixture).ObjectiveComplete);

        wrecks.Take(PresencePilot, ship, recovered.Container.Id, [cargo.Id], null, fixture.Clock.Now);
        var aboard = Assert.Single(inventory.List(PresencePilot, ship), item => item.TypeId == expected.Cargo);
        Assert.Equal(PresenceCargoQuantity, aboard.Quantity);
        Assert.True(Current(fixture).Retrieval!.HasCargo);
        long[] remaining = PresenceMembers(fixture, mission.Id).Where(npc => npc.Required && npc.Alive).Select(npc => npc.Id).ToArray();
        Assert.Equal(remaining.Length == 0, Current(fixture).ObjectiveComplete);
        foreach (long guard in remaining)
        {
            fixture.Kill(guard);
        }
        var ready = Current(fixture);
        Assert.True(ready.CombatComplete);
        Assert.True(ready.ObjectiveComplete);
        if (id != GallentePresenceOne)
        {
            Assert.Contains(PresenceMembers(fixture, mission.Id), npc => !npc.Required && npc.Alive);
        }

        fixture.Dock(MissionFixture.StationId);
        var update = missions.Act(PresencePilot, mission.Agent.Id, MissionAction.Complete, mission.Id);
        Assert.Equal(MissionState.Completed, update.Offer!.State);
        Assert.Equal(mission.Rewards.LoyaltyPoints, update.PointsAfter - update.PointsBefore);
        var consumed = Assert.Single(update.Items);
        Assert.Equal(cargo.Id, consumed.Item.Id);
        Assert.Equal(PresenceCargoQuantity, consumed.Previous!.Quantity);
        Assert.Equal(0, consumed.Item.Quantity);
        Assert.Throws<InvalidDataException>(() => missions.Act(PresencePilot, mission.Agent.Id, MissionAction.Complete, mission.Id));
        Assert.Empty(missions.Sites(mission.SystemId));
    }

    [Fact]
    public async Task UnauthorizedMilitaryPresenceGuristasReinforcementsStayLocalAndSurviveCheckpoint()
    {
        using var fixture = Create(GuristasPresenceOne, 1, MissionRules.SecurityDivision, live: true);
        var mission = fixture.Accept(fixture.Request());
        var expected = UnauthorizedPresence(GuristasPresenceOne);
        var missions = fixture.Missions;
        var rooms = UnauthorizedPresenceRooms(missions, mission, expected);
        ArriveAtPresenceRoom(fixture, missions, mission, rooms[0]);
        Assert.Empty(PresenceMembers(fixture, mission.Id));
        var firstGate = AssertContentGate(rooms[0], rooms[1], expected.Gates[0], requiresClear: false);
        EnterPresenceGate(fixture, missions, mission, firstGate, rooms[1]);
        var opening = PresenceMembers(fixture, mission.Id);
        Assert.Equal(5, opening.Length);
        var invader = Assert.Single(opening, npc => npc.TypeId == PithiInvader);
        fixture.Kill(opening.First(npc => npc.Id != invader.Id).Id);
        var firstKill = PresenceMembers(fixture, mission.Id);
        Assert.Equal(5, firstKill.Length);
        fixture.Kill(invader.Id, commit: false);
        Assert.Equal(firstKill, PresenceMembers(fixture, mission.Id));
        fixture.Kill(invader.Id);
        var initialReinforcements = PresenceMembers(fixture, mission.Id);
        Assert.Equal([5, 6], initialReinforcements.GroupBy(npc => npc.Wave).Select(wave => wave.Count()));
        Assert.All(initialReinforcements, npc => Assert.False(npc.Required));
        Assert.DoesNotContain(initialReinforcements, npc => npc.TypeId == expected.Transport);

        var secondGate = AssertContentGate(rooms[1], rooms[2], expected.Gates[1], requiresClear: false);
        EnterPresenceGate(fixture, missions, mission, secondGate, rooms[2]);
        var secondPocket = PresenceMembers(fixture, mission.Id);
        Assert.Equal(13, secondPocket.Length);
        fixture.Kill(Assert.Single(secondPocket, npc => npc.TypeId == PithiDespoiler).Id);
        var checkpoint = PresenceMembers(fixture, mission.Id);
        Assert.Equal(13, checkpoint.Length);
        var saboteur = Assert.Single(checkpoint, npc => npc.TypeId == PithiSaboteur);
        Assert.True(saboteur.Alive);

        await LiveWorld.Find(fixture.Db.Path)!.FlushAsync();
        fixture.StopResident();
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        missions = reopened.GetRequiredService<IPilotMissions>();
        missions.Arrive(mission.SystemId, rooms[2].Position);
        Assert.Equal(checkpoint, PresenceMembers(fixture, mission.Id));
        Assert.Throws<InvalidDataException>(() => fixture.Kill(invader.Id));
        fixture.Kill(saboteur.Id);
        var convoy = PresenceMembers(fixture, mission.Id);
        Assert.Equal([5, 6, 2, 7], convoy.GroupBy(npc => npc.Wave).Select(wave => wave.Count()));
        Assert.Equal(expected.Transport, Assert.Single(convoy, npc => npc.Required).TypeId);
        Assert.Throws<InvalidDataException>(() => fixture.Kill(saboteur.Id));
        Assert.Equal(convoy, PresenceMembers(fixture, mission.Id));
    }

    [Theory]
    [InlineData(AngelPresenceTwo)]
    [InlineData(BloodPresenceFour)]
    public async Task UnauthorizedMilitaryPresenceTimedConvoyKeepsItsRoomArrivalDeadlineAcrossCheckpoint(int id)
    {
        var expected = UnauthorizedPresence(id);
        using var fixture = Create(id, expected.Level, MissionRules.SecurityDivision, live: true);
        var mission = fixture.Accept(fixture.Request());
        var missions = fixture.Missions;
        var rooms = UnauthorizedPresenceRooms(missions, mission, expected);
        var scheduler = fixture.Services.GetRequiredService<IMissionReinforcements>();
        ArriveAtPresenceRoom(fixture, missions, mission, rooms[0]);
        fixture.Clock.Seconds += expected.ConvoyDelay;
        scheduler.Advance();
        Assert.Empty(PresenceTimers(fixture, mission.Id));
        Assert.DoesNotContain(PresenceMembers(fixture, mission.Id), npc => npc.TypeId == expected.Transport);

        var gate = AssertContentGate(rooms[0], rooms[1], expected.Gates[0], requiresClear: false);
        EnterPresenceGate(fixture, missions, mission, gate, rooms[1]);
        long due = Assert.Single(PresenceTimers(fixture, mission.Id));
        Assert.Equal(fixture.Clock.Now + TimeSpan.FromSeconds(expected.ConvoyDelay).Ticks, due);
        var before = PresenceMembers(fixture, mission.Id);
        Assert.NotEmpty(before);
        Assert.All(before, npc => Assert.False(npc.Required));
        fixture.Clock.Seconds += expected.ConvoyDelay - 1;
        scheduler.Advance();
        Assert.Equal(before, PresenceMembers(fixture, mission.Id));

        await LiveWorld.Find(fixture.Db.Path)!.FlushAsync();
        fixture.StopResident();
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        missions = reopened.GetRequiredService<IPilotMissions>();
        scheduler = reopened.GetRequiredService<IMissionReinforcements>();
        missions.Arrive(mission.SystemId, rooms[1].Position);
        Assert.Equal(due, Assert.Single(PresenceTimers(fixture, mission.Id)));
        Assert.Equal(before, PresenceMembers(fixture, mission.Id));
        fixture.Clock.Seconds++;
        scheduler.Advance();
        var after = PresenceMembers(fixture, mission.Id);
        Assert.Equal(expected.Required, after.Count(npc => npc.Required));
        Assert.True(Assert.Single(after, npc => npc.TypeId == expected.Transport).Required);
        Assert.Empty(PresenceTimers(fixture, mission.Id));
        scheduler.Advance();
        Assert.Equal(after, PresenceMembers(fixture, mission.Id));
        Assert.False(missions.Current(PresencePilot, mission.Agent.Id)!.ObjectiveComplete);
    }

    private static MissionSite[] UnauthorizedPresenceRooms(IPilotMissions missions, MissionOffer offer, PresenceScenario expected)
    {
        var sites = missions.Sites(offer.SystemId);
        Assert.Equal(expected.Rooms.Length, sites.Count);
        return expected.Rooms.Select(room => Assert.Single(sites, site => site.RoomId == room)).ToArray();
    }

    private static void ArriveAtPresenceRoom(MissionFixture fixture, IPilotMissions missions, MissionOffer mission, MissionSite room)
    {
        PlaceInGatedMission(fixture, mission.SystemId, room.Position);
        missions.Arrive(mission.SystemId, room.Position);
    }

    private static void EnterPresenceGate(
        MissionFixture fixture,
        IPilotMissions missions,
        MissionOffer mission,
        MissionGate gate,
        MissionSite destination
    )
    {
        PlaceInGatedMission(fixture, mission.SystemId, gate.Position);
        Assert.Equal(gate.Destination, missions.Gate(PresencePilot, gate.Id).Destination);
        Assert.Empty(missions.ActivateGate(PresencePilot, gate.Id, gate.Destination).Items);
        ArriveAtPresenceRoom(fixture, missions, mission, destination);
    }

    private static WreckInventory DestroyPresenceTransport(MissionFixture fixture, MissionOffer mission, IWrecks wrecks, long npcId)
    {
        fixture.Kill(npcId);
        var wreck = Assert.Single(wrecks.List(mission.SystemId, fixture.Clock.Now), item => item.SourceId == npcId);
        PlaceInGatedMission(fixture, mission.SystemId, wreck.Position);
        return wrecks.Read(PresencePilot, wreck.Id, fixture.Clock.Now);
    }

    private static PresenceNpc[] PresenceMembers(MissionFixture fixture, long id) =>
        LiveWorld
            .Find(fixture.Db.Path)!
            .Economy.Inspect(action =>
                action
                    .Filter<SavedMissionMember>(row => row.MissionId == id)
                    .OrderBy(row => row.Wave)
                    .ThenBy(row => row.NpcId)
                    .AsEnumerable()
                    .Select(row =>
                    {
                        var npc = action.Set<WorldNpc>().Find(row.NpcId)!;
                        return new PresenceNpc(npc.Id, row.Wave, npc.TypeId, row.Required, npc.DestroyedAt is null);
                    })
                    .ToArray()
            );

    private static long[] PresenceTimers(MissionFixture fixture, long id) =>
        LiveWorld
            .Find(fixture.Db.Path)!
            .Economy.Inspect(action =>
                action.Filter<SavedMissionReinforcement>(row => row.MissionId == id).Select(row => row.DueAt).ToArray()
            );

    // Room, gate, transport and cargo identities are pinned to client build 3662168.
    private static PresenceScenario UnauthorizedPresence(int id) =>
        id switch
        {
            GuristasPresenceOne => new(1, 943, 500010, [14879, 14881, 14880], [647163, 647319], 16169, PresenceMilitants, 1),
            GallentePresenceOne => new(1, 945, 500004, [14843, 14845, 14844], [645566, 645669], 16160, PresenceMarines, 25),
            AmmatarPresenceTwo => new(2, 940, 500007, [14978, 14979], [651943], 16164, PresenceMarines, 7),
            AngelPresenceTwo => new(2, 873, 500011, [14974, 14975], [651560], 16165, PresenceMilitants, 7, ConvoyDelay: 20),
            BloodPresenceTwo => new(2, 939, 500012, [15060, 15061], [654594], 16166, PresenceMilitants, 7),
            SerpentisPresenceThree => new(3, 953, 500020, [15048, 15049], [654042], 16168, PresenceMilitants, 1),
            BloodPresenceFour => new(4, 902, 500012, [14980, 14981], [652084], 16166, PresenceMilitants, 11, ConvoyDelay: 5),
            AngelPresenceFour => new(4, 961, 500011, [15052, 15053], [654473], 16165, PresenceMilitants, 19, LockedGate: true),
            GallentePresenceFour => new(4, 960, 500004, [14984, 14985], [652252], 16160, PresenceMarines, 13),
            CaldariPresenceFour => new(4, 959, 500001, [14982, 14983], [652202], 16162, PresenceMarines, 15),
            _ => throw new ArgumentOutOfRangeException(nameof(id)),
        };

    private sealed record PresenceNpc(long Id, int Wave, int TypeId, bool Required, bool Alive);

    private sealed record PresenceScenario(
        int Level,
        int Dungeon,
        int Faction,
        int[] Rooms,
        long[] Gates,
        int Transport,
        int Cargo,
        int Required,
        bool LockedGate = false,
        int ConvoyDelay = 0
    );
}
