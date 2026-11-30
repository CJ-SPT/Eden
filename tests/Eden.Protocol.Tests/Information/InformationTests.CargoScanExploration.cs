using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Data.World.Information;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Docking;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.Information;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Targeting;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Information;

public sealed partial class InformationTests
{
    [Theory]
    [InlineData(ExplorationKind.Data, 22175)]
    [InlineData(ExplorationKind.Relic, 22177)]
    public void NativeCargoScanPreviewsStableExplorationLootAndThenReadsOnlyRemainingItems(ExplorationKind kind, int analyzerType)
    {
        using var f = Prepare();
        PassiveCatalogFixture.LoadHacking(f.CatalogPath);
        long scanner = f.Fit(442);
        long analyzer = f.Fit(analyzerType);
        var exploration = f.Db.Services.GetRequiredService<IPirateExploration>();
        var hacking = f.Db.Services.GetRequiredService<IPilotHacking>();
        var site = Assert.Single(exploration.Signatures(CombatAnomalyRules.SystemId, f.Clock.Now), row => row.Exploration == kind);
        var container = site.Objects[0];
        f.Db.Store.SetPosition(f.ShipId, container.Position, site.SystemId);
        var pilot = f.Db.Store.FindPilot(1000001)!;

        using LiveWorld live = new(new WorldDatabase(f.Db.Path), f.Clock, _ => { });
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(f.Db.Store, p, f.Clock, new SharedSpace(), site.Objects),
            42,
            SignedSettings.Empty
        );
        context.Select(pilot);
        context.Flight.Snapshot();
        using var scope = f.Db.Services.CreateScope();
        var services = scope.ServiceProvider;
        var activation = services.GetRequiredService<ModuleActivationHandler>();
        var information = services.GetRequiredService<InformationHandler>();
        var handler = services.GetRequiredService<HackingHandler>();
        var inventory = services.GetRequiredService<InventoryTransfers>();
        Lock(f, context, services.GetRequiredService<TargetingHandler>(), container.Id);

        var before = ContainerState();
        var preview = Scan();
        Assert.NotEmpty(preview);
        Assert.Equal(preview, Scan());
        Assert.Equal(before, ContainerState());
        Assert.IsType<PilotCallResult.Failure>(handler.Call(context, "invbroker", "GetInventoryFromId", [container.Id]));
        live.Economy.Inspect(world =>
        {
            Assert.Empty(world.Filter<OwnedItem>(item => item.LocationId == container.Id));
            Assert.Null(world.Set<SavedHackingAttempt>().Find(pilot.PilotId));
            return true;
        });

        Assert.IsType<PilotCallResult.Success>(activation.Call(context, "dogmaIM", "Activate", [analyzer, "doHacking", container.Id, 0L]));
        var start = Assert.Single(context.Notifications.OfType<HackingTurnCompleted>()).Contact;
        HackingBoard board = new(
            [
                new(2, new(0, 0), HackingNode.Segment, HackingSubsystem.None, Hidden: false),
                new(3, new(1, 0), HackingNode.Core, HackingSubsystem.LowCore, 20, 10, false),
            ],
            [],
            90,
            25,
            25
        );
        using (var world = live.Economy.Begin())
        {
            world.Set<SavedHackingAttempt>().Find(pilot.PilotId)!.ContactJson = JsonSerializer.Serialize(start with { Board = board });
            world.Commit();
        }
        Assert.IsType<PilotCallResult.Success>(handler.Call(context, "hackingMgr", "ClickedOnTile", [new object[] { 1L, 0L }]));
        Assert.Equal(HackingOutcome.Won, context.Notifications.OfType<HackingTurnCompleted>().Last().Board.Outcome);
        var awarded = hacking.Read(pilot.PilotId, container.Id, f.Clock.Now).Items;
        Assert.Equal(preview, Totals(awarded.Select(item => (item.TypeId, item.Quantity))));

        Assert.IsType<PilotCallResult.Success>(
            inventory.Move(context, "@ship", new([awarded[0].Id], container.Id, (int)InventoryFlag.Cargo, 1))
        );
        var remaining = hacking.Read(pilot.PilotId, container.Id, f.Clock.Now).Items;
        var afterTake = Scan();
        Assert.Equal(Totals(remaining.Select(item => (item.TypeId, item.Quantity))), afterTake);
        Assert.Equal(preview.Sum(item => item.Quantity) - 1, afterTake.Sum(item => item.Quantity));

        (int Seed, bool Hacked, bool Destroyed, bool Empty, long Owner, int Failures, long? Response, long Expiry) ContainerState() =>
            live.Economy.Inspect(world =>
            {
                var row = world.Set<SavedHackingContainer>().Find(container.Id)!;
                var savedSite = world.Set<SavedExplorationSite>().Find(row.SiteId)!;
                return (
                    row.LootSeed,
                    row.Hacked,
                    row.Destroyed,
                    row.Empty,
                    row.OwnerId,
                    row.Failures,
                    savedSite.ResponseAt,
                    savedSite.ExpiresAt
                );
            });

        (int TypeId, int Quantity)[] Scan()
        {
            int previous = context.Notifications.OfType<CargoScanCompleted>().Count();
            Assert.IsType<PilotCallResult.Success>(
                activation.Call(context, "dogmaIM", "Activate", [scanner, "cargoScan", container.Id, 0L])
            );
            long deadline = live.Economy.Inspect(world => world.Set<SavedInformationCycle>().Find(scanner)!.ReadyAt);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - f.Clock.Now - 1));
            information.Advance(context);
            Assert.Equal(previous, context.Notifications.OfType<CargoScanCompleted>().Count());
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            information.Advance(context);
            var completion = Assert.Single(context.Notifications.OfType<CargoScanCompleted>().Skip(previous));
            var payload = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(completion.Arguments)), 2);
            Assert.Equal(container.Id, payload[0]);
            return Totals(
                Assert
                    .IsType<List<object?>>(payload[1])
                    .Select(value => BlueRead.Tuple(value, 2))
                    .Select(row => (checked((int)(long)row[0]!), checked((int)(long)row[1]!)))
            );
        }

        static (int TypeId, int Quantity)[] Totals(IEnumerable<(int TypeId, int Quantity)> items) =>
            items
                .GroupBy(item => item.TypeId)
                .OrderBy(group => group.Key)
                .Select(group => (group.Key, group.Sum(item => item.Quantity)))
                .ToArray();
    }
}
