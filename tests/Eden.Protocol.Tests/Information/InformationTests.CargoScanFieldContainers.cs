using Eden.Data.World.Inventory;
using Eden.Data.World.Planetary;
using Eden.Data.World.Structures;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Structures;
using Eden.Protocol.Information;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Targeting;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Information;

public sealed partial class InformationTests
{
    [Fact]
    public void NativeCargoScanReadsForeignJetcanAndStopsWhenItsLastStackIsRecovered()
    {
        const int tritanium = 34;
        using Fixture f = Prepare();
        long module = f.Fit(442);
        Space(f);
        var scanner = f.Db.Store.FindPilot(1000001)!;
        var owner = f.Db.Store.FindPilot(1000002)!;
        f.Db.Store.SetPosition(owner.ShipId, scanner.Position! + new SpacePosition(4_000, 0, 0), scanner.SystemId);
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        using LiveWorld live = new(database, f.Clock, combatObjects: false);
        long stack;
        using (var setup = live.Economy.Begin(new(pilots: [owner.PilotId], ships: [owner.ShipId])))
        {
            stack = FieldScanItem(setup, owner.PilotId, owner.ShipId, tritanium, InventoryFlag.Cargo, 21);
            setup.Commit();
        }
        var jettison = f.Db.Services.GetRequiredService<ICargoJettison>();
        var drop = jettison.Jettison(owner.PilotId, owner.ShipId, [stack], f.Clock.Now);
        var can = Assert.IsType<WreckContact>(drop.Contact);
        Assert.True(JetcanRules.IsJetcan(can.Id));
        Assert.Equal((int)InventoryFlag.None, Assert.Single(drop.Changes).Item.FlagId);
        var wrecks = f.Db.Services.GetRequiredService<IWrecks>();
        Assert.Throws<InvalidDataException>(() => wrecks.Read(scanner.PilotId, can.Id, f.Clock.Now));

        using var source = Client(f, 1000001);
        using var recipient = Client(f, 1000002);
        using var scope = f.Db.Services.CreateScope();
        var targeting = scope.ServiceProvider.GetRequiredService<TargetingHandler>();
        var handler = scope.ServiceProvider.GetRequiredService<InformationHandler>();
        Lock(f, source, targeting, can.Id);
        long duration = Start();
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(duration - 1));
        handler.Advance(source);
        Assert.Empty(source.Notifications.OfType<CargoScanCompleted>());
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        handler.Advance(source);
        var completed = Assert.Single(source.Notifications.OfType<CargoScanCompleted>()).Scan;
        Assert.Equal(can.Id, completed.TargetId);
        Assert.Equal(new ScanItem(tritanium, 21), Assert.Single(completed.Cargo));
        Assert.Empty(recipient.Notifications.OfType<CargoScanCompleted>());

