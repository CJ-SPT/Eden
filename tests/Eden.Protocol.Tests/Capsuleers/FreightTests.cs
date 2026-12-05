using Eden.Data.World.Capsuleers;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Tests.Fixtures;
using Eden.Server;
using Eden.Server.Administration;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Configuration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed class FreightTests
{
    private const int Home = 30000141;

    [Fact]
    public void ShipmentStackLimitChangesNewManifests()
    {
        var goods = Enumerable.Range(1, 20).Select(type => new FreightCommodity(type, 1, 100)).ToArray();
        int[] defaults = Enumerable
            .Range(1, 32)
            .Select(seed => FreightRules.Load((ulong)seed, 0, FreightKind.Ore, goods, 1000).Length)
            .ToArray();
        Assert.Contains(4, defaults);
        foreach (int seed in Enumerable.Range(1, 32))
        {
            Assert.Single(FreightRules.Load((ulong)seed, 0, FreightKind.Ore, goods, 1000, maximumStacks: 1));
        }
    }

    internal static void SetLegacyCargo(WorldDbContext world, WorldDatabase database, long pilot, long ship)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        world.Set<OwnedItem>().Where(i => i.LocationId == ship).ExecuteDelete();
        world.Ships.Find(ship)!.TypeId = HaulingRules.BadgerType;
        world.Add(
            new OwnedItem
            {
                Id = ship + 1,
                OwnerId = pilot,
                TypeId = CapsuleerProvisioningCatalog.FreightOre(catalog),
                LocationId = ship,
                FlagId = (int)InventoryFlag.Cargo,
                Quantity = FreightRules.LegacyOreUnits,
            }
        );
        world.SaveChanges();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task LegacyDockLoadsOneShipmentAndPreservesUnrelatedCargoAcrossRestart(bool customized, bool shipments)
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        if (!shipments)
        {
            var configuration = new WorldConfigurationStore(f.Database, f.Clock);
            var state = configuration.Read();
            var draft = state.Active.Draft;
            configuration.Save(
                state.Generation,
                draft with
                {
                    Settings = draft.Settings with { Capsuleers = draft.Settings.Capsuleers with { TradeGoodsFreight = false } },
                },
                "Disable trade-good shipments"
            );
            WorldInitialization.Initialize(f.Database, f.Clock);
        }
        PassiveCatalogFixture.LoadUtilityHulls(f.Database.CatalogPath);
        using CatalogDbContext catalog = new(f.Database.CatalogPath);
        Assert.True(Enumerable.Range(0, 64).Select(slot => CapsuleerFreight.Hull(catalog, 1, Home, slot)).Distinct().Count() >= 8);
        new CapsuleerProvisioner(f.Database, f.Clock).EnsureSystem(Home);
        long pilot;
        long ship;
        int expectedHull;
        const long personal = 3_000_000_000_001;
        using (WorldDbContext setup = new(f.Database.Path))
        {
            var founder = setup.Set<SavedCapsuleerHauler>().Single();
            pilot = founder.PilotId;
            ship = founder.FounderShipId;
            SetLegacyCargo(setup, f.Database, pilot, ship);
            if (customized)
            {
                setup.Ships.Find(ship)!.Name = "Keep my ship";
            }
            setup.Add(
                new OwnedItem
                {
                    Id = personal,
                    OwnerId = pilot,
                    LocationId = ship,
                    TypeId = 215,
                    Quantity = 7,
                    FlagId = (int)InventoryFlag.Cargo,
                }
            );
            setup.SaveChanges();
            var work = HaulerCheckpoint.Read(founder.Progress)! with
            {
                Freight = null,
                Activity = HaulerActivity.Docked,
                Navigation = new NavigationState().Capture(),
                DueTicks = 0,
            };
            setup.Database.ExecuteSql($"DELETE FROM WorldPosition WHERE ShipId={ship}");
            new HaulerCheckpoint(pilot, work).Apply(setup);
            expectedHull = customized || !shipments ? HaulingRules.BadgerType : CapsuleerFreight.Hull(catalog, 1, Home, 0);
        }
        using (var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true))
        {
            var scheduler = host.GetRequiredService<ICapsuleerScheduler>();
            using var human = host.GetRequiredService<IHumanPresence>().Select(90000001, Home);
            var worker = host.GetRequiredService<CapsuleerHaulerFactory>().Create(pilot);
            var job = scheduler.Jobs().Single(j => j.PilotId == pilot);
            f.Clock.Seconds += 60;
            worker.Execute(job, 60);
            var observed = worker.Read()!;
            Assert.Equal(expectedHull, observed.Pilot.ShipTypeId);
            Assert.Equal(customized || !shipments, observed.Work.Freight is null);
            if (!customized && shipments)
            {
                Assert.NotEmpty(observed.Work.Freight!.Stacks);
            }
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }
        using WorldDbContext saved = new(f.Database.Path);
        Assert.Equal(7, saved.Set<OwnedItem>().Find(personal)!.Quantity);
        Assert.Equal(expectedHull, saved.Ships.Find(ship)!.TypeId);
        var manifest = HaulerCheckpoint.Read(saved.Set<SavedCapsuleerHauler>().Single().Progress)!.Freight;
        if (customized || !shipments)
        {
            Assert.Null(manifest);
            Assert.Equal(FreightRules.LegacyOreUnits, saved.Set<OwnedItem>().Find(ship + 1)!.Quantity);
        }
        else
        {
            Assert.Equal(0, manifest!.Sequence);
            Assert.All(manifest.Stacks, s => Assert.Equal(s.Quantity, saved.Set<OwnedItem>().Find(s.ItemId)!.Quantity));
        }
    }

    [Fact]
    public void ReplayCountsOnlyACommittedOwnedShipmentAtItsDestination()
    {
        const int charge = 215;
        const int destination = 60003760;
        using CapsuleerHaulerTests.Fixture fixture = new();
        var founder = fixture.Founder();
        using var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        var live = host.GetRequiredService<LiveWorld>();
        long pilot = founder.PilotId;
        long ship = founder.FounderShipId;
        FreightManifest manifest;
        using (var setup = live.Economy.Begin())
        {
            var cargo = setup
                .Add(
                    new OwnedItem
                    {
                        Id = setup.NextItemId(),
                        OwnerId = pilot,
                        LocationId = ship,
                        TypeId = charge,
                        FlagId = (int)InventoryFlag.Cargo,
                        Quantity = 4,
                    }
                )
                .Entity;
            var other = setup
                .Add(
                    new OwnedItem
                    {
                        Id = setup.NextItemId(),
                        OwnerId = pilot,
                        LocationId = ship,
                        TypeId = charge,
                        FlagId = (int)InventoryFlag.Cargo,
                        Quantity = 2,
                    }
                )
                .Entity;
            manifest = new(0, destination, [new(cargo.Id, charge, 4), new(other.Id, charge, 2)]);
            setup.Commit();
        }
        using (var disabled = live.Economy.Begin())
        {
            var partial = manifest with { Stacks = [manifest.Stacks[0] with { Quantity = 1 }] };
            CapsuleerFreight.Deliver(disabled, pilot, ship, destination, partial);
            disabled.Commit();
        }
        Assert.Equal(0, live.CapsuleerReplayWork.Deliveries);
        live.MeasureBotReplay = true;
        using (var wrongStation = live.Economy.Begin())
        {
            var partial = manifest with { Stacks = [manifest.Stacks[1] with { Quantity = 1 }] };
            CapsuleerFreight.Deliver(wrongStation, pilot, ship, 60015157, partial);
            wrongStation.Commit();
        }
        Assert.Equal(0, live.CapsuleerReplayWork.Deliveries);
        using (var rolledBack = live.Economy.Begin())
        {
            CapsuleerFreight.Deliver(rolledBack, pilot, ship, destination, manifest);
            Assert.Equal(0, live.CapsuleerReplayWork.Deliveries);
        }
        Assert.Equal(0, live.CapsuleerReplayWork.Deliveries);
        using (var committed = live.Economy.Begin())
        {
            CapsuleerFreight.Deliver(committed, pilot, ship, destination, manifest);
            Assert.Equal(0, live.CapsuleerReplayWork.Deliveries);
            committed.Commit();
        }
        Assert.Equal(1, live.CapsuleerReplayWork.Deliveries);
        using (var empty = live.Economy.Begin())
        {
            CapsuleerFreight.Deliver(empty, pilot, ship, destination, manifest);
            empty.Commit();
        }
        Assert.Equal(1, live.CapsuleerReplayWork.Deliveries);
    }

    [Fact]
    public void FreightEditorRoundTripsAndRejectsInvalidBudgetsAndTypeIds()
    {
        var policy = new CapsuleerFreightPolicy(false, 10, 20, 30, 40, 50, 60, 70, "34, 215");
        var settings = new WorldSettings { Capsuleers = new() { Freight = policy } };
        var saved = SettingsForm.From(settings).Build().Capsuleers.Freight;
        Assert.Equal(policy, saved);
        Assert.Contains(
            ConfigurationDisplay.Compare(new(), new() { Settings = settings }),
            difference => difference.Field == "Ordinary freight maximum budget (ISK)" && difference.After == "20"
        );
        saved.Validate();
        Assert.Equal(new[] { 34, 215 }, saved.TypeIds());
        Assert.Throws<InvalidDataException>(() => (saved with { OrdinaryMinimumIsk = 21 }).Validate());
        Assert.Throws<InvalidDataException>(() => (saved with { EmptyReturnPercent = 101 }).Validate());
        Assert.Throws<InvalidDataException>(() => (saved with { CargoTypeIds = "34,34" }).Validate());
        Assert.Throws<InvalidDataException>(() => (saved with { CargoTypeIds = "secret" }).Validate());
        Assert.Equal(CapsuleerFreightPolicy.Default, System.Text.Json.JsonSerializer.Deserialize<CapsuleerPopulationPolicy>("{}")!.Freight);
        var fixedPrice = saved with { OrdinaryMinimumIsk = 20, OrdinaryMaximumIsk = 20, EmptyReturnPercent = 100 };
        FreightCommodity[] items = [new(34, 1, 2)];
        Assert.Equal(10, Assert.Single(FreightRules.Load(1, 0, FreightKind.Bulk, items, 1000, fixedPrice)).Quantity);
        Assert.Empty(FreightRules.Load(1, 1, FreightKind.Bulk, items, 1000, fixedPrice));
    }

    private sealed class SurvivingFreight : IShipLootRoll
    {
        public bool Survives() => true;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    public async Task HaulerWreckRetainsTheScannableStacksAcrossCheckpoint(int survival)
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        WorldConfigurationStore configuration = new(f.Database, f.Clock);
        var current = configuration.Read();
        var draft = current.Active.Draft;
        var policy = draft.Settings.Capsuleers with { Freight = new(WreckSurvivalPercent: survival, CargoTypeIds: "215") };
        configuration.Save(current.Generation, draft with { Settings = draft.Settings with { Capsuleers = policy } }, "admin");
        WorldConfigurationStore.Activate(f.Database);
        new CapsuleerProvisioner(f.Database, f.Clock).EnsureSystem(Home);
        var founder = f.Founder();
        var manifest = HaulerCheckpoint.Read(founder.Progress)!.Freight!;
        Assert.NotEmpty(manifest.Stacks);
        Assert.All(manifest.Stacks, stack => Assert.Equal(215, stack.TypeId));
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        var live = host.GetRequiredService<LiveWorld>();
        live.MeasureBotReplay = true;
        using CatalogDbContext catalog = new(f.Database.CatalogPath);
        using (var action = live.Economy.Begin())
        {
            var pilot = action.Pilots.Find(founder.PilotId)!;
            var ship = pilot.ActiveShip;
            ship.Position ??= new FlightPosition { ShipId = ship.Id, SystemId = Home };
            var scanned = action
                .Filter<OwnedItem>(i => i.LocationId == ship.Id)
                .AsEnumerable()
                .Where(i => ShipHoldRules.IsHold(i.FlagId))
                .OrderBy(i => i.Id)
                .Select(i => new FreightStack(i.Id, i.TypeId, i.Quantity));
            Assert.Equal(manifest.Stacks, scanned);
            var attacker = action.Pilots.Find(90000001L)!;
            ShipLossPersistence.Apply(
                action,
                catalog,
                pilot,
                null,
                ship.Id,
                Home,
                ship.Position,
                f.Clock.Now,
                new SurvivingFreight(),
                Eden.World.Characters.PilotInteractionHistoryStore.Player(action, attacker, attacker.ActiveShipId)
            );
            action.SaveChanges();
            Assert.Equal(0, live.CapsuleerReplayWork.BotHullLosses);
            action.Commit();
        }
        Assert.Equal(1, live.CapsuleerReplayWork.BotHullLosses);
        await live.FlushAsync();
        using WorldDbContext reopened = new(f.Database.Path);
        var wreck = reopened.Set<WorldWreck>().Single(w => w.ShipId == founder.FounderShipId);
        Assert.Equal(
            survival == 0 ? [] : manifest.Stacks,
            reopened
                .Set<OwnedItem>()
                .Where(i => i.LocationId == wreck.Id)
                .OrderBy(i => i.Id)
                .Select(i => new FreightStack(i.Id, i.TypeId, i.Quantity))
                .ToArray()
        );
    }

    [Fact]
    public void DifferentShipmentsRespectVolumeValueAndReturnTrips()
    {
        FreightCommodity[] goods = [new(1, 2.5, 4), new(2, 12, 100), new(3, .1, 50), new(4, 70, 300)];
        var signatures = new HashSet<string>();
        int empty = 0;
        for (long sequence = 0; sequence < 256; sequence++)
        {
            var items = FreightRules.Load(104, sequence, FreightKind.Bulk, goods, 2000);
            Assert.Equal(items, FreightRules.Load(104, sequence, FreightKind.Bulk, goods, 2000));
            Assert.True(items.Sum(i => goods[i.TypeId - 1].Volume * i.Quantity) <= 2000);
            Assert.True(items.Sum(i => goods[i.TypeId - 1].UnitValue * i.Quantity) <= 750_000);
            Assert.All(items, i => Assert.True(i.Quantity > 0));
            signatures.Add(string.Join(",", items.Select(i => $"{i.TypeId}x{i.Quantity}")));
            if (items.Length == 0)
            {
                empty++;
            }
        }
        Assert.InRange(empty, 1, 100);
        Assert.True(signatures.Count > 100);
    }
}
