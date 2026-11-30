using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Data.World.Information;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.Information;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Targeting;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class GhostCargoScanTests
{
    private const int CargoScanner = 442;
    private const int DataAnalyzer = 22175;
    private const int HighSecurityGhostBand = 0;

    [Fact]
    public void NativeGhostCargoScanPreviewsLicensedBlueprintWithoutReleasingLoot()
    {
        using Fixture f = Prepare();
        long scanner = f.Fit(CargoScanner);
        long analyzer = f.Fit(DataAnalyzer);
        long ship = f.ShipId;
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var exploration = f.Db.Services.GetRequiredService<IPirateExploration>();
        var hacking = f.Db.Services.GetRequiredService<IPilotHacking>();
        var site = GhostSite(exploration, f.Clock.Now);
        var cache = site.Objects.First(o => GhostSiteRules.IsCache(o.TypeId) && !GhostSiteRules.IsBonusCache(o.TypeId));
        int seed = Enumerable.Range(0, 100).First(value => GhostSiteRules.Blueprint(value, HighSecurityGhostBand, cache.TypeId).HasValue);
        int blueprint = GhostSiteRules.Blueprint(seed, HighSecurityGhostBand, cache.TypeId)!.Value;
        const int blueprintCopyQuantity = InventoryWireDefinitions.BlueprintCopyQuantity;
        ScanItem[] expected =
        [
            .. GhostSiteRules.Loot(seed, HighSecurityGhostBand, bonus: false).Select(stack => new ScanItem(stack.TypeId, stack.Quantity)),
            new(blueprint, blueprintCopyQuantity),
        ];
        using (var setup = live.Economy.Begin(new(systems: [site.SystemId])))
        {
            setup.Set<SavedHackingContainer>().Find(cache.Id)!.LootSeed = seed;
            setup.Commit();
        }
        f.Db.Store.SetPosition(ship, cache.Position, site.SystemId);
        var wing = f.Db.Store.FindPilot(1000002)!;
        f.Db.Store.SetPosition(wing.ShipId, cache.Position + new SpacePosition(0, 1500, 0), site.SystemId);
        SharedSpace space = new();
        using PilotCallContext scannerContext = Observer(1000001);
        using PilotCallContext wingContext = Observer(1000002);
        using var scope = f.Db.Services.CreateScope();
        var targets = scope.ServiceProvider.GetRequiredService<TargetingHandler>();
        var handler = scope.ServiceProvider.GetRequiredService<InformationHandler>();
        var activation = scope.ServiceProvider.GetRequiredService<ModuleActivationHandler>();
        Assert.NotNull(scannerContext.Flight.FindTarget(cache.Id));
        Assert.IsType<PilotCallResult.Success>(targets.Call(scannerContext, "dogmaIM", "AddTarget", [cache.Id]));
        f.Clock.AdvanceElapsed(TimeSpan.FromMinutes(1));
        targets.Advance(scannerContext);
        Assert.True(targets.IsLocked(cache.Id));
        Assert.IsType<PilotCallResult.Success>(
            activation.Call(scannerContext, "dogmaIM", "Activate", [scanner, "cargoScan", cache.Id, 0L])
        );
        long deadline = live.Economy.Inspect(world => world.Set<SavedInformationCycle>().Find(scanner)!.ReadyAt);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - f.Clock.Now - 1));
        handler.Advance(scannerContext);
        Assert.Empty(scannerContext.Notifications.OfType<CargoScanCompleted>());
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        handler.Advance(scannerContext);
        handler.Advance(scannerContext);

        var notification = Assert.Single(scannerContext.Notifications.OfType<CargoScanCompleted>());
        var payload = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(notification.Arguments)), 2);
        Assert.Equal(cache.Id, payload[0]);
        var rows = Assert.IsType<List<object?>>(payload[1]).Select(item => BlueRead.Tuple(item, 2)).ToArray();
        Assert.Equal((long)blueprintCopyQuantity, Assert.Single(rows, row => Equals(row[0], (long)blueprint))[1]);
        Assert.Equal(expected.OrderBy(stack => stack.TypeId), notification.Scan.Cargo.OrderBy(stack => stack.TypeId));
        Assert.Empty(wingContext.Notifications.OfType<CargoScanCompleted>());
        live.Economy.Inspect(world =>
        {
            var saved = world.Set<SavedHackingContainer>().Find(cache.Id)!;
            Assert.False(saved.Hacked);
            Assert.Equal(seed, saved.LootSeed);
            Assert.Null(world.Set<SavedHackingAttempt>().Find(f.PilotId));
            Assert.Null(world.Set<SavedExplorationSite>().Find(site.Id)!.ResponseAt);
            Assert.Empty(world.Filter<OwnedItem>(item => item.LocationId == cache.Id));
            return true;
        });
        Assert.Throws<InvalidDataException>(() => hacking.Read(f.PilotId, cache.Id, f.Clock.Now));

        var contact = hacking.Begin(f.PilotId, analyzer, cache.Id, new HashSet<long> { cache.Id }, f.Clock.Now);
        HackingBoard winning = new(
            [
                new(2, new(0, 0), HackingNode.Segment, HackingSubsystem.None, Hidden: false),
                new(3, new(1, 0), HackingNode.Core, HackingSubsystem.LowCore, 20, 10, false),
            ],
            [],
            90,
            25,
            25
        );
        using (var setup = live.Economy.Begin(new(systems: [site.SystemId], pilots: [f.PilotId])))
        {
            setup.Set<SavedHackingAttempt>().Find(f.PilotId)!.ContactJson = JsonSerializer.Serialize(contact with { Board = winning });
            setup.Commit();
        }
        var result = hacking.Act(f.PilotId, new(HackingActionKind.Click, new(1, 0)), f.Clock.Now);
        Assert.Equal(HackingOutcome.Won, result.Current.Outcome);
        var rewards = hacking.Read(f.PilotId, cache.Id, f.Clock.Now).Items;
        var awarded = Assert.Single(rewards, item => item.TypeId == blueprint);
        Assert.True(awarded.Singleton);
        Assert.Equal(1, awarded.BlueprintRuns);
        Assert.Equal(1, awarded.Quantity);
        Assert.Equal(
            expected.OrderBy(stack => stack.TypeId),
            rewards
                .Select(item => new ScanItem(item.TypeId, item.BlueprintCopy ? blueprintCopyQuantity : item.Quantity))
                .OrderBy(stack => stack.TypeId)
        );

        PilotCallContext Observer(long accountId)
        {
            var pilot = f.Db.Store.FindPilot(accountId)!;
            PilotCallContext context = new(
                accountId,
                pilot.Account,
                [pilot],
                p => new(f.Db.Store, p, f.Clock, space, site.Objects),
                pilot.PilotId,
                SignedSettings.Empty
            );
            context.Select(pilot);
            context.Flight.Snapshot();
            return context;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GhostCargoScanRechecksResponseDeadlineAndPreservesBonusCaches(bool bonus)
    {
        using Fixture f = Prepare();
        long scanner = f.Fit(CargoScanner);
        long ship = f.ShipId;
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var exploration = f.Db.Services.GetRequiredService<IPirateExploration>();
        var scannerStore = f.Db.Services.GetRequiredService<IPilotInformation>();
        var site = GhostSite(exploration, f.Clock.Now);
        var cache = site.Objects.First(o => GhostSiteRules.IsCache(o.TypeId) && GhostSiteRules.IsBonusCache(o.TypeId) == bonus);
        f.Db.Store.SetPosition(ship, cache.Position, site.SystemId);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(GhostSiteRules.VisibleCountdown));
        var paid = scannerStore.Begin(f.PilotId, scanner, DogmaEffect.CargoScan, cache.Id, new HashSet<long> { cache.Id }, f.Clock.Now);
        long deadline = paid.Cycle.ReadyAt;
        using (var setup = live.Economy.Begin(new(systems: [site.SystemId])))
        {
            var saved = setup.Set<SavedExplorationSite>().Find(site.Id)!;
            saved.ResponseAt = deadline - GhostSiteRules.VisibleCountdown;
            setup.Commit();
        }
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - f.Clock.Now - 1));
        Assert.True(scannerStore.IsActive(paid.Cycle));
        Assert.Throws<InvalidDataException>(() => scannerStore.Complete(f.PilotId, scanner, deadline, f.Clock.Now));
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        if (bonus)
        {
            var response = scannerStore.Complete(f.PilotId, scanner, deadline, f.Clock.Now);
            var cargo = Assert.IsType<CargoScan>(response.Cargo);
            Assert.Equal(cache.Id, cargo.TargetId);
            Assert.Equal(new ScanItem(57450, 1), Assert.Single(cargo.Cargo));
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => scannerStore.Complete(f.PilotId, scanner, deadline, f.Clock.Now));
            scannerStore.Stop(f.PilotId, scanner, deadline);
            Assert.Throws<InvalidDataException>(() =>
                scannerStore.Begin(f.PilotId, scanner, DogmaEffect.CargoScan, cache.Id, new HashSet<long> { cache.Id }, f.Clock.Now)
            );
        }
        live.Economy.Inspect(world =>
        {
            Assert.False(world.Set<SavedExplorationSite>().Find(site.Id)!.Detonated);
            Assert.False(world.Set<SavedHackingContainer>().Find(cache.Id)!.Destroyed);
            Assert.Empty(world.Filter<OwnedItem>(item => item.LocationId == cache.Id));
            return true;
        });
    }

    private static Fixture Prepare()
    {
        Fixture f = new();
        PassiveCatalogFixture.LoadHacking(f.CatalogPath);
        PassiveCatalogFixture.LoadDedAndGhost(f.CatalogPath);
        PassiveCatalogFixture.LoadInformation(f.CatalogPath);
        return f;
    }

    private static CombatAnomaly GhostSite(IPirateExploration exploration, long now) =>
        Assert.Single(exploration.Signatures(CombatAnomalyRules.SystemId, now), site => site.Exploration == ExplorationKind.Ghost);
}
