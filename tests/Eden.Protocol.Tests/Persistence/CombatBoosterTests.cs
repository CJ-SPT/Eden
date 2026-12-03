using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Skills;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Skills;
using Eden.Protocol.Characters;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Runtime;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Persistence;

public sealed class CombatBoosterTests
{
    private const int StandardBluePill = 9950;
    private const int SynthBluePill = 28670;
    private const int BiologyImplant = 27148;
    private const int ControlImplant = 25546;
    private const int RecoveryImplant = 25548;
    private const int WisdomOfGheinok = 78358;

    [Fact]
    public void PublishedCatalogLoadsEveryEffectBearingCombatBooster()
    {
        using var db = BoosterTestData.Create(CalendarTestData.Clock());
        string path = new WorldDatabase(db.Path).CatalogPath;
        PassiveCatalogFixture.LoadCombatBoosters(path);
        using CatalogDbContext catalog = new(path);
        int[] types = catalog.Set<ItemType>().Where(t => t.GroupId == BoosterRules.Group).Select(t => t.Id).ToArray();
        Assert.Equal(500, types.Length);
        var effects = types.Select(type => CombatBoosterCatalog.Effects(catalog, type)).Where(e => !e.IsEmpty).ToArray();
        Assert.Equal(307, effects.Length);
        Assert.Equal(144, effects.SelectMany(e => e).Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    public void Version257MigrationRetainsExistingLearningBoosterAndDeadline()
    {
        using var db = BoosterTestData.Create(CalendarTestData.Clock());
        var before = Assert.Single(BoosterTestData.Consume(db, BoosterTestData.Item(db)).Snapshot.Boosters);
        using (WorldDbContext sql = new(db.Path))
        {
            sql.Database.ExecuteSqlRaw("ALTER TABLE WorldBooster DROP COLUMN DogmaJson; PRAGMA user_version=257");
        }
        WorldInitialization.Open(db.Path);
        var after = Assert.Single(BoosterTestData.Store(db).Read(BoosterTestData.Pilot).Boosters);
        Assert.Equal(before, after);
        using WorldDbContext saved = new(db.Path);
        Assert.Equal(WorldMigration.CurrentVersion, saved.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single());
    }

    [Fact]
    public void BluePillRollsEachPenaltyWithEffectiveSkillsAndImplantsAndExpiresFromWarmResidentFitting()
    {
        var clock = CalendarTestData.Clock();
        using var db = BoosterTestData.Create(clock);
        WorldDatabase database = new(db.Path);
        PassiveCatalogFixture.LoadCombatBoosters(
            database.CatalogPath,
            new HashSet<int> { StandardBluePill, SynthBluePill, BoosterRules.NeurotoxinRecoverySkill, BoosterRules.NeurotoxinControlSkill }
        );
        PassiveCatalogFixture.LoadImplants(database.CatalogPath, new HashSet<int> { BiologyImplant, ControlImplant, RecoveryImplant });
        using (WorldDbContext sql = new(db.Path))
        {
            foreach (var (type, rank) in new[] { (BoosterRules.NeurotoxinRecoverySkill, 5), (BoosterRules.NeurotoxinControlSkill, 2) })
            {
                sql.Add(
                    new PilotSkill
                    {
                        PilotId = BoosterTestData.Pilot,
                        TypeId = type,
                        Points = TrainedSkill.PointsForLevel(rank, 5),
                    }
                );
            }
            sql.SaveChanges();
        }
        long bluePill = BoosterTestData.Item(db, StandardBluePill, quantity: 2);
        long nextBooster = BoosterTestData.Item(db, SynthBluePill);
        using LiveWorld live = new(database, clock, _ => { });
        foreach (int type in new[] { BiologyImplant, ControlImplant, RecoveryImplant })
        {
            ImplantTestData.Store(db).Install(BoosterTestData.Pilot, ImplantTestData.Item(db, type));
        }
        var fitting = db.Services.GetRequiredService<IPilotFitting>();
        double Capacity(DogmaAttributeId attribute) => fitting.ShipAttributes(BoosterTestData.Pilot)[attribute];
        double shield = Capacity(DogmaAttributeId.ShieldCapacity);
        double capacitor = Capacity(DogmaAttributeId.CapacitorCapacity);
        // Recovery V and the implant lower each independent 20% roll to 14.25%.
        Roll roll = new(.14, .145, .13, .16);
        PilotBoosterStore store = new(database, db.Services.GetRequiredService<PilotTrainingStore>(), clock, roll);
        var activated = store.Consume(BoosterTestData.Pilot, bluePill, HomeStationTestData.Origin);
        var active = Assert.Single(activated.Snapshot.Boosters);
        Assert.Equal([2737, 2745], active.Effects!.SideEffectIds.AsEnumerable());
        var encoded = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(new BoosterInfo(active))));
        var fields = Assert.IsType<Dictionary<string, object?>>(encoded.State);
        Assert.Equal([2737L, 2745L], Assert.IsType<List<object?>>(fields["sideEffectIDs"]).Cast<long>());
        Assert.Equal(4, roll.Count);
        Assert.Equal(1, activated.Change.Item.Quantity);
        Assert.NotEqual(bluePill, active.ItemId);
        Assert.Equal(clock.Now + TimeSpan.FromMinutes(66).Ticks, active.ExpiresAt);
        Assert.DoesNotContain(activated.Snapshot.Boosters, booster => booster.Bonus > 0);
        Assert.Equal(shield * .8575, Capacity(DogmaAttributeId.ShieldCapacity), 8);
        Assert.Equal(capacitor * .8575, Capacity(DogmaAttributeId.CapacitorCapacity), 8);
        Assert.Throws<InvalidDataException>(() => store.Consume(BoosterTestData.Pilot, nextBooster, HomeStationTestData.Origin));
        Assert.Equal(4, roll.Count);

        live.Economy.Flush();
        using (WorldDbContext sql = new(db.Path))
        {
            var saved = sql.Set<SavedBooster>().Find(active.ItemId)!.Effects()!;
            Assert.Equal([2737, 2745], saved.SideEffectIds.AsEnumerable());
        }
        clock.AdvanceWallTime(TimeSpan.FromMinutes(66) - TimeSpan.FromTicks(1));
        Assert.Equal(shield * .8575, Capacity(DogmaAttributeId.ShieldCapacity), 8);
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.Equal(shield, Capacity(DogmaAttributeId.ShieldCapacity), 8);
        Assert.Equal(capacitor, Capacity(DogmaAttributeId.CapacitorCapacity), 8);
        Assert.Empty(store.Read(BoosterTestData.Pilot).Boosters);
        Assert.Null(live.Economy.Inspect(world => world.Set<SavedBooster>().Find(active.ItemId)));
        Assert.Empty(
            Assert
                .Single(store.Consume(BoosterTestData.Pilot, nextBooster, HomeStationTestData.Origin).Snapshot.Boosters)
                .Effects!.SideEffectIds
        );
        Assert.Equal(4, roll.Count);
    }

