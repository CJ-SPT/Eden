using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Docking;
using Eden.Data.World.Economy;
using Eden.Data.World.Fittings;
using Eden.Data.World.Insurance;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Market;
using Eden.Data.World.Propulsion;
using Eden.Data.World.Skills;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Skills;
using Eden.Protocol.Characters;
using Eden.Protocol.Combat;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Targeting;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Combat.NpcCombatTests.Fixture;

namespace Eden.Protocol.Tests.Combat;

public sealed class CapsuleCombatTests
{
    private const long Victim = 90000002;
    private const long Capsule = 1000000000002;
    private const int SystemId = 30000144;
    private const int OcularImplant = 9899;
    private const long ActiveImplant = 2000000000400;
    private const long StoredImplant = 2000000000401;
    private const int CapsuleVariant = 9991670;

    private static Fixture Prepare(bool resident = false, double security = 0)
    {
        Fixture f = new(liveWorld: resident, useTestClock: true);
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            string data = System.Text.Json.JsonSerializer.Serialize(new { securityStatus = security });
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems','30000144',{data})");
        }
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Ships.Find(Capsule)!.TypeId = FleetDefinitions.CapsuleType;
            world.Set<Account>().Find(1000002L)!.CloneGrade = AccountCloneGrade.Omega;
            world.SaveChanges();
        }
        f.Db.Store.SetPosition(Capsule, f.Pilot.Position! + new SpacePosition(500, 0, 0), SystemId);
        return f;
    }

    private static void AlmostLost(Fixture f)
    {
        var defense = f.Health.Read(Victim, f.Clock.Now).Defense;
        using WorldDbContext world = new(f.Db.Path);
        world.Add(
            new ShipHealthState
            {
                ShipId = Capsule,
                ShieldCharge = 0,
                ArmorDamage = defense.Armor,
                StructureDamage = defense.Structure - 1,
                UpdatedAt = f.Clock.Now,
            }
        );
        world.SaveChanges();
    }

    private static CombatShot Fire(Fixture f) =>
        f.Weapons.FirePlayerBank(Fixture.PilotId, f.Module, new(Capsule, SpacePosition.Zero), SpacePosition.Zero, f.Clock.Now, 0).Shot;

    private static long AddBodies(Fixture f)
    {
        using WorldDbContext world = new(f.Db.Path);
        var active = world.Add(new SavedJumpClone { PilotId = Victim, Active = true }).Entity;
        var stored = world
            .Add(
                new SavedJumpClone
                {
                    PilotId = Victim,
                    LocationId = f.Pilot.StationId,
                    Name = "Stored body",
                }
            )
            .Entity;
        world.SaveChanges();
        world.AddRange(
            new SavedPilotImplant
            {
                ItemId = ActiveImplant,
                CloneId = active.Id,
                TypeId = OcularImplant,
                Slot = 1,
                Attribute = DogmaAttributeId.Perception,
                Bonus = 3,
            },
            new SavedPilotImplant
            {
                ItemId = StoredImplant,
                CloneId = stored.Id,
                TypeId = OcularImplant,
                Slot = 1,
                Attribute = DogmaAttributeId.Perception,
                Bonus = 3,
            }
        );
        world.Add(new SavedJumpCloneTimer { PilotId = Victim, Time = f.Clock.Now });
        world.SaveChanges();
        return stored.Id;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FatalCapsuleHitRespawnsAtHomeAndPersistsBodyLossWithoutInsuranceOrNpcRewards(bool resident)
    {
        using var f = Prepare(resident);
        long storedBody = AddBodies(f);
        var homes = f.Db.Services.GetRequiredService<IPilotHomeStation>();
        var home = homes.Read(Victim);
        Assert.NotEqual(SystemId, home.SystemId);
        long balance;
        int skills;
        int assets;
        using (WorldDbContext world = new(f.Db.Path))
        {
            balance = world.Set<PilotWallet>().Find(Victim)?.Cents ?? 0;
            skills = world.Set<PilotSkill>().Count(s => s.PilotId == Victim);
            assets = world.Set<OwnedItem>().Count(i => i.OwnerId == Victim);
        }
        AlmostLost(f);
        List<PilotDamage> messages = [];
        f.Db.Services.GetRequiredService<PilotDamageSignal>().Applied += messages.Add;
        Assert.True(Fire(f).Destroyed);
        var message = Assert.Single(messages);
        var replacement = Assert.IsType<DockedPilot>(message.Capsule);
        Assert.Null(replacement.Position);
        Assert.Equal(home.Id, replacement.StationId);
        Assert.Equal(home.SystemId, replacement.SystemId);
        Assert.Equal(FleetDefinitions.CapsuleGroup, replacement.ShipGroupId);
        Assert.NotEqual(Capsule, replacement.ShipId);
        Assert.Null(message.Insurance);
        Assert.Equal(2, message.InventoryChanges.Count);
        f.Db.Services.GetService<LiveWorld>()?.Dispose();
        WorldInitialization.Initialize(new(f.Db.Path), f.Clock);
        Assert.Equal(replacement, f.Db.Store.FindPilot(1000002));
        using WorldDbContext saved = new(f.Db.Path);
        var loss = Assert.Single(saved.Set<ShipLoss>());
        Assert.Equal(Capsule, loss.ShipId);
        Assert.Equal(Fixture.PilotId, loss.AttackerPilotId);
        Assert.Equal(replacement.ShipId, loss.CapsuleId);
        Assert.Null(saved.Ships.Find(Capsule));
        Assert.Null(saved.Set<SavedPilotImplant>().Find(ActiveImplant));
        Assert.Equal(storedBody, Assert.Single(saved.Set<SavedJumpClone>()).Id);
        Assert.NotNull(saved.Set<SavedPilotImplant>().Find(StoredImplant));
        Assert.Equal(1, saved.Set<SavedImplantState>().Find(Victim)!.Revision);
        Assert.Equal(f.Clock.Now, saved.Set<SavedJumpCloneTimer>().Find(Victim)!.Time);
        Assert.Equal(home.Id, Assert.Single(saved.Set<SavedHomeCloneTransfer>()).DestinationStationId);
        Assert.Equal(balance, saved.Set<PilotWallet>().Find(Victim)?.Cents ?? 0);
        Assert.Equal(skills, saved.Set<PilotSkill>().Count(s => s.PilotId == Victim));
        Assert.Equal(assets, saved.Set<OwnedItem>().Count(i => i.OwnerId == Victim));
        Assert.Empty(saved.Set<WorldWreck>());
        Assert.Empty(saved.Set<SavedInsuranceLedger>());
        Assert.Empty(saved.Set<NpcBounty>());
        Assert.Empty(saved.Set<SavedSecurityStatus>());
        var history = f.Db.Services.GetRequiredService<IPilotInteractionHistory>();
        var report = Assert.Single(history.Combat(Victim, 10, null));
        var lostImplant = Assert.Single(report.Items);
        Assert.Equal(OcularImplant, lostImplant.TypeId);
        Assert.Equal(1, lostImplant.Destroyed);
        Assert.Equal(0, lostImplant.Dropped);
        Assert.Single(history.Combat(Fixture.PilotId, 10, null));
        Assert.Equal(0, saved.Database.SqlQueryRaw<long>("SELECT COUNT(*) AS Value FROM pragma_foreign_key_check").Single());
    }

    [Theory]
    [InlineData(4, 8, true, true)]
    [InlineData(4, 5, true, false)]
    [InlineData(4, 8, false, false)]
    public async Task TacticalRecloneSpawnsAtTheFundedFleetShipOrFallsBackToHome(
        int hangarQuantity,
        int cargoQuantity,
        bool mapperActive,
        bool atHost
    )
    {
        const int Nyx = 23913;
        const int OxygenFuelBlock = 4312;
        using var f = Prepare(resident: true);
        string catalog = new WorldDatabase(f.Db.Path).CatalogPath;
        PassiveCatalogFixture.LoadCapitalTravel(catalog);
        PassiveCatalogFixture.LoadCombatBoosters(catalog, new HashSet<int> { BoosterRules.NanoheuristicCloneMapper });
        var live = f.Db.Services.GetRequiredService<LiveWorld>();
        var host = f.Pilot;
        var hostPoint = host.Position! + new SpacePosition(1_000_000, 0, 0);
        f.Db.Store.SetPosition(host.ShipId, hostPoint, SystemId);
        long hangarFuel;
        long cargoFuel;
        using (var action = live.Economy.Begin(new(pilots: [host.PilotId, Victim], systems: [SystemId])))
        {
            action.Ships.Find(host.ShipId)!.TypeId = Nyx;
            long module = Add(CapitalModeRules.TacticalRecloner, InventoryFlag.HighSlot0, 1, true);
            hangarFuel = Add(OxygenFuelBlock, InventoryFlag.FleetHangar, hangarQuantity);
            cargoFuel = Add(OxygenFuelBlock, InventoryFlag.Cargo, cargoQuantity);
            action.Add(
                new ActiveFittedModule
                {
                    ModuleId = module,
                    ShipId = host.ShipId,
                    ExpiresAt = f.Clock.Now + TimeSpan.TicksPerMinute,
                }
            );
            action.Add(
                new SavedBooster
                {
                    ItemId = action.NextItemId(),
                    PilotId = Victim,
                    TypeId = BoosterRules.NanoheuristicCloneMapper,
                    Slot = 65,
                    StartedAt = f.Clock.Now - TimeSpan.TicksPerMinute,
                    ExpiresAt = mapperActive ? f.Clock.Now + TimeSpan.TicksPerHour : f.Clock.Now,
                }
            );
            action.Commit();

            long Add(int type, InventoryFlag flag, int quantity, bool fitted = false)
            {
                long id = action.NextItemId();
                action.Add(
                    new OwnedItem
                    {
                        Id = id,
                        LocationId = host.ShipId,
                        OwnerId = host.PilotId,
                        TypeId = type,
                        Quantity = quantity,
                        FlagId = (int)flag,
                        Online = fitted,
                        Singleton = fitted,
                    }
                );
                return id;
            }
        }
        var fleets = f.Db.Services.GetRequiredService<ICooperativeFleets>();
        var victim = f.Db.Store.FindPilot(1000002)!;
        fleets.Update(Guid.NewGuid(), new(host.PilotId, host.CorpId, host.ShipId, Nyx, SystemId, hostPoint));
        fleets.Update(Guid.NewGuid(), new(Victim, victim.CorpId, Capsule, victim.ShipTypeId, SystemId, victim.Position));
        var fleet = fleets.Create(host.PilotId);
        fleets.Invite(host.PilotId, fleet.Id, Victim, fleet.Members[0].Placement with { Role = FleetRole.Member });
        fleets.Accept(Victim, fleet.Id);
        using var scope = f.Db.Services.CreateScope();
        var space = f.Db.Services.GetRequiredService<SharedSpace>();
        using PilotCallContext context = new(
            1000002,
            victim.Account,
            [victim],
            p => new(f.Db.Store, p, f.Clock, space, [], health: f.Health),
            42,
            SignedSettings.Empty
        );
        context.Select(victim);
        context.Flight.Snapshot();
        context.Flight.Updates.Clear();
        var damage = scope.ServiceProvider.GetRequiredService<PilotDamageMonitor>();
        damage.Enter(context);
        var destruction = f.Db.Services.GetRequiredService<IPilotSelfDestruct>();
        Assert.True(destruction.Complete(Victim, Capsule, SystemId));
        Assert.False(destruction.Complete(Victim, Capsule, SystemId));
        var replacement = f.Db.Store.FindPilot(1000002)!;
        Assert.NotEqual(Capsule, replacement.ShipId);
        Assert.Equal(atHost, replacement.Position is not null);
        damage.Advance(context);
        Assert.Equal(replacement.ShipId, context.Pilot.ShipId);
        if (atHost)
        {
            Assert.Equal(SystemId, replacement.SystemId);
            Assert.InRange(replacement.Position!.DistanceTo(hostPoint), 5000, 30000);
            List<object?> packets = [];
            PilotSessionOutput output = new(
                context,
                1000002,
                42,
                packet =>
                {
                    packets.Add(packet);
                    return Task.CompletedTask;
                },
                _ => { }
            );
            await output.AnnounceTransitionAsync(victim);
            var kinds = packets.Select(PacketKind).ToList();
            Assert.Contains("OnPlayerPodDeath", kinds);
            Assert.True(kinds.IndexOf("OnPlayerPodDeath") < kinds.IndexOf("DoDestinyUpdate"));
            Assert.True(kinds.IndexOf("DoDestinyUpdate") < kinds.IndexOf("session"));
            Assert.Equal("OnPlayerPodRespawn", kinds[^1]);
        }
        await live.FlushAsync();
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(replacement.ShipId, saved.Set<ShipLoss>().Find(Capsule)!.CapsuleId);
        Assert.Equal(atHost ? 0 : 1, saved.Set<SavedHomeCloneTransfer>().Count());
        Assert.Equal(atHost ? 0 : hangarQuantity, saved.Set<OwnedItem>().Find(hangarFuel)?.Quantity ?? 0);
        Assert.Equal(atHost ? cargoQuantity - (10 - hangarQuantity) : cargoQuantity, saved.Set<OwnedItem>().Find(cargoFuel)!.Quantity);
        Assert.Equal(
            atHost ? f.Clock.Now + TimeSpan.TicksPerMinute : null,
            saved.Set<SpatialNavigationState>().Find(replacement.ShipId)?.TacticalRecloneUntil
        );
    }

    [Fact]
    public async Task FatalWarCapsuleAttackSavesItsKillmailAndArchivedValue()
    {
        using var f = Prepare(resident: true, security: .8);
        AddBodies(f);
        AlmostLost(f);
        var live = f.Db.Services.GetRequiredService<LiveWorld>();
        const int attacker = 98000077;
        const int defender = 98000078;
        using (var action = live.Economy.Begin(new(pilots: [Fixture.PilotId, Victim])))
        {
            action.Pilots.Find(Fixture.PilotId)!.CorporationId = attacker;
            action.Pilots.Find(Victim)!.CorporationId = defender;
            action.Add(
                new SavedCorporationWar
                {
                    Id = 71,
                    AttackerId = attacker,
                    DefenderId = defender,
                    Mutual = true,
                    DeclaredAt = f.Clock.Now - TimeSpan.TicksPerDay,
                    StartsAt = f.Clock.Now,
                }
            );
            action.Add(
                new SavedCorporationWar
                {
                    Id = 72,
                    AttackerId = attacker,
                    DefenderId = defender,
                    Mutual = true,
                    DeclaredAt = f.Clock.Now,
                    StartsAt = f.Clock.Now + TimeSpan.TicksPerDay,
                }
            );
            SetPrice(FleetDefinitions.CapsuleType, 10.25m);
            SetPrice(OcularImplant, 123.45m);
            action.Commit();

            void SetPrice(int type, decimal value)
            {
                var row = action.Set<SavedAdjustedPrice>().Find(type) ?? action.Add(new SavedAdjustedPrice { TypeId = type }).Entity;
                row.PriceIsk = value;
            }
        }
        Assert.True(Fire(f).Destroyed);
        var reports = f.Db.Services.GetRequiredService<ICorporationWarReports>();
        var prior = Assert.Single(reports.Kills(71, attacker, WarReportGroup.Capsules));
        Assert.Empty(reports.Kills(71, defender, WarReportGroup.Capsules));
        Assert.Empty(reports.Kills(72, null, null));
        Assert.Equal(Victim, prior.Report.Victim.CharacterId);
        Assert.Equal(Fixture.PilotId, prior.Report.FinalBlow.CharacterId);
        Assert.Equal(133.70m, prior.IskLost);
        Assert.Equal(133.70m, prior.IskDestroyed);
        string hash = WarReportRules.Hash(prior.Report);
        Assert.Null(reports.Kill(72, prior.Report.Id, hash));
        Assert.Null(reports.Kill(71, prior.Report.Id, "invalid hash"));

        using (var action = live.Economy.Begin(new(pilots: [Fixture.PilotId, Victim])))
        {
            action.Pilots.Find(Fixture.PilotId)!.CorporationId = defender;
            action.Pilots.Find(Victim)!.CorporationId = attacker;
            action.Set<SavedAdjustedPrice>().Find(OcularImplant)!.PriceIsk = 400m;
            action.Commit();
        }
        await live.FlushAsync();
        live.Dispose();
        using LiveWorld reopened = new(new(f.Db.Path), f.Clock, _ => { });
        var archived = Assert.IsType<CorporationWarKill>(reports.Kill(null, prior.Report.Id, hash));
        Assert.Equal(attacker, archived.Report.FinalBlow.CorporationId);
        Assert.Equal(defender, archived.Report.Victim.CorporationId);
        Assert.Equal(prior.IskLost, archived.IskLost);
        var totals = reports.Read(71);
        Assert.Equal(1, totals.ShipsKilled[attacker]);
        Assert.Equal(133.70m, totals.IskKilled[attacker]);
        Assert.Equal(new(0, 0, 1, 133.70m), totals.KillsByGroup[FleetDefinitions.CapsuleGroup]);
    }

    [Theory]
    [InlineData(0, ShipSafetyLevel.Full, false, true)]
    [InlineData(.2, ShipSafetyLevel.Full, false, false)]
    [InlineData(.2, ShipSafetyLevel.Partial, false, false)]
    [InlineData(.2, ShipSafetyLevel.Disabled, false, true)]
    [InlineData(.8, ShipSafetyLevel.Partial, false, false)]
    [InlineData(.8, ShipSafetyLevel.Full, true, true)]
    public void CapsuleAttacksUseCriminalSafetyAndExistingLegalRights(double security, ShipSafetyLevel safety, bool suspect, bool allowed)
    {
        using var f = Prepare(security: security);
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Pilots.Find(Fixture.PilotId)!.SafetyLevel = safety;
            if (suspect)
            {
                world.Add(
                    new SavedCrimewatch
                    {
                        PilotId = Victim,
                        SystemId = SystemId,
                        SuspectUntil = f.Clock.Now + CrimewatchRules.FlagDuration.Ticks,
                    }
                );
            }
            world.SaveChanges();
        }
        if (allowed)
        {
            Assert.False(Fire(f).Destroyed);
            using WorldDbContext saved = new(f.Db.Path);
            var state = saved.Set<SavedCrimewatch>().Find(Fixture.PilotId)!;
            Assert.Equal(security > 0 && !suspect ? CrimewatchFlag.Criminal : CrimewatchFlag.None, state.Timers().Flag(f.Clock.Now));
            Assert.True(state.Timers().Weapons.Running(f.Clock.Now));
        }
        else
        {
            var health = f.Health.Read(Victim, f.Clock.Now);
            Assert.Throws<InvalidDataException>(() => Fire(f));
            Assert.Equal(health, f.Health.Read(Victim, f.Clock.Now));
            using WorldDbContext saved = new(f.Db.Path);
            Assert.Null(saved.Set<SavedCrimewatch>().Find(Fixture.PilotId));
            Assert.Empty(saved.Set<ModuleCooldown>());
            Assert.Empty(saved.Set<ShipLoss>());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BodyLossPreservesElapsedTrainingAndBoosterButRebasesTheRemainingQueue(bool resident)
    {
        using var f = Prepare(resident);
        AddBodies(f);
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Set<PilotSkill>().Find(Victim, 3327)!.Points = 250;
            world.Add(
                new SavedBooster
                {
                    ItemId = ActiveImplant + 10,
                    PilotId = Victim,
                    TypeId = 3898,
                    Slot = 1,
                    Bonus = 2,
                    StartedAt = f.Clock.Now,
                    ExpiresAt = f.Clock.Now + TimeSpan.FromDays(1).Ticks,
                }
            );
            world.SaveChanges();
        }
        var training = f.Db.Services.GetRequiredService<IPilotTraining>();
        var old = Assert.Single(training.Save(Victim, [new(3327, 2)], true).Queue);
        f.Clock.Seconds += 30;
        long expected = old.PointsAt(f.Clock.Now);
        AlmostLost(f);
        Fire(f);
        var next = Assert.Single(training.Advance(Victim).Queue);
        Assert.Equal(expected, next.StartPoints);
        Assert.Equal(old.EndPoints, next.EndPoints);
        Assert.True(next.EndTime > old.EndTime);
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(expected, saved.Set<PilotSkill>().Find(Victim, 3327)!.Points);
        Assert.Single(saved.Set<SavedBooster>());
        Assert.NotNull(saved.Set<SavedPilotImplant>().Find(StoredImplant));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedCapsuleSettlementRollsBackBodyTrainingHealthPaymentAndNotifications(bool resident)
    {
        using var f = Prepare(resident);
        AddBodies(f);
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Set<PilotSkill>().Find(Victim, 3327)!.Points = 250;
            world.SaveChanges();
        }
        var training = f.Db.Services.GetRequiredService<IPilotTraining>();
        var queue = Assert.Single(training.Save(Victim, [new(3327, 2)], true).Queue);
        f.Clock.Seconds += 30;
        AlmostLost(f);
        var before = f.Health.Read(Victim, f.Clock.Now);
        List<PilotDamage> messages = [];
        f.Db.Services.GetRequiredService<PilotDamageSignal>().Applied += messages.Add;
        const string reject =
            "CREATE TRIGGER reject_capsule_transfer BEFORE INSERT ON WorldHomeCloneTransfer " + "BEGIN SELECT RAISE(ABORT,'test'); END";
        const string remove = "DROP TRIGGER reject_capsule_transfer";
        if (LiveWorld.Find(f.Db.Path) is { } live)
        {
            using (live.EnterShared("capsule rollback baseline"))
            {
                live.Economy.Flush();
            }
            Assert.True(Fire(f).Destroyed);
            using var snapshot = Assert.IsType<WorldSnapshot>(live.CaptureSnapshot());
            using WorldDbContext world = new(snapshot.Database);
            world.Database.ExecuteSqlRaw(reject);
            Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => snapshot.Project());
            CheckUnchanged(world);
            world.Database.ExecuteSqlRaw(remove);
            snapshot.Project();
            world.ChangeTracker.Clear();
            Assert.Single(world.Set<SavedHomeCloneTransfer>());
            Assert.NotNull(world.Set<ModuleCooldown>().Find(f.Module));
            Assert.Null(world.Set<SavedPilotImplant>().Find(ActiveImplant));
        }
        else
        {
            using WorldDbContext world = new(f.Db.Path);
            world.Database.ExecuteSqlRaw(reject);
            Assert.Throws<DbUpdateException>(() => Fire(f));
            Assert.Empty(messages);
            Assert.Equal(before, f.Health.Read(Victim, f.Clock.Now));
            CheckUnchanged(world);
            world.Database.ExecuteSqlRaw(remove);
            Assert.True(Fire(f).Destroyed);
        }
        Assert.Single(messages);

        void CheckUnchanged(WorldDbContext world)
        {
            Assert.Equal(Capsule, world.Pilots.Find(Victim)!.ActiveShipId);
            Assert.Equal(before.Defense.Structure - 1, world.Set<ShipHealthState>().Find(Capsule)!.StructureDamage);
            Assert.NotNull(world.Set<SavedPilotImplant>().Find(ActiveImplant));
            Assert.Equal(2, world.Set<SavedJumpClone>().Count());
            Assert.Empty(world.Set<SavedHomeCloneTransfer>());
            Assert.Empty(world.Set<SavedCombatReport>());
            Assert.Empty(world.Set<ShipLoss>());
            Assert.Empty(world.Set<ModuleCooldown>());
            Assert.Empty(world.Set<SavedCrimewatch>());
            var savedQueue = Assert.Single(world.Set<QueuedLevel>());
            Assert.Equal(queue.EndTime, savedQueue.EndTime);
            Assert.Equal(queue.StartPoints, world.Set<PilotSkill>().Find(Victim, 3327)!.Points);
        }
    }

    [Fact]
    public async Task ConcurrentFatalHitsCannotDuplicateARespawnOrKillReport()
    {
        using var f = Prepare(resident: true);
        AddBodies(f);
        AlmostLost(f);
        List<PilotDamage> messages = [];
        f.Db.Services.GetRequiredService<PilotDamageSignal>().Applied += messages.Add;
        var outcomes = await Task.WhenAll(
            Enumerable
                .Range(0, 2)
                .Select(_ =>
                    Task.Run(() =>
                    {
                        try
                        {
                            return Fire(f).Destroyed;
                        }
                        catch (InvalidDataException)
                        {
                            return false;
                        }
                    })
                )
        );
        Assert.Single(outcomes, destroyed => destroyed);
        Assert.Single(messages);
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Single(saved.Set<ShipLoss>());
        Assert.Single(saved.Set<SavedHomeCloneTransfer>());
        Assert.Equal(2, saved.Set<SavedCombatReport>().Count());
        Assert.Single(saved.Set<SavedImplantState>());
    }

    [Fact]
    public async Task NativePodDeathPrecedesRemovalAndHomeSessionWithoutCreatingASpaceEgo()
    {
        using var f = Prepare(resident: true);
        AddBodies(f);
        using var scope = f.Db.Services.CreateScope();
        var pilot = f.Db.Store.FindPilot(1000002)!;
        var space = f.Db.Services.GetRequiredService<SharedSpace>();
        using PilotCallContext context = new(
            1000002,
            pilot.Account,
            [pilot],
            p => new(f.Db.Store, p, f.Clock, space, [], health: f.Health),
            42,
            SignedSettings.Empty
        );
        context.Select(pilot);
        context.Flight.Snapshot();
        context.Flight.Updates.Clear();
        var monitor = scope.ServiceProvider.GetRequiredService<PilotDamageMonitor>();
        monitor.Enter(context);
        var before = context.Pilot;
        AlmostLost(f);
        Fire(f);
        scope.ServiceProvider.GetRequiredService<PilotUpdateCoordinator>().ApplyPlayerDamage(context);
        Assert.Null(context.Pilot.Position);
        Assert.False(context.Flight.InBallpark);
        Assert.Null(space.FindOnline(SystemId, Capsule));
        Assert.Null(space.FindOnline(context.Pilot.SystemId, context.Pilot.ShipId));
        Assert.DoesNotContain(context.Flight.Updates, u => u.Command is DestinyCommand.AddBalls);
        Assert.Contains(context.Flight.Updates, u => u.Command is DestinyCommand.RemoveBall { Id: Capsule, Explode: true });
        Assert.Contains(context.Notifications, n => n is ServerImplantsChanged);
        Assert.Contains(context.Notifications, n => n is JumpCloneCacheInvalidated);
        List<object?> packets = [];
        PilotSessionOutput output = new(
            context,
            1000002,
            42,
            packet =>
            {
                packets.Add(packet);
                return Task.CompletedTask;
            },
            _ => { }
        );
        await output.AnnounceTransitionAsync(before);
        var kinds = packets.Select(PacketKind).ToList();
        Assert.True(kinds.IndexOf("OnDamageMessage") < kinds.IndexOf("OnPlayerPodDeath"));
        Assert.True(kinds.IndexOf("OnPlayerPodDeath") < kinds.IndexOf("DoDestinyUpdate"));
        Assert.True(kinds.IndexOf("DoDestinyUpdate") < kinds.IndexOf("session"));
        var session = Assert.IsType<BlueInstance>(packets[kinds.IndexOf("session")]);
        var body = BlueRead.Tuple(BlueRead.Tuple(session.State, 14)[4], 3);
        var changes = Assert.IsType<Dictionary<string, object?>>(BlueRead.Tuple(body[1], 2)[1]);
        Assert.Equal(new object?[] { null, context.Pilot.StationId }, changes["stationid"]);
        Assert.Equal(new object?[] { SystemId, null }, changes["solarsystemid"]);
        Assert.Equal(new object?[] { Capsule, context.Pilot.ShipId }, changes["shipid"]);
        Assert.All(packets, packet => Assert.NotEmpty(BlueMarshal.Encode(packet)));
    }

    private static string PacketKind(object? packet)
    {
        var model = Assert.IsType<BlueInstance>(packet);
        if (model.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal))
        {
            return "session";
        }
        var fields = BlueRead.Tuple(model.State, 14);
        return BlueMarshal.Text(BlueRead.Tuple(Assert.IsType<BlueInstance>(fields[2]).State, 4)[1]);
    }

    [Theory]
    [InlineData(FleetDefinitions.CapsuleType)]
    [InlineData(CapsuleVariant)]
    public void EveryCapsuleGroupVariantUsesBodyLossAndAStandardHomeCapsule(int type)
    {
        using var f = Prepare();
        if (type != FleetDefinitions.CapsuleType)
        {
            using CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true);
            catalog.Database.ExecuteSql($"INSERT INTO ItemType(Id,Name,GroupId,Mass,Radius) VALUES ({type},'Test capsule',29,32000,2)");
            catalog.Database.ExecuteSql(
                $"INSERT INTO TypeAttribute SELECT {type},AttributeId,Value FROM TypeAttribute WHERE ItemTypeId=670"
            );
            string data = "{\"published\":1,\"volume\":1000}";
            catalog.Database.ExecuteSql($"INSERT INTO SourceRecord VALUES ('client/types',{type.ToString()},{data})");
            using WorldDbContext world = new(f.Db.Path);
            world.Ships.Find(Capsule)!.TypeId = type;
            world.SaveChanges();
        }
        AlmostLost(f);
        Assert.True(Fire(f).Destroyed);
        var replacement = f.Db.Store.FindPilot(1000002)!;
        Assert.Equal(FleetDefinitions.CapsuleType, replacement.ShipTypeId);
        Assert.Null(replacement.Position);
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(type, Assert.Single(saved.Set<ShipLoss>()).TypeId);
        Assert.Single(saved.Set<SavedHomeCloneTransfer>());
        Assert.Empty(saved.Set<WorldWreck>());
    }

    [Fact]
    public async Task AuroralPodDeathPreservesOnlyThePermanentImplantAndReplacesTheGoldenCapsule()
    {
        using var f = Prepare();
        CapsuleTestData.Load(f.Db);
        long savedBody = AddBodies(f);
        const long auroralItem = 2000000000402;
        var docked = f.Db.Store.FindPilot(1000002)!;
        f.Db.Store.SetPosition(Capsule, null);
        using (WorldDbContext saved = new(f.Db.Path))
        {
            saved.Add(
                new OwnedItem
                {
                    Id = auroralItem,
                    OwnerId = Victim,
                    TypeId = ImplantRules.AuroralType,
                    Quantity = 1,
                    FlagId = (int)InventoryFlag.Hangar,
                    LocationId = docked.StationId,
                }
            );
            saved.SaveChanges();
        }
        var implants = f.Db.Services.GetRequiredService<IPilotImplants>();
        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            var installed = implants.Install(Victim, auroralItem);
            long originalBody = Assert.Single(installed.Snapshot.Implants, i => i.ItemId == auroralItem).CloneId;
            Assert.Equal(FleetDefinitions.AuroralCapsuleType, installed.Capsule?.TypeId);
            f.Db.Store.SetPosition(Capsule, f.Pilot.Position! + new SpacePosition(500, 0, 0), SystemId);
            var defense = f.Health.Read(Victim, f.Clock.Now).Defense;
            using (var action = live.Economy.Begin(new(pilots: [Victim], ships: [Capsule])))
            {
                var health = action.Set<ShipHealthState>().Find(Capsule) ?? action.Add(new ShipHealthState { ShipId = Capsule }).Entity;
                health.ShieldCharge = 0;
                health.ArmorDamage = defense.Armor;
                health.StructureDamage = defense.Structure - 1;
                health.UpdatedAt = f.Clock.Now;
                action.Commit();
            }
            Assert.True(Fire(f).Destroyed);
            var replacement = f.Db.Store.FindPilot(1000002)!;
            Assert.Equal(FleetDefinitions.AuroralCapsuleType, replacement.ShipTypeId);
            Assert.NotEqual(Capsule, replacement.ShipId);
            Assert.Null(replacement.Position);
            var retained = Assert.Single(implants.Read(Victim).Implants);
            Assert.Equal(auroralItem, retained.ItemId);
            Assert.NotEqual(originalBody, retained.CloneId);
            var history = f.Db.Services.GetRequiredService<IPilotInteractionHistory>();
            var loss = Assert.Single(history.Combat(Victim, 10, null));
            Assert.Equal(OcularImplant, Assert.Single(loss.Items).TypeId);
            await live.FlushAsync();
        }
        using LiveWorld reopened = new(new(f.Db.Path), f.Clock, _ => { });
        Assert.Equal(auroralItem, Assert.Single(implants.Read(Victim).Implants).ItemId);
        Assert.Equal(FleetDefinitions.AuroralCapsuleType, f.Db.Store.FindPilot(1000002)!.ShipTypeId);
        Assert.Equal(savedBody, reopened.Economy.Inspect(world => world.Set<SavedPilotImplant>().Find(StoredImplant)!.CloneId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OfflineCapsuleLossRemovesTimedPresenceInsteadOfPublishingTheDockedReplacement(bool resident)
    {
        using var f = Prepare(resident);
        var crimewatch = f.Db.Services.GetRequiredService<IPilotCrimewatch>();
        crimewatch.Disconnect(Victim, Capsule);
        Assert.Single(crimewatch.LoggedOff(SystemId));
        AlmostLost(f);
        Assert.True(Fire(f).Destroyed);
        Assert.Empty(crimewatch.LoggedOff(SystemId));
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Null(saved.Set<SavedLogoff>().Find(Victim));
        Assert.Null(f.Db.Store.FindPilot(1000002)!.Position);
    }

    [Fact]
    public void InvalidSavedHomeFallsBackWithoutChangingHomeSettingsOrOtherAssets()
    {
        using var f = Prepare();
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Set<SavedHomeStation>().Find(Victim)!.StationId = 1;
            world.SaveChanges();
        }
        var home = f.Db.Services.GetRequiredService<IPilotHomeStation>().Read(Victim);
        Assert.True(home.IsFallback);
        AlmostLost(f);
        Fire(f);
        Assert.Equal(home.Id, f.Db.Store.FindPilot(1000002)!.StationId);
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(1, saved.Set<SavedHomeStation>().Find(Victim)!.StationId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingHomeAndFallbackRollBackTheFatalHitInsteadOfLosingThePilot(bool resident)
    {
        using var f = Prepare(resident);
        AddBodies(f);
        AlmostLost(f);
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Set<SavedHomeStation>().Find(Victim)!.StationId = 1;
            world.Pilots.Find(Victim)!.SchoolId = -1;
            world.Ships.Find(Capsule)!.StationId = 1;
            world.SaveChanges();
        }
        var before = f.Health.Read(Victim, f.Clock.Now);
        var error = Assert.Throws<InvalidDataException>(() => Fire(f));
        Assert.Contains("home station", error.Message);
        Assert.Equal(before, f.Health.Read(Victim, f.Clock.Now));
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(Capsule, saved.Pilots.Find(Victim)!.ActiveShipId);
        Assert.NotNull(saved.Set<SavedPilotImplant>().Find(ActiveImplant));
        Assert.Empty(saved.Set<ShipLoss>());
        Assert.Empty(saved.Set<SavedHomeCloneTransfer>());
        Assert.Empty(saved.Set<ModuleCooldown>());
        Assert.Empty(saved.Set<SavedCrimewatch>());
    }
}
