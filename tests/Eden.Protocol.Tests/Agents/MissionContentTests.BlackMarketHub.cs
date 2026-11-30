using Eden.Data.World.Agents;
using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Server;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class MissionContentTests
{
    [Theory]
    [InlineData(1236)]
    [InlineData(1579)]
    public async Task BlackMarketHubReleasesItsCargoAfterDestroyingTheBestower(int missionId)
    {
        const long bestowerObjectId = 673146;
        const int bestowerType = 17626;
        const int cargoType = 16044;
        const int cargoQuantity = 10;
        const int missileBatteryType = 17602;
        using var fixture = Create(missionId, 3, MissionRules.SecurityDivision, live: true);
        var offer = fixture.Accept(fixture.Request());
        Assert.Equal(missionId, offer.MissionId);
        Assert.Equal(325, offer.DungeonId);
        var missions = fixture.Missions;
        var sites = missions.Sites(offer.SystemId);
        Assert.Equal(3, sites.Count);
        var entrance = sites.Single(site => site.RoomId == 15374);
        var guarded = sites.Single(site => site.RoomId == 15376);
        var final = sites.Single(site => site.RoomId == 15375);
        var firstGate = AssertContentGate(entrance, guarded, 673100, requiresClear: false);
        var secondGate = AssertContentGate(guarded, final, 673162, requiresClear: true);
        missions.Arrive(offer.SystemId, entrance.Position);
        Assert.Empty(GatedMissionWave(fixture, offer.Id, 0));
        PlaceInGatedMission(fixture, offer.SystemId, firstGate.Position);
        missions.Arrive(offer.SystemId, missions.Gate(MissionFixture.PilotId, firstGate.Id).Destination);
        PlaceInGatedMission(fixture, offer.SystemId, secondGate.Position);
        Assert.Throws<InvalidDataException>(() => missions.Gate(MissionFixture.PilotId, secondGate.Id));

        var members = GatedMissionWave(fixture, offer.Id, 0);
        Assert.Equal(14, members.Length);
        long[] guards = members.Where(member => member.Required).Select(member => member.Id).ToArray();
        Assert.Equal(10, guards.Length);
        Assert.Equal(4, members.Count(member => !member.Required && member.TypeId == missileBatteryType));
        foreach (long guard in guards[..^1])
        {
            fixture.Kill(guard);
        }
        Assert.Throws<InvalidDataException>(() => missions.Gate(MissionFixture.PilotId, secondGate.Id));
        fixture.Kill(guards[^1]);
        Assert.Equal(4, GatedMissionWave(fixture, offer.Id, 0).Count(member => !member.Required && member.Alive));
        var destination = missions.Gate(MissionFixture.PilotId, secondGate.Id).Destination;
        missions.Arrive(offer.SystemId, destination);
        var escorts = GatedMissionWave(fixture, offer.Id, 1);
        Assert.Equal(6, escorts.Length);
        Assert.All(escorts, member => Assert.False(member.Required));
        long bestower = LiveWorld
            .Find(fixture.Db.Path)!
            .Economy.Inspect(world =>
            {
                var structure = Assert.Single(
                    world.Filter<SavedMissionStructure>(member => member.MissionId == offer.Id && member.Required)
                );
                Assert.Equal(bestowerObjectId, structure.ObjectId);
                Assert.Equal(bestowerType, world.Set<WorldNpc>().Find(structure.NpcId)!.TypeId);
                return structure.NpcId;
            });
        Assert.False(Current(fixture).CombatComplete);
        fixture.Kill(bestower, commit: false);
        Assert.False(Current(fixture).CombatComplete);
        Assert.DoesNotContain(
            missions.Sites(offer.SystemId).SelectMany(site => site.Objects),
            item => MissionContainerRules.IsContainer(item.Id)
        );
        fixture.Kill(bestower);
        Assert.True(Current(fixture).CombatComplete);
        Assert.False(Current(fixture).ObjectiveComplete);

        var recovery = Assert.Single(
            missions.Sites(offer.SystemId).SelectMany(site => site.Objects),
            item => MissionContainerRules.IsContainer(item.Id)
        );
        await LiveWorld.Find(fixture.Db.Path)!.FlushAsync();
        fixture.StopResident();
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        missions = reopened.GetRequiredService<IPilotMissions>();
        Assert.Equal(
            recovery.Id,
            Assert.Single(missions.Sites(offer.SystemId).SelectMany(site => site.Objects), o => MissionContainerRules.IsContainer(o.Id)).Id
        );
        var restored = missions.Current(MissionFixture.PilotId, offer.Agent.Id)!;
        Assert.Equal(offer.Id, restored.Id);
        Assert.True(restored.CombatComplete);
        Assert.False(restored.ObjectiveComplete);
        PlaceInGatedMission(fixture, offer.SystemId, recovery.Position);
        var containers = reopened.GetRequiredService<IPilotMissionContainers>();
        var cargo = Assert.Single(containers.Read(MissionFixture.PilotId, recovery.Id).Items);
        Assert.Equal(cargoType, cargo.TypeId);
        Assert.Equal(cargoQuantity, cargo.Quantity);
        Assert.Equal(MissionFixture.PilotId, cargo.OwnerId);
        long shipId = fixture.Context.Pilot.ShipId;
        containers.Take(MissionFixture.PilotId, shipId, new([cargo.Id], recovery.Id, (int)InventoryFlag.Cargo, null));
        Assert.Empty(containers.Read(MissionFixture.PilotId, recovery.Id).Items);
        Assert.True(missions.Current(MissionFixture.PilotId, offer.Agent.Id)!.ObjectiveComplete);

        fixture.Dock(MissionFixture.StationId);
        var paid = missions.Act(MissionFixture.PilotId, offer.Agent.Id, MissionAction.Complete, offer.Id);
        Assert.Equal(MissionState.Completed, paid.Offer!.State);
        var consumed = Assert.Single(paid.Items);
        Assert.Equal(cargoQuantity, consumed.Previous!.Quantity);
        Assert.Equal(0, consumed.Item.Quantity);
        Assert.Throws<InvalidDataException>(() => missions.Act(MissionFixture.PilotId, offer.Agent.Id, MissionAction.Complete, offer.Id));
        Assert.Empty(missions.Sites(offer.SystemId));
    }

    private static MissionGate AssertContentGate(MissionSite start, MissionSite destination, long objectId, bool requiresClear)
    {
        var gate = Assert.Single(start.Gates);
        Assert.Equal(objectId, gate.DungeonObjectId);
        Assert.Equal(destination.Position, gate.Destination);
        Assert.Equal(requiresClear, gate.RequiresClear);
        return gate;
    }

    private static void PlaceInGatedMission(MissionFixture fixture, int system, SpacePosition position)
    {
        fixture.Db.Store.SetPosition(fixture.Context.Pilot.ShipId, position, system);
        var pilot = fixture.Db.Store.FindPilot(1000001)! with { Position = position };
        fixture.Context.Flight.Relocate(pilot, fixture.Services.GetRequiredService<ISystemObjects>().Load(system));
        fixture.Context.Flight.Snapshot();
    }

    private static (long Id, int TypeId, bool Required, bool Alive)[] GatedMissionWave(MissionFixture fixture, long missionId, int wave) =>
        LiveWorld
            .Find(fixture.Db.Path)!
            .Economy.Inspect(world =>
                world
                    .Filter<SavedMissionMember>(member => member.MissionId == missionId && member.Wave == wave)
                    .OrderBy(member => member.NpcId)
                    .AsEnumerable()
                    .Select(member =>
                    {
                        var npc = world.Set<WorldNpc>().Find(member.NpcId)!;
                        return (member.NpcId, npc.TypeId, member.Required, npc.DestroyedAt is null);
                    })
                    .ToArray()
            );
}