    [Fact]
    public void CloneJumpsAndCapsuleDestructionFollowCatalogRetentionFlags()
    {
        var clock = CalendarTestData.Clock();
        using var db = BoosterTestData.Create(clock, clones: true);
        WorldDatabase database = new(db.Path);
        PassiveCatalogFixture.LoadCombatBoosters(database.CatalogPath, new HashSet<int> { SynthBluePill, WisdomOfGheinok });
        long ordinary = BoosterTestData.Item(db, SynthBluePill, quantity: 2);
        long retained = BoosterTestData.Item(db, WisdomOfGheinok);
        using LiveWorld live = new(database, clock, _ => { });
        var boosters = BoosterTestData.Store(db);
        BoosterTestData.Consume(db, ordinary);
        BoosterTestData.Consume(db, retained);
        var clones = db.Services.GetRequiredService<IPilotJumpClones>();
        clones.Install(BoosterTestData.Pilot);
        var body = Assert.Single(clones.Read(BoosterTestData.Pilot).Clones);
        long pod = HomeStationTestData.MakeActiveCapsule(db, HomeStationTestData.Origin);
        var jumped = clones.Jump(BoosterTestData.Pilot, pod, body.StationId, body.Id, JumpCloneRules.FeeCents);
        Assert.Equal(WisdomOfGheinok, Assert.Single(boosters.Read(BoosterTestData.Pilot).Boosters).TypeId);
        var outgoing = Assert.Single(clones.Read(BoosterTestData.Pilot).Clones);
        var returned = clones.Jump(BoosterTestData.Pilot, jumped.Pilot.ShipId, outgoing.StationId, outgoing.Id, JumpCloneRules.FeeCents);
        Assert.Equal(WisdomOfGheinok, Assert.Single(boosters.Read(BoosterTestData.Pilot).Boosters).TypeId);
        BoosterTestData.Consume(db, ordinary);
        HomeStationTestData.Travel(db, HomeStationTestData.Other);
        db.Services.GetRequiredService<IPilotHomeStation>().SelfDestruct(BoosterTestData.Pilot, returned.Pilot.ShipId);
        Assert.Equal(WisdomOfGheinok, Assert.Single(boosters.Read(BoosterTestData.Pilot).Boosters).TypeId);
    }

