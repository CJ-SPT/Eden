using Eden.Data.World.Agents;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Market;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Server;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class MissionContentTests
{
    private const int StopTheThiefLevelTwo = 913;
    private const int StopTheThiefLevelThree = 914;
    private const int StopTheThiefLevelFour = 915;
    private const int Thief = 11593;
    private const int Reports = 3814;
    private const int MercenaryOverlord = 12464;
    private const int MercenaryWingman = 16010;
    private const int MercenaryLieutenant = 19769;
    private const int MercenaryCommander = 12835;

    [Theory]
    [InlineData(StopTheThiefLevelTwo, 2, 12)]
    [InlineData(StopTheThiefLevelThree, 3, 6)]
    public async Task LowerLevelStopTheThiefAwardsReportsForTheNamedTargetAndTurnsInOnce(int id, int level, int count)
    {
        using var f = Create(id, level, MissionRules.SecurityDivision, live: true);
        var mission = f.Accept(f.Request());
        Assert.Equal(id, mission.MissionId);
        Assert.Empty(Assert.Single(f.Missions.Sites(mission.SystemId)).Gates);
        Move(f, mission.SystemId, mission.Position);
        f.Missions.Arrive(mission.SystemId, mission.Position);
        var members = ThiefMembers(f, mission.Id);
        Assert.Equal(count, members.Length);
        var thief = Assert.Single(members, member => member.Required);
        Assert.Equal(Thief, thief.TypeId);
        long shipId = f.Context.Pilot.ShipId;
        var inventory = f.Services.GetRequiredService<IPilotInventory>();
        f.Kill(members.First(member => !member.Required).Id);
        Assert.False(Current(f).CombatComplete);
        Assert.DoesNotContain(inventory.List(MissionFixture.PilotId, shipId), item => item.TypeId == Reports);

        f.Kill(thief.Id);
        Assert.True(Current(f).CombatComplete);
        Assert.Contains(ThiefMembers(f, mission.Id), member => !member.Required && member.Alive);
        await AssertThiefReportsAndTurnIn(f, mission, thief.Id, shipId);
    }

    [Fact]
    public async Task LevelFourStopTheThiefOpensReinforcementsOnceAndAwardsReportsOnlyForShadow()
    {
        using var f = Create(StopTheThiefLevelFour, 4, MissionRules.SecurityDivision, live: true);
        var mission = f.Accept(f.Request());
        Assert.Equal(StopTheThiefLevelFour, mission.MissionId);
        Assert.Empty(Assert.Single(f.Missions.Sites(mission.SystemId)).Gates);
        Move(f, mission.SystemId, mission.Position);
        f.Missions.Arrive(mission.SystemId, mission.Position);
        var initial = ThiefMembers(f, mission.Id);
        Assert.Equal(11, initial.Length);
        Assert.All(initial, member => Assert.Equal(0, member.Wave));
        Assert.Equal(6, initial.Count(member => member.TypeId == MercenaryWingman));
        Assert.Equal(4, initial.Count(member => member.TypeId == MercenaryLieutenant));
        var overlord = Assert.Single(initial, member => member.Required);
        Assert.Equal(MercenaryOverlord, overlord.TypeId);
        long shipId = f.Context.Pilot.ShipId;
        var inventory = f.Services.GetRequiredService<IPilotInventory>();
        var inventoryUpdates = f.Handler<CapitalTravelHandler>();
        inventoryUpdates.Advance(f.Context);

        f.Kill(overlord.Id, commit: false);
        Assert.Equal(initial, ThiefMembers(f, mission.Id));
        f.Kill(overlord.Id);
        Assert.False(Current(f).CombatComplete);
        Assert.DoesNotContain(inventory.List(MissionFixture.PilotId, shipId), item => item.TypeId == Reports);
        var afterArrival = ThiefMembers(f, mission.Id);
        f.Missions.Arrive(mission.SystemId, mission.Position);
        Assert.Equal(afterArrival, ThiefMembers(f, mission.Id));

        var reinforcements = afterArrival.Where(member => member.Wave == 1).ToArray();
        Assert.Equal(13, reinforcements.Length);
        Assert.Equal(4, reinforcements.Count(member => member is { TypeId: MercenaryWingman, Name: "Shadow's Wingman" }));
        Assert.Equal(6, reinforcements.Count(member => member is { TypeId: MercenaryCommander, Name: "Shadow's Grunt" }));
        var goons = reinforcements.Where(member => member is { TypeId: MercenaryOverlord, Name: "Shadow's Goon" }).ToArray();
        Assert.Equal(2, goons.Length);
        var shadow = Assert.Single(reinforcements, member => member.Required);
        Assert.Equal(MercenaryOverlord, shadow.TypeId);
        Assert.Equal("Shadow", shadow.Name);
        f.Kill(goons[0].Id);
        Assert.False(Current(f).CombatComplete);
        Assert.False(Current(f).ObjectiveComplete);
        Assert.DoesNotContain(inventory.List(MissionFixture.PilotId, shipId), item => item.TypeId == Reports);

        f.Kill(shadow.Id, commit: false);
        Assert.False(Current(f).ObjectiveComplete);
        Assert.DoesNotContain(inventory.List(MissionFixture.PilotId, shipId), item => item.TypeId == Reports);
        inventoryUpdates.Advance(f.Context);
        Assert.DoesNotContain(f.Context.NotificationsBeforeFlight.OfType<ItemChanged>(), change => change.Item.TypeId == Reports);
        f.Kill(shadow.Id);
        Assert.True(Current(f).CombatComplete);
        Assert.Contains(ThiefMembers(f, mission.Id), member => member.Id == goons[1].Id && member.Alive);
        inventoryUpdates.Advance(f.Context);
        inventoryUpdates.Advance(f.Context);
        var delivered = Assert.Single(f.Context.NotificationsBeforeFlight.OfType<ItemChanged>(), change => change.Item.TypeId == Reports);
        Assert.Equal(MissionFixture.PilotId, delivered.Item.OwnerId);
        Assert.Equal(shipId, delivered.Item.LocationId);
        Assert.Equal(1, delivered.Item.Quantity);
        await AssertThiefReportsAndTurnIn(f, mission, shadow.Id, shipId);
    }

    private static (long Id, int Wave, int TypeId, string? Name, bool Required, bool Alive)[] ThiefMembers(MissionFixture f, long id) =>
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
                        return (member.NpcId, member.Wave, npc.TypeId, npc.Name, member.Required, npc.DestroyedAt is null);
                    })
                    .ToArray()
            );

    private static async Task AssertThiefReportsAndTurnIn(MissionFixture f, MissionOffer mission, long target, long shipId)
    {
        var inventory = f.Services.GetRequiredService<IPilotInventory>();
        var reports = Assert.Single(inventory.List(MissionFixture.PilotId, shipId), item => item.TypeId == Reports);
        Assert.Equal(1, reports.Quantity);
        Assert.Equal((int)InventoryFlag.Cargo, reports.FlagId);
        Assert.True(Current(f).ObjectiveComplete);

        var wrecks = f.Services.GetRequiredService<IWrecks>();
        var wreck = Assert.Single(wrecks.List(mission.SystemId, f.Clock.Now), item => item.SourceId == target);
        Move(f, mission.SystemId, wreck.Position);
        Assert.DoesNotContain(wrecks.Read(MissionFixture.PilotId, wreck.Id, f.Clock.Now).Items, item => item.TypeId == Reports);

        f.Dock(MissionFixture.StationId);
        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        f.StopResident();
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        var missions = reopened.GetRequiredService<IPilotMissions>();
        Assert.True(missions.Current(MissionFixture.PilotId, MissionFixture.AgentId)!.ObjectiveComplete);
        inventory = reopened.GetRequiredService<IPilotInventory>();
        Assert.Equal(reports, Assert.Single(inventory.List(MissionFixture.PilotId, shipId), item => item.TypeId == Reports));
        var update = missions.Act(MissionFixture.PilotId, MissionFixture.AgentId, MissionAction.Complete, mission.Id);
        Assert.Equal(MissionState.Completed, update.Offer!.State);
        Assert.Equal(mission.Rewards.LoyaltyPoints, update.PointsAfter - update.PointsBefore);
        Assert.Throws<InvalidDataException>(() =>
            missions.Act(MissionFixture.PilotId, MissionFixture.AgentId, MissionAction.Complete, mission.Id)
        );
        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        using WorldDbContext world = new(f.Db.Path);
        Assert.Empty(world.Set<OwnedItem>().Where(item => item.TypeId == Reports));
        var payments = world.Set<SavedMarketPayment>().Where(payment => payment.OrderId == mission.Id).ToArray();
        Assert.Equal(
            mission.Rewards.IskCents,
            Assert.Single(payments, payment => payment.Kind == WalletEntryType.AgentMissionReward).AmountCents
        );
        Assert.Equal(
            mission.Bonus!.IskCents,
            Assert.Single(payments, payment => payment.Kind == WalletEntryType.AgentMissionTimeBonusReward).AmountCents
        );
        Assert.Empty(missions.Sites(mission.SystemId));
    }
}
