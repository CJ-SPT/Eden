using Eden.Data.World.Inventory;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed partial class CorporationStorageTests
{
    [Fact]
    public async Task BoundGoalDeliveriesAllocateEachItemOnceAndCommitWithOfficeCustody()
    {
        using TestWorld world = new(liveWorld: true);
        int corporation = Prepare(world);
        var office = Rent(world);
        var live = world.Services.GetRequiredService<LiveWorld>();
        var goals = world.Services.GetRequiredService<ICorporationGoals>();
        var containers = world.Services.GetRequiredService<ICargoContainers>();
        var inventory = world.Services.GetRequiredService<IPilotInventory>();
        var leader = new CorporationGoalOwner(1000001, Ceo);
        var participant = new CorporationGoalOwner(1000002, Member);
        var item = PersonalItem(world, Member);
        var wrongOffice = Goal(5, office.Id + 1);
        var exactOffice = Goal(2, office.Id);
        var anyOffice = Goal(8, null, limit: 3);
        const int containerType = 3297;
        using (CatalogDbContext catalog = new(new WorldDatabase(world.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (12,'Cargo Container',2);
                INSERT INTO ItemType(Id,Name,GroupId,Capacity) VALUES (3297,'Small Standard Container',12,120);
                INSERT INTO SourceRecord VALUES('client/types','3297',json_object('volume',100));
                """
            );
        }
        long containerId;
        long spareId;
        using (var action = live.Economy.Begin())
        {
            action.Set<OwnedItem>().Find(item.Id)!.Quantity = 8;
            spareId = action.NextItemId();
            action.Add(
                new OwnedItem
                {
                    Id = spareId,
                    OwnerId = Member,
                    TypeId = item.TypeId,
                    LocationId = StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 1,
                }
            );
            containerId = action.NextItemId();
            action.Add(
                new OwnedItem
                {
                    Id = containerId,
                    OwnerId = Member,
                    LocationId = StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    TypeId = containerType,
                    Quantity = 1,
                    Singleton = true,
                }
            );
            action.Commit();
        }

        using (CorporationTestClient member = new(world, 1000002))
        {
            string officeBinding = Bind(office.Id);
            string containerBinding = Bind(containerId);
            Assert.IsType<PilotCallResult.Failure>(Deposit(officeBinding, StationId, 6));
            Assert.Empty(goals.MyContributions(participant));
            Assert.Empty(goals.DrainNotices(participant.AccountId));
            Assert.Equal(8, OriginalQuantity());
            Assert.Empty(Storage(world).List(Ceo, office.Id, CorporationStorageRules.GoalDeliveriesFlag));

            Assert.Same(PilotCallResult.None, Deposit(officeBinding, StationId, 4));
            Assert.Equal(4, OriginalQuantity());
            Assert.Equal((2UL, CorporationGoalState.Completed), Progress(exactOffice));
            Assert.Equal((2UL, CorporationGoalState.Active), Progress(anyOffice));
            Assert.Equal((0UL, CorporationGoalState.Active), Progress(wrongOffice));
            Assert.IsType<PilotCallResult.Failure>(Deposit(officeBinding, StationId, 4));
            Assert.IsType<PilotCallResult.Failure>(
                member.CallService(
                    officeBinding,
                    "MultiAdd",
                    [new List<object?> { spareId, containerId }, (long)StationId],
                    new() { ["flag"] = (long)CorporationStorageRules.GoalDeliveriesFlag }
                )
            );
            Assert.Equal((2UL, CorporationGoalState.Active), Progress(anyOffice));
            Assert.Contains(inventory.List(Member, StationId), stack => stack.Id == spareId && stack.Quantity == 1);
            Assert.IsType<PilotCallResult.Failure>(
                member.CallService(officeBinding, "List", [(long)CorporationStorageRules.GoalDeliveriesFlag])
            );

            Assert.Same(PilotCallResult.None, member.CallService(containerBinding, "Add", [item.Id, (long)StationId]));
            Assert.Same(PilotCallResult.None, Deposit(officeBinding, containerId, 1));
            Assert.IsType<PilotCallResult.Failure>(Deposit(officeBinding, containerId, 1));
            Assert.Equal((3UL, CorporationGoalState.Active), Progress(anyOffice));
            Assert.Equal(3, Assert.Single(containers.Read(Member, containerId, new()).Items).Quantity);

            string Bind(long id)
            {
                var binding = Assert.IsType<PilotCallResult.Success>(member.CallService("invbroker", "GetInventoryFromId", [id, 0L]));
                return member.Context.ResolveReference(Assert.IsType<BlueObjectReference>(binding.Reply.ToBlue()).Id)!;
            }

            PilotCallResult Deposit(string binding, long source, long quantity) =>
                member.CallService(
                    binding,
                    "Add",
                    [item.Id, source],
                    new() { ["flag"] = (long)CorporationStorageRules.GoalDeliveriesFlag, ["qty"] = quantity }
                );
        }
        await live.FlushAsync();
        world.Services.Dispose();
        using var reopened = ServerServices.Build(new(world.Path), liveWorld: true);
        var contents = reopened.GetRequiredService<ICorporationStorage>().List(Ceo, office.Id, CorporationStorageRules.GoalDeliveriesFlag);
        Assert.Equal(5, contents.Sum(stack => stack.Quantity));
        Assert.All(contents, stack => Assert.Equal(corporation, stack.OwnerId));
        var contributed = reopened.GetRequiredService<ICorporationGoals>().MyContributions(participant);
        Assert.Equal(5UL, contributed.Aggregate(0UL, (sum, entry) => sum + entry.Progress));

        int OriginalQuantity() => inventory.List(Member, StationId).Single(stack => stack.Id == item.Id).Quantity;

        Guid Goal(ulong desired, long? target, ulong? limit = null)
        {
            CorporationGoalMatchGroup itemType = new([new(CorporationGoalMatchField.Type, item.TypeId)]);
            CorporationGoalMatchAlternative match = target is long location
                ? new([itemType, new([new(CorporationGoalMatchField.Office, location)])])
                : new([itemType]);
            var criteria = new CorporationGoalCriteria(ProjectContributionKind.DeliverItem, [match]);
            var goal = goals.Create(leader, new("Supplies", "Deliver supplies", desired, 0, [], 0, null, limit, null, null, criteria));
            return goal.Id;
        }

        (ulong Progress, CorporationGoalState State) Progress(Guid id)
        {
            var goal = goals.Read(leader, id);
            return (goal.CurrentProgress, goal.State);
        }
    }
}