    [Theory]
    [InlineData(false, 3, 576)]
    [InlineData(true, 5, 720)]
    public async Task NanoheuristicCloneMapperUsesBiologyAndRetainsItsPinnedCloneBehavior(bool capsuleDestroyed, int biology, int minutes)
    {
        var clock = CalendarTestData.Clock();
        using var db = BoosterTestData.Create(clock, clones: true);
        WorldDatabase database = new(db.Path);
        int type = BoosterRules.NanoheuristicCloneMapper;
        PassiveCatalogFixture.LoadCombatBoosters(database.CatalogPath, new HashSet<int> { type });
        using (WorldDbContext sql = new(db.Path))
        {
            sql.Set<PilotSkill>().Find(BoosterTestData.Pilot, BoosterRules.BiologySkill)!.Points = TrainedSkill.PointsForLevel(1, biology);
            sql.SaveChanges();
        }
        long mapper = BoosterTestData.Item(db, type, quantity: 2);
        var boosters = BoosterTestData.Store(db);
        var clones = db.Services.GetRequiredService<IPilotJumpClones>();
        ActiveBooster expected;
        using (LiveWorld live = new(database, clock, _ => { }))
        {
            var consumed = BoosterTestData.Consume(db, mapper);
            expected = Assert.Single(consumed.Snapshot.Boosters);
            Assert.Equal(type, expected.TypeId);
            Assert.Equal(1, consumed.Change.Item.Quantity);
            Assert.NotEqual(mapper, expected.ItemId);
            Assert.Equal(clock.Now + TimeSpan.FromMinutes(minutes).Ticks, expected.ExpiresAt);
            Assert.True(expected.Effects!.SurvivesDeath);
            Assert.False(expected.Effects.FollowsJumpClones);
            Assert.Empty(expected.Effects.Modifiers);
            if (!capsuleDestroyed)
            {
                clones.Install(BoosterTestData.Pilot);
            }
            await live.FlushAsync();
        }
        using LiveWorld reopened = new(database, clock, _ => { });
        Assert.Equal(expected, Assert.Single(boosters.Read(BoosterTestData.Pilot).Boosters));
        long pod = HomeStationTestData.MakeActiveCapsule(db, HomeStationTestData.Origin);
        if (capsuleDestroyed)
        {
            HomeStationTestData.Travel(db, HomeStationTestData.Other);
            db.Services.GetRequiredService<IPilotHomeStation>().SelfDestruct(BoosterTestData.Pilot, pod);
            Assert.Equal(expected, Assert.Single(boosters.Read(BoosterTestData.Pilot).Boosters));
        }
        else
        {
            var body = Assert.Single(clones.Read(BoosterTestData.Pilot).Clones);
            clones.Jump(BoosterTestData.Pilot, pod, body.StationId, body.Id, JumpCloneRules.FeeCents);
            Assert.Empty(boosters.Read(BoosterTestData.Pilot).Boosters);
        }
    }

    [Theory]
    [InlineData(45530, .85)]
    [InlineData(45531, .86)]
    public void BoosterPenaltyUsesCurrentSpecialistHullAndKeepsOriginalRolls(int type, double factor)
    {
        using PassiveFittingTests.Fixture f = new();
        PassiveCatalogFixture.LoadTechTwoHulls(f.CatalogPath);
        PassiveCatalogFixture.LoadCombatBoosters(f.CatalogPath, new HashSet<int> { StandardBluePill, BoosterRules.BiologySkill });
        using (WorldDbContext sql = new(f.Db.Path))
        {
            sql.Set<Account>().Find(1000001L)!.CloneGrade = AccountCloneGrade.Omega;
            sql.SaveChanges();
        }
        SmallHullTests.TrainCatalog(f);
        double Shield() => f.Fitting.ShipAttributes(f.PilotId)[DogmaAttributeId.ShieldCapacity];
        long previous = f.ShipId;
        double previousShield = Shield();
        long ship = SmallHullTests.Board(f, type);
        double specialistShield = Shield();
        long booster = f.Grant(StandardBluePill);
        WorldDatabase database = new(f.Db.Path);
        using LiveWorld live = new(database, f.Clock, _ => { });
        Roll roll = new(0, 0, 0, 0);
        PilotBoosterStore boosters = new(database, f.Db.Services.GetRequiredService<PilotTrainingStore>(), f.Clock, roll);
        var activated = Assert.Single(boosters.Consume(f.PilotId, booster, f.StationId).Snapshot.Boosters);
        Assert.Equal(specialistShield * factor, Shield(), 8);
        Assert.Equal((factor - 1) * 100, ShieldPenalty(ship), 8);
        var fleet = f.Db.Services.GetRequiredService<IPilotFleet>();
        fleet.Board(f.PilotId, previous, ship);
        Assert.Equal(previousShield * .8, Shield(), 8);
        Assert.Equal(-20, ShieldPenalty(previous), 8);
        fleet.Board(f.PilotId, ship, previous);
        Assert.Equal(specialistShield * factor, Shield(), 8);
        var current = Assert.Single(boosters.Read(f.PilotId).Boosters);
        Assert.Equal(activated.ExpiresAt, current.ExpiresAt);
        Assert.Equal(activated.Effects!.SideEffectIds.AsEnumerable(), current.Effects!.SideEffectIds.AsEnumerable());
        Assert.Equal(4, roll.Count);

        double ShieldPenalty(long hull) =>
            Assert
                .Single(boosters.DogmaBonuses(f.PilotId, hull), bonus => bonus.Modifier.Attribute == DogmaAttributeId.ShieldCapacity)
                .Value;
    }

    private sealed class Roll(params double[] fractions) : ICombatBoosterRoll
    {
        internal int Count { get; private set; }

        public double NextFraction() => fractions[Count++];
    }
}