        duration = Start();
        var taken = Assert.Single(wrecks.Take(owner.PilotId, owner.ShipId, can.Id, [stack], null, f.Clock.Now));
        Assert.Equal(owner.ShipId, taken.Item.LocationId);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(duration));
        handler.Advance(source);
        Assert.Single(source.Notifications.OfType<CargoScanCompleted>());
        Assert.Null(handler.ActiveEffect(source.Pilot, module));

        long Start()
        {
            Assert.IsType<PilotCallResult.Success>(handler.CallModule(source, "Activate", [module, "cargoScan", can.Id, 0L]));
            return checked(
                (long)Math.Ceiling(handler.ActiveEffect(source.Pilot, module)!.DurationMilliseconds!.Value * TimeSpan.TicksPerMillisecond)
            );
        }
    }

    [Fact]
    public void CargoScanReadsLockedAuditCanContentsWithoutOpeningTheCanAndStopsAtEffectiveExpiry()
    {
        const int auditContainer = 17363;
        const int tritanium = 34;
        const int veldspar = 1230;
        const string password = "survey";
        using Fixture f = Prepare();
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (448,'Audit Log Secure Container',2);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Mass,Radius,Capacity) VALUES
                    (17363,'Small Audit Log Secure Container',448,10000,10,120);
                INSERT OR IGNORE INTO SourceRecord VALUES ('client/types','17363',{0});
                INSERT OR REPLACE INTO SourceRecord VALUES ('client/dogmaattributes','552',{1});
                """,
                """{"volume":100}""",
                """{"attributeID":552,"name":"signatureRadius","defaultValue":100}"""
            );
        }
        long module = f.Fit(442);
        Space(f);
        var scanner = f.Db.Store.FindPilot(1000001)!;
        var owner = f.Db.Store.FindPilot(1000002)!;
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        using LiveWorld live = new(database, f.Clock, combatObjects: false);
        long can;
        long locked;
        using (var setup = live.Economy.Begin(new(pilots: [owner.PilotId], ships: [owner.ShipId])))
        {
            can = FieldScanItem(setup, owner.PilotId, owner.ShipId, auditContainer, InventoryFlag.Cargo, 1, singleton: true);
            locked = FieldScanItem(setup, owner.PilotId, can, tritanium, InventoryFlag.Locked, 46);
            FieldScanItem(setup, owner.PilotId, can, veldspar, InventoryFlag.Unlocked, 18);
            setup.Add(
                new SavedCargoContainer
                {
                    ItemId = can,
                    GeneralPassword = password,
                    Configuration = CargoContainerConfiguration.PasswordToOpen,
                }
            );
            setup.Commit();
        }
        var jettison = f.Db.Services.GetRequiredService<ICargoJettison>();
        Assert.Equal(can, Assert.Single(jettison.Jettison(owner.PilotId, owner.ShipId, [can], f.Clock.Now).LaunchedItemIds));
        var containers = f.Db.Services.GetRequiredService<ICargoContainers>();
        Assert.Throws<CargoContainerPasswordRequiredException>(() => containers.Read(scanner.PilotId, can, new()));
        using (CatalogDbContext catalog = new(f.CatalogPath))
        {
            Assert.False(catalog.FittingAttributes(auditContainer).ContainsKey(DogmaAttributeId.SignatureRadius));
            Assert.Equal(100, PilotFittingStore.ReadAttributes(catalog, auditContainer)[DogmaAttributeId.SignatureRadius]);
        }
        Assert.Equal(10, f.Fitting.SignatureRadius(can, auditContainer));
        using var source = Client(f, 1000001);
        using var scope = f.Db.Services.CreateScope();
        Lock(f, source, scope.ServiceProvider.GetRequiredService<TargetingHandler>(), can);

        long completeAnchorAt = f.Clock.Now + TimeSpan.TicksPerSecond;
        long effectiveExpiry = completeAnchorAt + CargoContainerAnchorRules.AnchoredLifetime;
        using (var setup = live.Economy.Begin(new(systems: [scanner.SystemId], resources: [new(SharedSimulationResource.Wreck, can)])))
        {
            var deployed = setup.Set<SavedDeployedCargoContainer>().Find(can)!;
            // This represents a committed anchoring transition started just before downtime.
            deployed.ExpiresAt = f.Clock.Now + 1;
            deployed.AnchorState = CargoContainerAnchorState.Anchoring;
            deployed.AnchorStartedAt = f.Clock.Now;
            deployed.AnchorCompletesAt = completeAnchorAt;
            setup.Commit();
        }
        var store = Store(f);
        var paid = Begin();
        long scanDuration = paid.Cycle.ReadyAt - paid.Cycle.StartedAt;
        AdvanceTo(paid.Cycle.ReadyAt);
        var cargo = Assert.IsType<CargoScan>(Complete(paid).Cargo);
        Assert.Equal(can, cargo.TargetId);
        Assert.Equal(new[] { new ScanItem(tritanium, 46), new ScanItem(veldspar, 18) }, cargo.Cargo);
        Assert.Throws<CargoContainerPasswordRequiredException>(() => containers.Read(scanner.PilotId, can, new()));
        Assert.Equal((int)InventoryFlag.Locked, live.Economy.Inspect(world => world.Set<OwnedItem>().Find(locked)!.FlagId));

        AdvanceTo(effectiveExpiry - scanDuration);
        var expiring = Begin();
        Assert.Equal(effectiveExpiry, expiring.Cycle.ReadyAt);
        AdvanceTo(effectiveExpiry);
        Assert.Throws<InvalidDataException>(() => Complete(expiring));
        store.Stop(scanner.PilotId, module, expiring.Cycle.ReadyAt);
        Assert.Throws<InvalidDataException>(() => Begin());

        InformationActivation Begin() =>
            store.Begin(scanner.PilotId, module, DogmaEffect.CargoScan, can, new HashSet<long> { can }, f.Clock.Now);
        InformationCompletion Complete(InformationActivation activation) =>
            store.Complete(scanner.PilotId, module, activation.Cycle.ReadyAt, f.Clock.Now);
        void AdvanceTo(long at) => f.Clock.AdvanceWallTime(TimeSpan.FromTicks(at - f.Clock.Now));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CargoScanReadsUpwellAndOrbitalLootOnlyInSystemAndModuleRange(bool upwell)
    {
        const int commodity = 2398; // Reactive Metals.
        const int tritanium = 34;
        const int otherSystem = 30000144;
        const int launch = (int)PlanetaryRules.FirstLaunchId + 1;
        using Fixture f = Prepare();
        PassiveCatalogFixture.LoadPlanetary(f.CatalogPath);
        long module = f.Fit(442);
        Space(f);
        var scanner = f.Db.Store.FindPilot(1000001)!;
        var owner = f.Db.Store.FindPilot(1000002)!;
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        using LiveWorld live = new(database, f.Clock, combatObjects: false);
        long target = upwell ? AssetSafetyRules.FirstLootContainerId : launch;
        long expiry = f.Clock.Now + TimeSpan.TicksPerMinute;
        SpacePosition origin = scanner.Position!;
        int type = upwell ? tritanium : commodity;
        using (var setup = live.Economy.Begin(new(pilots: [owner.PilotId], systems: [scanner.SystemId, otherSystem])))
        {
            if (upwell)
            {
                setup.Add(
                    new SavedStructureLoot
                    {
                        Id = target,
                        StructureId = StructureRules.FirstStructureId,
                        OwnerId = owner.PilotId,
                        CorporationId = owner.CorpId,
                        SystemId = otherSystem,
                        Name = "Refinery assets",
                        X = origin.X + 4_000,
                        Y = origin.Y,
                        Z = origin.Z,
                        ExpiresAt = expiry,
                    }
                );
            }
            else
            {
                setup.Add(
                    new SavedPlanetaryLaunch
                    {
                        Id = launch,
                        PilotId = owner.PilotId,
                        PlanetId = Eden.Protocol.Tests.Planetary.PlanetaryIndustryTests.PlanetId,
                        SystemId = otherSystem,
                        CreatedAt = f.Clock.Now,
                        X = origin.X + 4_000,
                        Y = origin.Y,
                        Z = origin.Z,
                        ExpiresAt = expiry,
                    }
                );
            }
            FieldScanItem(setup, owner.PilotId, target, type, InventoryFlag.Cargo, 28);
            setup.Commit();
        }

        var store = Store(f);
        Assert.Throws<InvalidDataException>(() => Begin());
        using (var setup = live.Economy.Begin(new(systems: [scanner.SystemId, otherSystem])))
        {
            if (upwell)
            {
                setup.Set<SavedStructureLoot>().Find(target)!.SystemId = scanner.SystemId;
            }
            else
            {
                setup.Set<SavedPlanetaryLaunch>().Find(launch)!.SystemId = scanner.SystemId;
            }
            setup.Commit();
        }
        f.Db.Store.SetPosition(scanner.ShipId, origin + new SpacePosition(500_000, 0, 0), scanner.SystemId);
        Assert.Throws<InvalidDataException>(() => Begin());
        f.Db.Store.SetPosition(scanner.ShipId, origin, scanner.SystemId);

        var paid = Begin();
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(paid.Cycle.ReadyAt - f.Clock.Now));
        var cargo = Assert.IsType<CargoScan>(store.Complete(scanner.PilotId, module, paid.Cycle.ReadyAt, f.Clock.Now).Cargo);
        Assert.Equal(target, cargo.TargetId);
        Assert.Equal(new ScanItem(type, 28), Assert.Single(cargo.Cargo));
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(expiry - f.Clock.Now));
        Assert.Throws<InvalidDataException>(() => Begin());

        InformationActivation Begin() =>
            store.Begin(scanner.PilotId, module, DogmaEffect.CargoScan, target, new HashSet<long> { target }, f.Clock.Now);
    }

    private static long FieldScanItem(
        EconomyTransaction world,
        long owner,
        long location,
        int type,
        InventoryFlag flag,
        int quantity,
        bool singleton = false
    ) =>
        world
            .Add(
                new OwnedItem
                {
                    Id = world.NextItemId(),
                    OwnerId = owner,
                    LocationId = location,
                    TypeId = type,
                    FlagId = (int)flag,
                    Quantity = quantity,
                    Singleton = singleton,
                }
            )
            .Entity.Id;
}
