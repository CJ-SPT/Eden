using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Exploration;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class MissionContentTests
{
    private const long SmugglerPilot = MissionFixture.PilotId;
    private const int SerpentisSmugglersOne = 2541;
    private const int SerpentisSmugglersThree = 2543;
    private const int AngelSmugglersFour = 2544;
    private const int BloodSmugglersOne = 2545;
    private const int GuristasSmugglersThree = 2547;
    private const int BloodSmugglersFour = 2548;
    private const int PithumMortifier = 16995;
    private const int PithumInferno = 16991;
    private const int SmugglerMilitants = 25373;
    private const int SmugglerCargoQuantity = 10;
    private const double TransportApproachRange = 15_000;

    private static bool IsNewSmugglerInterception(int id) =>
        id
            is SerpentisSmugglersOne
                or SerpentisSmugglersThree
                or AngelSmugglersFour
                or BloodSmugglersOne
                or GuristasSmugglersThree
                or BloodSmugglersFour;

    [Theory]
    [InlineData(SerpentisSmugglersOne)]
    [InlineData(SerpentisSmugglersThree)]
    [InlineData(AngelSmugglersFour)]
    [InlineData(BloodSmugglersOne)]
    [InlineData(GuristasSmugglersThree)]
    [InlineData(BloodSmugglersFour)]
    public void SmugglerInterceptionUsesPinnedGatesAndCompletesAfterItsConvoy(int id)
    {
        var expected = SmugglerScenario(id);
        using var fixture = Create(id, expected.Level, MissionRules.SecurityDivision, live: true);
        var mission = fixture.Accept(fixture.Request());
        Assert.Equal(id, mission.MissionId);
        Assert.Equal(expected.Dungeon, mission.DungeonId);
        Assert.Equal(expected.Faction, mission.EnemyFactionId);
        Assert.Null(mission.Cargo);
        var objective = Assert.IsType<MissionRetrieval>(mission.Retrieval);
        Assert.Equal(SmugglerMilitants, objective.TypeId);
        Assert.Equal(SmugglerCargoQuantity, objective.Quantity);
        Assert.False(objective.HasCargo);

        var missions = fixture.Missions;
        var rooms = SmugglerRooms(missions, mission, expected);
        PlaceInGatedMission(fixture, mission.SystemId, rooms[0].Position);
        missions.Arrive(mission.SystemId, rooms[0].Position);
        Assert.Empty(GatedMissionWave(fixture, mission.Id, 0));
        var lobbyGate = AssertContentGate(rooms[0], rooms[1], expected.Gates[0], requiresClear: false);
        if (id == SerpentisSmugglersThree)
        {
            AssertSmugglerGateShipList(lobbyGate);
        }
        TraverseSmugglerGate(fixture, missions, mission, lobbyGate);
        if (expected.Gates.Length == 2)
        {
            var inner = AssertContentGate(rooms[1], rooms[2], expected.Gates[1], expected.InnerGateLocked);
            if (id == SerpentisSmugglersThree)
            {
                AssertSmugglerGateShipList(inner);
            }
            var opening = GatedMissionWave(fixture, mission.Id, 0);
            Assert.Equal(expected.Opening, opening.Length);
            if (expected.InnerGateLocked)
            {
                PlaceInGatedMission(fixture, mission.SystemId, inner.Position);
                Assert.Throws<InvalidDataException>(() => missions.Gate(SmugglerPilot, inner.Id));
                for (int wave = 0; wave < expected.ConvoyWave; wave++)
                {
                    var defenders = GatedMissionWave(fixture, mission.Id, wave);
                    Assert.NotEmpty(defenders);
                    Assert.All(defenders, defender => Assert.True(defender.Required));
                    foreach (var defender in defenders)
                    {
                        Assert.Throws<InvalidDataException>(() => missions.Gate(SmugglerPilot, inner.Id));
                        fixture.Kill(defender.Id);
                    }
                }
                Assert.False(Current(fixture).CombatComplete);
            }
            else
            {
                Assert.All(opening, defender => Assert.False(defender.Required));
            }
            TraverseSmugglerGate(fixture, missions, mission, inner);
        }

        var convoy = GatedMissionWave(fixture, mission.Id, expected.ConvoyWave);
        Assert.Equal(expected.Convoy, convoy.Length);
        Assert.Equal(expected.Required, convoy.Count(npc => npc.Required));
        var transports = convoy.Where(npc => npc.TypeId == expected.Transport).ToArray();
        Assert.Equal(2, transports.Length);
        Assert.All(transports, npc => Assert.True(npc.Required));
        long ship = fixture.Context.Pilot.ShipId;
        var inventory = fixture.Services.GetRequiredService<IPilotInventory>();
        Assert.DoesNotContain(inventory.List(SmugglerPilot, ship), item => item.TypeId == SmugglerMilitants);
        var wrecks = fixture.Services.GetRequiredService<IWrecks>();
        for (int index = 0; index < transports.Length; index++)
        {
            fixture.Kill(transports[index].Id);
            var wreck = Assert.Single(wrecks.List(mission.SystemId, fixture.Clock.Now), item => item.SourceId == transports[index].Id);
            PlaceInGatedMission(fixture, mission.SystemId, wreck.Position);
            var items = wrecks.Read(SmugglerPilot, wreck.Id, fixture.Clock.Now).Items;
            if (expected.LootFromBoth || index == transports.Length - 1)
            {
                var cargo = Assert.Single(items, item => item.TypeId == SmugglerMilitants);
                Assert.Equal(SmugglerCargoQuantity, cargo.Quantity);
                wrecks.Take(SmugglerPilot, ship, wreck.Id, [cargo.Id], null, fixture.Clock.Now);
            }
            else
            {
                Assert.DoesNotContain(items, item => item.TypeId == SmugglerMilitants);
            }
            Assert.False(Current(fixture).CombatComplete);
            Assert.False(Current(fixture).ObjectiveComplete);
        }
        Assert.True(Current(fixture).Retrieval!.HasCargo);

        foreach (var escort in convoy.Where(npc => npc.Required && npc.TypeId != expected.Transport))
        {
            Assert.False(Current(fixture).CombatComplete);
            fixture.Kill(escort.Id);
        }
        if (id == GuristasSmugglersThree)
        {
            var escorts = GatedMissionWave(fixture, mission.Id, 4);
            Assert.Equal(10, escorts.Length);
            foreach (var escort in escorts)
            {
                Assert.True(escort.Required);
                Assert.False(Current(fixture).CombatComplete);
                fixture.Kill(escort.Id);
            }
            Assert.Equal(2, GatedMissionWave(fixture, mission.Id, 5).Count(npc => npc.Alive && !npc.Required));
        }
        else if (convoy.Any(npc => !npc.Required))
        {
            Assert.Contains(GatedMissionWave(fixture, mission.Id, expected.ConvoyWave), npc => npc.Alive && !npc.Required);
        }
        Assert.True(Current(fixture).CombatComplete);
        Assert.True(Current(fixture).ObjectiveComplete);

        fixture.Dock(MissionFixture.StationId);
        var update = missions.Act(SmugglerPilot, mission.Agent.Id, MissionAction.Complete, mission.Id);
        Assert.Equal(MissionState.Completed, update.Offer!.State);
        Assert.Equal(mission.Rewards.LoyaltyPoints, update.PointsAfter - update.PointsBefore);
        Assert.Equal(SmugglerCargoQuantity, update.Items.Sum(item => item.Previous!.Quantity - item.Item.Quantity));
        Assert.Equal(
            expected.LootFromBoth ? SmugglerCargoQuantity : 0,
            inventory.List(SmugglerPilot, ship).Where(item => item.TypeId == SmugglerMilitants).Sum(item => item.Quantity)
        );
        Assert.Throws<InvalidDataException>(() => missions.Act(SmugglerPilot, mission.Agent.Id, MissionAction.Complete, mission.Id));
        Assert.Empty(missions.Sites(mission.SystemId));
    }

    [Fact]
    public void SmugglerInterceptionSerpentisPatrolsRespondToLiveTransportProximity()
    {
        var expected = SmugglerScenario(SerpentisSmugglersOne);
        using var fixture = Create(SerpentisSmugglersOne, expected.Level, MissionRules.SecurityDivision, live: true, combatScene: true);
        var mission = fixture.Accept(fixture.Request());
        var missions = fixture.Missions;
        var rooms = SmugglerRooms(missions, mission, expected);
        TraverseSmugglerGate(fixture, missions, mission, AssertContentGate(rooms[0], rooms[1], expected.Gates[0], requiresClear: false));
        var convoy = GatedMissionWave(fixture, mission.Id, 0);
        var transportIds = convoy.Where(npc => npc.TypeId == expected.Transport).Select(npc => npc.Id).Order().ToArray();
        Assert.Equal(2, transportIds.Length);
        var room = missions.Sites(mission.SystemId).Single(site => site.RoomId == rooms[1].RoomId);
        Assert.Equal(transportIds, room.NearbyNpcReinforcements.Select(point => point.NpcId).Distinct().Order());
        Assert.All(room.NearbyNpcReinforcements, point => Assert.Equal(TransportApproachRange, point.Range));

        var encounters = fixture.Services.GetRequiredService<INpcEncounters>();
        var transports = encounters.List(mission.SystemId, fixture.Clock.Now).Where(npc => transportIds.Contains(npc.Id)).ToArray();
        Assert.Equal(2, transports.Length);
        var target = transports[0];
        var awayFromOtherTransport = (target.Position - transports[1].Position).Unit;
        double boundary = TransportApproachRange + fixture.Context.Pilot.Flight.ShipRadius + target.Radius;
        using var scope = fixture.Services.CreateScope();
        var flight = scope.ServiceProvider.GetRequiredService<CombatAnomalyHandler>();
        fixture.Relocate(mission.SystemId, target.Position + awayFromOtherTransport * (boundary + 5));
        flight.Advance(fixture.Context);
        using (var metrics = SessionPerformance.Begin("smuggler transport approach", _ => { }, force: true)!)
        {
            for (int frame = 0; frame < 3; frame++)
            {
                flight.Advance(fixture.Context);
            }
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        Assert.Empty(GatedMissionWave(fixture, mission.Id, 1));
        Assert.Empty(GatedMissionWave(fixture, mission.Id, 2));
        fixture.Relocate(mission.SystemId, target.Position + awayFromOtherTransport * (boundary - 5));
        flight.Advance(fixture.Context);
        var first = GatedMissionWave(fixture, mission.Id, 1);
        var second = GatedMissionWave(fixture, mission.Id, 2);
        Assert.Equal(4, first.Length);
        Assert.Equal(4, second.Length);
        Assert.All(first.Concat(second), npc => Assert.False(npc.Required));
        Assert.Equal(convoy, GatedMissionWave(fixture, mission.Id, 0));
        flight.Advance(fixture.Context);
        Assert.False(missions.TriggerNearbyReinforcements(SmugglerPilot, mission.SystemId, mission.Id));
        Assert.Empty(missions.Sites(mission.SystemId).Single(site => site.RoomId == rooms[1].RoomId).NearbyNpcReinforcements);
        Assert.Equal(first, GatedMissionWave(fixture, mission.Id, 1));
        Assert.Equal(second, GatedMissionWave(fixture, mission.Id, 2));
        Assert.False(Current(fixture).CombatComplete);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void SmugglerInterceptionBloodRaidersReinforceOnTheFirstHitToEitherOptionalDestroyer(int optionalIndex)
    {
        var expected = SmugglerScenario(BloodSmugglersOne);
        using var fixture = Create(BloodSmugglersOne, expected.Level, MissionRules.SecurityDivision, live: true);
        var mission = fixture.Accept(fixture.Request());
        var missions = fixture.Missions;
        var rooms = SmugglerRooms(missions, mission, expected);
        TraverseSmugglerGate(fixture, missions, mission, AssertContentGate(rooms[0], rooms[1], expected.Gates[0], requiresClear: false));
        var convoy = GatedMissionWave(fixture, mission.Id, 0);
        var transport = convoy.First(npc => npc.TypeId == expected.Transport);
        Assert.False(HitSmuggler(fixture, transport.Id, _ => 1).Destroyed);
        Assert.Empty(GatedMissionWave(fixture, mission.Id, 1));
        var optional = convoy.Where(npc => !npc.Required).ToArray();
        Assert.Equal(2, optional.Length);
        Assert.False(HitSmuggler(fixture, optional[optionalIndex].Id, _ => 1, commit: false).Destroyed);
        Assert.Empty(GatedMissionWave(fixture, mission.Id, 1));
        Assert.False(HitSmuggler(fixture, optional[optionalIndex].Id, _ => 1).Destroyed);
        var reinforcements = GatedMissionWave(fixture, mission.Id, 1);
        Assert.Equal(4, reinforcements.Length);
        Assert.All(reinforcements, npc => Assert.False(npc.Required));
        Assert.False(HitSmuggler(fixture, optional[1 - optionalIndex].Id, _ => 1).Destroyed);
        Assert.Equal(reinforcements, GatedMissionWave(fixture, mission.Id, 1));
    }

    [Fact]
    public async Task SmugglerInterceptionGuristasReinforcementsTrackHealthAndClearanceAcrossCheckpoint()
    {
        var expected = SmugglerScenario(GuristasSmugglersThree);
        using var fixture = Create(GuristasSmugglersThree, expected.Level, MissionRules.SecurityDivision, live: true);
        var mission = fixture.Accept(fixture.Request());
        var missions = fixture.Missions;
        var rooms = SmugglerRooms(missions, mission, expected);
        TraverseSmugglerGate(fixture, missions, mission, AssertContentGate(rooms[0], rooms[1], expected.Gates[0], requiresClear: false));
        var opening = GatedMissionWave(fixture, mission.Id, 0);
        Assert.Equal(11, opening.Length);
        var cruiser = Assert.Single(opening, npc => npc.TypeId == PithumMortifier);
        var atArmor = HitSmuggler(fixture, cruiser.Id, defense => defense.Shield);
        Assert.Equal(0, atArmor.Shield);
        Assert.Empty(GatedMissionWave(fixture, mission.Id, 1));
        Assert.True(HitSmuggler(fixture, cruiser.Id, _ => 1).Armor < atArmor.Armor);
        var first = GatedMissionWave(fixture, mission.Id, 1);
        Assert.Equal(3, first.Length);
        Assert.Empty(GatedMissionWave(fixture, mission.Id, 2));

        await LiveWorld.Find(fixture.Db.Path)!.FlushAsync();
        fixture.StopResident();
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        missions = reopened.GetRequiredService<IPilotMissions>();
        missions.Arrive(mission.SystemId, rooms[1].Position);
        Assert.Equal(first, GatedMissionWave(fixture, mission.Id, 1));
        HitSmuggler(fixture, cruiser.Id, _ => 1);
        Assert.Equal(first, GatedMissionWave(fixture, mission.Id, 1));
        Assert.False(HitSmuggler(fixture, first[1].Id, defense => defense.Shield + 1).Destroyed);
        Assert.Equal(6, GatedMissionWave(fixture, mission.Id, 2).Length);

        var inner = AssertContentGate(rooms[1], rooms[2], expected.Gates[1], requiresClear: true);
        PlaceInGatedMission(fixture, mission.SystemId, inner.Position);
        for (int wave = 0; wave <= 2; wave++)
        {
            foreach (var member in GatedMissionWave(fixture, mission.Id, wave))
            {
                Assert.Throws<InvalidDataException>(() => missions.Gate(SmugglerPilot, inner.Id));
                fixture.Kill(member.Id);
            }
        }
        TraverseSmugglerGate(fixture, missions, mission, inner);
        var convoy = GatedMissionWave(fixture, mission.Id, 3);
        Assert.Equal(3, convoy.Length);
        var battlecruiser = Assert.Single(convoy, npc => npc.TypeId != expected.Transport);
        Assert.False(HitSmuggler(fixture, battlecruiser.Id, defense => defense.Shield + defense.Armor).Destroyed);
        Assert.Empty(GatedMissionWave(fixture, mission.Id, 4));
        Assert.False(HitSmuggler(fixture, battlecruiser.Id, _ => 1).Destroyed);
        var escort = GatedMissionWave(fixture, mission.Id, 4);
        Assert.Equal(10, escort.Length);
        fixture.Kill(battlecruiser.Id);
        foreach (var member in escort[..^1])
        {
            fixture.Kill(member.Id);
        }
        Assert.Empty(GatedMissionWave(fixture, mission.Id, 5));
        fixture.Kill(escort[^1].Id);
        var reserve = GatedMissionWave(fixture, mission.Id, 5);
        Assert.Equal(2, reserve.Length);
        Assert.All(reserve, npc => Assert.False(npc.Required));
        var inferno = Assert.Single(reserve, npc => npc.TypeId == PithumInferno);
        Assert.False(HitSmuggler(fixture, inferno.Id, defense => defense.Shield + defense.Armor * 0.69).Destroyed);
        Assert.Empty(GatedMissionWave(fixture, mission.Id, 6));
        Assert.False(HitSmuggler(fixture, inferno.Id, defense => defense.Armor * 0.02).Destroyed);
        var final = GatedMissionWave(fixture, mission.Id, 6);
        Assert.Equal(4, final.Length);
        Assert.All(final, npc => Assert.False(npc.Required));
        Assert.False(missions.Current(SmugglerPilot, mission.Agent.Id)!.ObjectiveComplete);
    }

    private static HullDamage HitSmuggler(MissionFixture fixture, long npcId, Func<HullDefense, double> amount, bool commit = true)
    {
        var live = LiveWorld.Find(fixture.Db.Path)!;
        using var action = live.Economy.Begin(new(pilots: [SmugglerPilot], resources: [new(SharedSimulationResource.Npc, npcId)]));
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
        var npc = action.Set<WorldNpc>().Find(npcId)!;
        var pilot = action.Pilots.Find(SmugglerPilot)!;
        var profile = new NpcProfileCatalog().Read(catalog, npc.TypeId);
        var result = NpcDamagePersistence.Apply(
            action,
            catalog,
            npc,
            pilot,
            pilot.ActiveShipId,
            profile.Attributes,
            new DamageVector(amount(profile.Defense), 0, 0, 0),
            fixture.Clock.Now,
            bypassResistances: true
        );
        Assert.True(result.Applied > 0);
        if (commit)
        {
            action.Commit();
        }
        return result.Health.Remaining;
    }

    private static MissionSite[] SmugglerRooms(IPilotMissions missions, MissionOffer offer, SmugglerLayout expected)
    {
        var sites = missions.Sites(offer.SystemId);
        Assert.Equal(expected.Rooms.Length, sites.Count);
        return expected.Rooms.Select(room => Assert.Single(sites, site => site.RoomId == room)).ToArray();
    }

    private static void TraverseSmugglerGate(MissionFixture fixture, IPilotMissions missions, MissionOffer mission, MissionGate gate)
    {
        PlaceInGatedMission(fixture, mission.SystemId, gate.Position);
        Assert.Equal(gate.Destination, missions.Gate(SmugglerPilot, gate.Id).Destination);
        Assert.Empty(missions.ActivateGate(SmugglerPilot, gate.Id, gate.Destination).Items);
        PlaceInGatedMission(fixture, mission.SystemId, gate.Destination);
        missions.Arrive(mission.SystemId, gate.Destination);
    }

    private static void AssertSmugglerGateShipList(MissionGate gate)
    {
        var hulls = Assert.IsType<InventoryTypeList>(gate.Access.AllowedShips);
        Assert.Contains(237L, hulls.IncludedGroups);
        Assert.Contains(27L, hulls.IncludedGroups);
        Assert.DoesNotContain(29L, hulls.IncludedGroups);
        Assert.DoesNotContain(547L, hulls.IncludedGroups);
    }

    // Pinned dungeon, rooms, gates and personnel transport types from client 3662168.
    private static SmugglerLayout SmugglerScenario(int id) =>
        id switch
        {
            SerpentisSmugglersOne => new(1, 969, 500020, [15299, 15300], [669471], 16168, 0, 0, 5, 5, LootFromBoth: true),
            SerpentisSmugglersThree => new(
                3,
                973,
                500020,
                [10628, 10629, 10630],
                [332802, 332803],
                16168,
                13,
                1,
                25,
                8,
                LootFromBoth: true
            ),
            AngelSmugglersFour => new(4, 975, 500011, [14957, 14958, 14959], [650815, 921342], 16165, 21, 1, 24, 8, InnerGateLocked: true),
            BloodSmugglersOne => new(1, 968, 500012, [15040, 15041], [653809], 16166, 0, 0, 9, 7),
            GuristasSmugglersThree => new(
                3,
                972,
                500010,
                [18407, 18408, 18409],
                [810749, 810751],
                16169,
                11,
                3,
                3,
                3,
                InnerGateLocked: true
            ),
            BloodSmugglersFour => new(4, 974, 500012, [14927, 14928, 14929], [649744, 921343], 16166, 20, 1, 43, 12, InnerGateLocked: true),
            _ => throw new ArgumentOutOfRangeException(nameof(id)),
        };

    private sealed record SmugglerLayout(
        int Level,
        int Dungeon,
        int Faction,
        int[] Rooms,
        long[] Gates,
        int Transport,
        int Opening,
        int ConvoyWave,
        int Convoy,
        int Required,
        bool InnerGateLocked = false,
        bool LootFromBoth = false
    );
}
