using Eden.Data.World.Agents;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Market;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;
using Eden.Server;
using Eden.World.Agents;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class MissionContentTests
{
    private const int AttackOfTheDrones = 3060;
    private const int RogueDroneFaction = 500025;
    private const int AttackOfTheDronesRoom = 14355;

    // The pinned spawn anchors are distinct. Allow formation spacing and separation from scenery and other hulls.
    private const double AttackDroneSpawnTolerance = 6500;

    [Fact]
    public async Task AttackOfTheDronesSpawnsOnlyTheDestroyedOpeningShipsWaveAcrossCheckpoint()
    {
        using var f = Create(AttackOfTheDrones, 4, MissionRules.SecurityDivision, live: true);
        var mission = f.Accept(f.Request());
        Assert.Equal(AttackOfTheDrones, mission.MissionId);
        Assert.Null(mission.Cargo);
        Assert.Null(mission.Retrieval);
        var site = Assert.Single(f.Missions.Sites(mission.SystemId));
        Assert.Equal(AttackOfTheDronesRoom, site.RoomId);
        Assert.False(site.Deadspace);
        Assert.False(site.Started);
        Assert.Empty(site.Gates);
        Assert.Empty(AttackDroneMembers(f, mission.Id));
        using CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath);
        var room = Assert.Single(MissionCatalog.Find(catalog, AttackOfTheDrones).Rooms);
        long[] openingAnchors = [611864, 611879, 611894, 611910];

        Move(f, mission.SystemId, site.Position);
        f.Missions.Arrive(mission.SystemId, site.Position);
        var opening = AttackDroneMembers(f, mission.Id);
        Assert.Equal([0, 1, 2, 3], opening.Select(member => member.Slot));
        Assert.Equal([18078, 18078, 18073, 18073], opening.Select(member => member.TypeId));
        Assert.All(opening, member => Assert.Equal(0, member.Wave));
        foreach (var member in opening)
        {
            AssertNearAnchor(member, openingAnchors[member.Slot]);
        }

        f.Kill(opening[3].Id, commit: false);
        Assert.Equal(opening, AttackDroneMembers(f, mission.Id));
        f.Kill(opening[3].Id);
        var fourthWave = AttackDroneMembers(f, mission.Id);
        Assert.Equal([0, 4], fourthWave.Select(member => member.Wave).Distinct());
        Assert.Contains(fourthWave, member => member.Id == opening[2].Id && member.Alive);
        AssertWave(fourthWave, 4, 611915, [18075, 3747], 3);
        f.Kill(fourthWave.First(member => member.Wave == 4).Id);
        Assert.Equal([0, 4], AttackDroneMembers(f, mission.Id).Select(member => member.Wave).Distinct());

        f.Kill(opening[0].Id);
        var checkpoint = AttackDroneMembers(f, mission.Id);
        Assert.Equal([0, 1, 4], checkpoint.Select(member => member.Wave).Distinct());
        Assert.Contains(checkpoint, member => member.Id == opening[1].Id && member.Alive);
        AssertWave(checkpoint, 1, 611866, [3748, 18070], 2);
        Assert.False(Current(f).ObjectiveComplete);

        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        f.StopResident();
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        var missions = reopened.GetRequiredService<IPilotMissions>();
        Assert.Equal(checkpoint, AttackDroneMembers(f, mission.Id));
        Assert.Throws<InvalidDataException>(() => f.Kill(opening[3].Id));
        missions.Arrive(mission.SystemId, site.Position);
        Assert.Equal(checkpoint, AttackDroneMembers(f, mission.Id));

        f.Kill(opening[2].Id);
        var thirdWave = AttackDroneMembers(f, mission.Id);
        Assert.Equal([0, 1, 3, 4], thirdWave.Select(member => member.Wave).Distinct());
        AssertWave(thirdWave, 3, 611899, [23488], 3);
        f.Kill(opening[1].Id);
        var roster = AttackDroneMembers(f, mission.Id);
        Assert.Equal([0, 1, 2, 3, 4], roster.Select(member => member.Wave).Distinct());
        AssertWave(roster, 2, 611882, [23478, 23479], 2);
        Assert.Equal(26, roster.Length);
        Assert.All(
            roster,
            member =>
            {
                Assert.True(member.Required);
                Assert.Equal(RogueDroneFaction, member.FactionId);
            }
        );

        var remaining = roster.Where(member => member.Alive).ToArray();
        foreach (var member in remaining.SkipLast(1))
        {
            f.Kill(member.Id);
        }
        var unfinished = missions.Current(MissionFixture.PilotId, MissionFixture.AgentId)!;
        Assert.False(unfinished.CombatComplete);
        Assert.False(unfinished.ObjectiveComplete);
        f.Kill(remaining[^1].Id);
        var ready = missions.Current(MissionFixture.PilotId, MissionFixture.AgentId)!;
        Assert.True(ready.CombatComplete);
        Assert.True(ready.ObjectiveComplete);

        f.Dock(MissionFixture.StationId);
        var update = missions.Act(MissionFixture.PilotId, MissionFixture.AgentId, MissionAction.Complete, mission.Id);
        Assert.Equal(MissionState.Completed, update.Offer!.State);
        Assert.Equal(mission.Rewards.LoyaltyPoints, update.PointsAfter - update.PointsBefore);
        Assert.Throws<InvalidDataException>(() =>
            missions.Act(MissionFixture.PilotId, MissionFixture.AgentId, MissionAction.Complete, mission.Id)
        );
        Assert.Empty(missions.Sites(mission.SystemId));
        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        using WorldDbContext store = new(f.Db.Path);
        var payments = store.Set<SavedMarketPayment>().Where(payment => payment.OrderId == mission.Id).ToArray();
        Assert.Equal(
            mission.Rewards.IskCents,
            Assert.Single(payments, payment => payment.Kind == WalletEntryType.AgentMissionReward).AmountCents
        );
        Assert.Equal(
            mission.Bonus!.IskCents,
            Assert.Single(payments, payment => payment.Kind == WalletEntryType.AgentMissionTimeBonusReward).AmountCents
        );

        void AssertNearAnchor(AttackDrone member, long anchorId)
        {
            var anchor = Assert.Single(room.SpawnAnchors, candidate => candidate.ObjectId == anchorId);
            var expected = mission.Position + room.Position + anchor.Position;
            Assert.InRange(member.Home.DistanceTo(expected), 0, AttackDroneSpawnTolerance);
        }

        void AssertWave(AttackDrone[] members, int wave, long anchorId, int[] escortTypes, int battleships)
        {
            var spawned = members.Where(member => member.Wave == wave).ToArray();
            Assert.Equal(3 + battleships, spawned.Length);
            Assert.Equal(3, spawned.Count(member => escortTypes.Contains(member.TypeId)));
            Assert.Equal(battleships, spawned.Count(member => member.TypeId is 23500 or 23501));
            Assert.All(spawned, member => AssertNearAnchor(member, anchorId));
        }
    }

    private static AttackDrone[] AttackDroneMembers(MissionFixture f, long id) =>
        LiveWorld
            .Find(f.Db.Path)!
            .Economy.Inspect(action =>
                action
                    .Filter<SavedMissionMember>(member => member.MissionId == id)
                    .OrderBy(member => member.Wave)
                    .ThenBy(member => member.NpcId)
                    .AsEnumerable()
                    .Select(member =>
                    {
                        var npc = action.Set<WorldNpc>().Find(member.NpcId)!;
                        return new AttackDrone(
                            npc.Id,
                            member.Wave,
                            npc.SpawnSlot,
                            npc.TypeId,
                            npc.FactionId,
                            member.Required,
                            npc.DestroyedAt is null,
                            new(npc.HomeX!.Value, npc.HomeY!.Value, npc.HomeZ!.Value)
                        );
                    })
                    .ToArray()
            );

    private sealed record AttackDrone(
        long Id,
        int Wave,
        int Slot,
        int TypeId,
        int FactionId,
        bool Required,
        bool Alive,
        SpacePosition Home
    );
}
