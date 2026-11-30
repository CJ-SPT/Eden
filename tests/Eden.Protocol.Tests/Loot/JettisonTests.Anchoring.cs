using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Skills;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Clock = Eden.Protocol.Tests.Fixtures.TestClock;

namespace Eden.Protocol.Tests.Loot;

public sealed partial class JettisonTests
{
    private const int AnchoringSkill = 11584;
    private static readonly TimeSpan s_anchorDelay = TimeSpan.FromSeconds(1);
    private static readonly DateTimeOffset s_anchorTestStart = new(2030, 1, 2, 7, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SecureContainerAnchoringSettlesAcrossRestartAndUnanchoringRestoresScoop()
    {
        Clock clock = new(s_anchorTestStart.AddHours(4).AddMilliseconds(-500));
        using TestWorld db = NewWorld(clock: clock);
        var database = db.Services.GetRequiredService<WorldDatabase>();
        LoadAnchorTestCatalog(database);
        var owner = db.Store.FindPilot(AccountId)!;
        var guest = db.Store.FindPilot(1000002)!;
        long id = Seed(db, owner.ShipId, InventoryFlag.Cargo, 1, SecureCanType);
        long deposit = Seed(db, owner.ShipId, InventoryFlag.Cargo, 3);
        ConfigureReusableContainer(db, id, SecureCanType);
        db.Store.SetPosition(owner.ShipId, s_position, SystemId);
        db.Store.SetPosition(guest.ShipId, s_position + new SpacePosition(0, 500, 0), SystemId);
        var jettison = db.Services.GetRequiredService<ICargoJettison>();
        var wrecks = db.Services.GetRequiredService<IWrecks>();
        var containers = db.Services.GetRequiredService<ICargoContainers>();
        var deployed = db.Services.GetRequiredService<IDeployedCargoContainers>();
        long started = clock.Now;
        long anchorAt = started + s_anchorDelay.Ticks;
        using (LiveWorld live = new(database, clock, combatObjects: false))
        {
            Assert.Equal(id, Assert.Single(jettison.Jettison(owner.PilotId, owner.ShipId, [id], clock.Now).LaunchedItemIds));
            Assert.Equal(CargoContainerAnchorState.Unanchored, Contact().AnchorState);
            Assert.Throws<InvalidDataException>(() => SetAnchor(true));
            TrainAnchoring(live, database, owner.PilotId);
            TrainAnchoring(live, database, guest.PilotId);
            Assert.Throws<InvalidDataException>(() => deployed.SetAnchoring(guest.PilotId, guest.ShipId, id, true, clock.Now));

            db.Store.SetPosition(owner.ShipId, s_position + new SpacePosition(0, 6000, 0), SystemId);
            Assert.Throws<InvalidDataException>(() => SetAnchor(true));
            db.Store.SetPosition(owner.ShipId, s_position + new SpacePosition(0, 3500, 0), SystemId);
            SetAnchor(true);
            db.Store.SetPosition(owner.ShipId, s_position, SystemId);
            var pending = Contact();
            Assert.Equal(CargoContainerAnchorState.Anchoring, pending.AnchorState);
            Assert.Equal(started, pending.AnchorStartedAt);
            Assert.Equal(anchorAt, pending.AnchorCompletesAt);
            Assert.Throws<InvalidDataException>(() => SetAnchor(false));
            Assert.Throws<InvalidDataException>(Scoop);
            await live.FlushAsync();
        }
        using (LiveWorld reopened = new(database, clock, combatObjects: false))
        {
            Assert.Equal(anchorAt, Contact().AnchorCompletesAt);
            clock.AdvanceWallTime(s_anchorDelay - TimeSpan.FromTicks(1));
            Assert.Equal(CargoContainerAnchorState.Anchoring, Contact().AnchorState);
            clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            var anchored = Contact();
            Assert.Equal(CargoContainerAnchorState.Anchored, anchored.AnchorState);
            Assert.Null(anchored.AnchorCompletesAt);
            Assert.Equal(anchorAt + TimeSpan.FromDays(30).Ticks, Expiry(reopened));
            Assert.Throws<InvalidDataException>(Scoop);

            clock.AdvanceWallTime(TimeSpan.FromMinutes(1));
            Assert.Throws<CargoContainerPasswordRequiredException>(() => containers.Read(owner.PilotId, id, new(), renewAnchoring: true));
            Assert.Equal(anchorAt + TimeSpan.FromDays(30).Ticks, Expiry(reopened));
            Assert.Empty(containers.Read(owner.PilotId, id, new(ReusableCanPassword), renewAnchoring: true).Items);
            Assert.Equal(clock.Now + TimeSpan.FromDays(30).Ticks, Expiry(reopened));

            clock.AdvanceWallTime(TimeSpan.FromMinutes(1));
            Assert.Single(
                containers.Move(owner.PilotId, id, new([deposit], owner.ShipId, (int)InventoryFlag.None, null), new(ReusableCanPassword))
            );
            Assert.Equal(clock.Now + TimeSpan.FromDays(30).Ticks, Expiry(reopened));
            SetAnchor(false);
            var pending = Contact();
            Assert.Equal(CargoContainerAnchorState.Unanchoring, pending.AnchorState);
            Assert.Equal(clock.Now + s_anchorDelay.Ticks, pending.AnchorCompletesAt);
            Assert.Throws<InvalidDataException>(Scoop);
            clock.AdvanceWallTime(s_anchorDelay);
            Assert.Equal(CargoContainerAnchorState.Unanchored, Contact().AnchorState);
            Assert.Equal(new DateTime(2030, 1, 3, 11, 0, 0, DateTimeKind.Utc).ToFileTimeUtc(), Expiry(reopened));

            Assert.Equal(id, Assert.Single(Scoop()).Item.Id);
            Assert.False(deployed.HandlesDeployed(id));
            Assert.Equal(deposit, Assert.Single(containers.Read(owner.PilotId, id, new(ReusableCanPassword)).Items).Id);
            await reopened.FlushAsync();
        }
        using WorldDbContext saved = new(db.Path);
        Assert.Null(saved.Set<SavedDeployedCargoContainer>().Find(id));
        Assert.Equal(owner.ShipId, saved.Set<OwnedItem>().Find(id)!.LocationId);

        WreckContact Contact() => Assert.Single(wrecks.List(SystemId, clock.Now), item => item.Id == id);
        void SetAnchor(bool anchor) => deployed.SetAnchoring(owner.PilotId, owner.ShipId, id, anchor, clock.Now);
        IReadOnlyList<InventoryChange> Scoop() =>
            deployed.Scoop(owner.PilotId, owner.ShipId, id, InventoryFlag.Cargo, ReusableCanPassword, clock.Now);
        long? Expiry(LiveWorld live) => live.Economy.Inspect(world => world.Set<SavedDeployedCargoContainer>().Find(id)!.ExpiresAt);
    }

    private static void LoadAnchorTestCatalog(WorldDatabase database)
    {
        PassiveCatalogFixture.LoadCapitalTravel(database.CatalogPath);
        LoadReusableContainers(database);
        using CatalogDbContext catalog = new(database.CatalogPath, writable: true);
        const string effects = """{"dogmaEffects":[{"effectID":649},{"effectID":650}]}""";
        catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/typedogma','3467',{effects})");
        catalog.Database.ExecuteSqlRaw("INSERT OR IGNORE INTO DogmaAttribute VALUES (556,'anchoringDelay')");
        catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO TypeAttribute VALUES ({SecureCanType},556,{s_anchorDelay.TotalMilliseconds})");
        TestCatalog.SetSystemSecurity(catalog, SystemId, 0.74);
    }

    private static void TrainAnchoring(LiveWorld live, WorldDatabase database, long pilot)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        double rank = catalog.FittingAttributes(AnchoringSkill)[DogmaAttributeId.SkillTimeConstant];
        using var world = live.Economy.Begin(new(pilots: [pilot]));
        world.Add(
            new PilotSkill
            {
                PilotId = pilot,
                TypeId = AnchoringSkill,
                Points = TrainedSkill.PointsForLevel(rank, 1),
            }
        );
        world.Commit();
    }
}
