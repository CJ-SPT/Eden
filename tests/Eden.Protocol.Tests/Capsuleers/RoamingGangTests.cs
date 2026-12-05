using Eden.Data.Catalog.Capsuleers;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Repair;
using Eden.Gameplay.Ships;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Operations;
using Eden.Protocol.Flight;
using Eden.Server;
using Eden.Server.Maintenance;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Configuration;
using Eden.World.Docking;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Propulsion;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed class RoamingGangTests
{
    private const int Home = 30000141;
    private const int Away = 30000142;
    private const int HomeStation = 60015157;
    private const int AwayStation = 60003760;
    private const long Human = 90000001;

    [Fact]
    public async Task ConfiguredGangFormsWithSoloRoamsOffAndRestoresItsDeadlines()
    {
        var combat = CapsuleerCombatRoutinePolicy.Default with
        {
            GangFormationPercent = 100,
            GangFormationSeconds = 9,
            GangRallyMaximumJumps = 1,
            GangRallySeconds = 90,
            GangSortieMaximumJumps = 1,
            GangSortieSeconds = 150,
            ScoutLeadSeconds = 0,
        };
        using var fixture = new Fixture(unattended: true, remoteMembers: 2, combatRoutine: combat, roamPercent: 0);
        var gang = fixture.Form();
        Assert.Null(gang.Regional);
        Assert.Equal(2, gang.Systems.Length);
        Assert.Equal(2, gang.Members.Count(member => member.Rally is not null));
        Assert.Equal(TimeSpan.FromSeconds(81).Ticks, gang.RallyUntil - gang.DepartAt);
        Assert.Equal(TimeSpan.FromSeconds(141).Ticks, gang.ReturnAt - gang.DepartAt);
        Assert.Equal(gang.DepartAt, RoamingGangRules.Departure(gang, PvpRole.Damage));

        await fixture.Live.FlushAsync();
        fixture.Restart(unattended: true);
        fixture.Tick();
        var restored = fixture.Live.HaulerCheckpoints[gang.LeaderId].Work.Gang!;
        Assert.Equal((gang.DepartAt, gang.RallyUntil, gang.ReturnAt), (restored.DepartAt, restored.RallyUntil, restored.ReturnAt));
        Assert.Equal(restored.DepartAt, RoamingGangRules.Departure(restored, PvpRole.Damage));
    }

    [Fact]
    public void FormingGangWakesAtItsReturnDeadlineBeforeScheduledDeparture()
    {
        var combat = CapsuleerCombatRoutinePolicy.Default with
        {
            GangFormationPercent = 100,
            GangFormationSeconds = 300,
            GangSortieSeconds = 60,
        };
        using var fixture = new Fixture(unattended: true, combatRoutine: combat);
        var gang = fixture.Form();
        var work = fixture.Live.HaulerCheckpoints[gang.LeaderId].Work;
        Assert.True(gang.ReturnAt < gang.DepartAt);
        Assert.Equal(HaulerActivity.Docked, work.Activity);
        Assert.Equal(gang.ReturnAt, work.DueTicks);
    }

    [Fact]
    public void FormationReservesTheOnlyTacklerAndDamageDealerWithinTheConfiguredSize()
    {
        static RoamingGangRecruit Recruit(long id, bool tackle = false, bool damage = true) =>
            new(new(id, id, PvpRole.Brawler) { DamageCapable = damage }, id, tackle);

        // The leader and first two recruits have no point. The fourth is the fastest and the only tackler.
        RoamingGangRecruit[] available = [Recruit(1), Recruit(2), Recruit(3), Recruit(4, tackle: true)];
        Assert.Empty(RoamingGangRules.SelectRoster(available[..3], 3));
        var roster = RoamingGangRules.SelectRoster(available, 3);
        Assert.Equal([1L, 3L, 4L], roster.Select(member => member.PilotId));
        Assert.Equal(4, Assert.Single(roster, member => member.Role == PvpRole.Tackle).PilotId);
        Assert.Equal(3, Assert.Single(roster, member => member.Role == PvpRole.Scout).PilotId);

        available = [Recruit(1, damage: false), Recruit(2, tackle: true, damage: false), Recruit(3)];
        roster = RoamingGangRules.SelectRoster(available, 3);
        Assert.Equal(1, Assert.Single(roster, member => member.Role == PvpRole.Scout).PilotId);
        Assert.Equal(3, Assert.Single(roster, member => member.DamageCapable).PilotId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void StationFormsAndLaunchesThreeShipsWithOneFittedTackler(int tackleSlot)
    {
        using var fixture = new Fixture(gangSize: 3);
        long tackler;
        using (var action = fixture.Live.Economy.Begin())
        {
            var crew = action
                .Set<SavedCapsuleerHauler>()
                .Where(row => row.SourceStationId == HomeStation)
                .AsEnumerable()
                .Where(row => action.Set<SavedCapsuleerSuspension>().Find(row.PilotId) is null)
                .OrderBy(row => row.PilotId)
                .ToArray();
            Assert.Equal(4, crew.Length);
            tackler = crew[tackleSlot].PilotId;
            foreach (var row in crew.Where(row => row.PilotId != tackler))
            {
                var point = action.Set<OwnedItem>().Single(item => item.OwnerId == row.PilotId && item.Online && item.TypeId == 447);
                point.Online = false;
            }
            action.Commit();
        }
        var gang = fixture.Form();
        Assert.Equal(3, gang.Members.Length);
        Assert.Equal(tackler, Assert.Single(gang.Members, member => member.Role == PvpRole.Tackle).PilotId);
        Assert.NotEqual(tackler, Assert.Single(gang.Members, member => member.Role == PvpRole.Scout).PilotId);
        var launched = new HashSet<long>();
        for (int turn = 0; turn < 120 && launched.Count < gang.Members.Length; turn++)
        {
            fixture.Tick();
            foreach (var member in gang.Members.Where(member => fixture.Scheduler.Hauler(member.PilotId)!.Pilot.Position is not null))
            {
                launched.Add(member.PilotId);
            }
        }
        Assert.Equal(gang.Members.Length, launched.Count);
    }

    [Fact]
    public void CorporateAffiliationChangesReturnAnActiveGang()
    {
        using Fixture fixture = new(gangSize: 3);
        const int employer = Eden.Gameplay.Corporations.CorporationRules.FirstCorporationId;
        long rival;
        using (var action = fixture.Live.Economy.Begin())
        {
            foreach (var agent in action.Set<SavedCapsuleerAgent>())
            {
                action.Pilots.Find(agent.PilotId)!.CorporationId = employer;
            }
            rival = action.Set<SavedCapsuleerAgent>().OrderBy(agent => agent.PilotId).First().PilotId;
            action.Pilots.Find(rival)!.CorporationId = employer + 1;
            action.Commit();
        }
        var gang = fixture.Form();
        Assert.DoesNotContain(gang.Members, member => member.PilotId == rival);
        var changed = gang.Members.First(member => member.PilotId != gang.LeaderId);
        using (var action = fixture.Live.Economy.Begin())
        {
            action.Pilots.Find(changed.PilotId)!.CorporationId = employer + 1;
            action.Commit();
        }
        for (int turn = 0; turn < 120; turn++)
        {
            fixture.Tick();
            if (fixture.Live.HaulerCheckpoints[gang.LeaderId].Work.Gang!.Phase == RoamingGangPhase.Returning)
            {
                break;
            }
        }
        var returned = fixture.Live.HaulerCheckpoints[gang.LeaderId].Work.Gang!;
        Assert.Equal(gang.Sequence, returned.Sequence);
        Assert.Equal(RoamingGangPhase.Returning, returned.Phase);
        Assert.Contains("affiliations changed", returned.Reason);
        Assert.Equal(returned, fixture.Live.HaulerCheckpoints[changed.PilotId].Work.Gang);
        Assert.Equal(employer + 1, fixture.Scheduler.Hauler(changed.PilotId)!.Pilot.CorpId);
    }

    [Fact]
    public void ScoutCommitsOnlyWithVisibleActiveDamageSupportWithinReachOfTheOpponent()
    {
        var scout = new RoamingGangMember(1, 11, PvpRole.Scout) { Hull = HullClass.Frigate };
        var wing = new RoamingGangMember(2, 22, PvpRole.Tackle) { Hull = HullClass.Frigate };
        PilotSighting At(long pilot, long ship, double x) =>
            new(pilot, ship, 603, HullClass.Frigate, 0, null, new(x, 0, 0), SpacePosition.Zero, 0);
        var target = At(3, 33, 1_000);
        var nearby = At(2, 22, target.Position.X + RoamingGangRules.ScoutBackupMeters);
        var gang = new RoamingGang(1, 1, 1, 1, 2, [Home, Away], 1, [scout, wing], 0, 10) { Phase = RoamingGangPhase.Hunting };
        bool Commit(RoamingGang command, PilotSighting[] seen, double range = 2_000, double threat = 1) =>
            RoamingGangRules.CanScoutTackle(command, scout, SpacePosition.Zero, 0, 0, range, target, seen, threat);

        Assert.True(Commit(gang, [nearby]));
        Assert.False(Commit(gang, []));
        Assert.False(Commit(gang, [nearby with { Position = nearby.Position + new SpacePosition(1, 0, 0) }]));
        Assert.False(Commit(gang, [nearby with { ShipId = 99 }]));
        Assert.False(Commit(gang, [nearby], range: 0));
        Assert.False(Commit(gang, [nearby], range: 999));
        Assert.False(Commit(gang, [nearby], threat: PvpTactics.Threat(HullClass.Battleship)));
        Assert.False(Commit(gang with { Members = [scout, wing with { DamageCapable = false }] }, [nearby]));
        Assert.False(Commit(gang with { Members = [scout, wing with { Status = RoamingGangMemberStatus.Lost }] }, [nearby]));
        Assert.False(Commit(gang with { Phase = RoamingGangPhase.Returning }, [nearby]));
    }

    [Fact]
    public void ScoutCommitsWhenHelpCanArriveBeforeItsHoldGivesOut()
    {
        var scout = new RoamingGangMember(1, 11, PvpRole.Scout) { Hull = HullClass.Frigate };
        var wing = new RoamingGangMember(2, 22, PvpRole.Damage) { Hull = HullClass.Destroyer };
        var gang = new RoamingGang(1, 1, 1, 1, 2, [Home, Away], 1, [scout, wing], 0, 10) { Phase = RoamingGangPhase.Hunting };
        PilotSighting target = new(3, 33, 603, HullClass.Frigate, 0, null, new(1_000, 0, 0), SpacePosition.Zero, 0);

        bool Commit(long ship, double arrival, double tank = 1, double opposition = 1, double capacitor = 24) =>
            RoamingGangRules.CanScoutTackle(
                gang,
                scout,
                SpacePosition.Zero,
                0,
                1_000,
                2_000,
                target,
                [],
                opposition,
                [new(ship, arrival)],
                RoamingGangRules.ScoutHoldSeconds(tank, opposition, PvpTactics.Threat(scout.Hull), capacitor)
            );

        Assert.True(Commit(wing.ShipId, 12));
        Assert.False(Commit(wing.ShipId, 22));
        Assert.False(Commit(wing.ShipId, 12, tank: .5));
        Assert.False(Commit(wing.ShipId, 12, capacitor: 10));
        Assert.False(Commit(wing.ShipId, 12, opposition: PvpTactics.Threat(HullClass.Battleship)));
        Assert.False(Commit(99, 12));
    }

    [Fact]
    public async Task RemoteWingmatesRallyThroughRealGateBeforeDeparting()
    {
        using var fixture = new Fixture(unattended: true, remoteMembers: 2);
        var gang = fixture.Form();
        var remote = gang.Members.Where(member => member.Rally is not null).ToArray();
        Assert.Equal(2, remote.Length);
        Assert.True(gang.RallyUntil > gang.DepartAt);
        Assert.All(remote, member => Assert.Equal(2, member.Rally!.Systems.Length));
        bool reopened = false;
        for (int turn = 0; turn < RoamingGangRules.RallyTicks / TimeSpan.TicksPerSecond; turn++)
        {
            fixture.Tick();
            var current = fixture.Live.HaulerCheckpoints[gang.LeaderId].Work.Gang!;
            if (current.Phase == RoamingGangPhase.Hunting)
            {
                Assert.Equal(0, current.RallyUntil);
                Assert.True(reopened);
                Assert.All(remote, member => Assert.Equal(gang.HomeStationId, fixture.Live.Economy.Peek<Ship>(member.ShipId)!.StationId));
                Assert.Equal(0, fixture.Scheduler.Read().Failures);
                return;
            }
            Assert.Equal(RoamingGangPhase.Forming, current.Phase);
            if (
                !reopened
                && remote.Any(member =>
                    fixture.Live.HaulerCheckpoints.GetValueOrDefault(member.PilotId)?.Work.Journey?.Kind == TrafficJourneyKind.GangRally
                )
            )
            {
                await fixture.Live.FlushAsync();
                fixture.Restart(unattended: true);
                fixture.Tick();
                Assert.Equal(gang.RallyUntil, fixture.Live.HaulerCheckpoints[gang.LeaderId].Work.Gang!.RallyUntil);
                reopened = true;
            }
        }
        var details = gang.Members.Select(member =>
        {
            var observed = fixture.Scheduler.Hauler(member.PilotId);
            var job = fixture.Live.CapsuleerJobs.GetValueOrDefault(member.PilotId);
            return $"{member.PilotId} {observed?.Pilot.SystemId} {observed?.Work.Activity} {observed?.Work.WaitingReason} job={job}";
        });
        Assert.Fail($"The remote wing did not rally and depart. {string.Join(" | ", details)}");
    }

    [Fact]
    public void LogisticsUsesALockAndPaidRepairCycleForItsDamagedWingmate()
    {
        using var fixture = new Fixture(unattended: true, logisticsCatalog: true);
        using CatalogDbContext catalog = new(fixture.Database.CatalogPath);
        const int armorRepairer = 11355;
        long actor;
        long module;
        using (var action = fixture.Live.Economy.Begin())
        {
            actor = action
                .Set<SavedCapsuleerHauler>()
                .AsEnumerable()
                .Where(row => action.Set<SavedCapsuleerSuspension>().Find(row.PilotId) is null)
                .Max(row => row.PilotId);
            long ship = action.Pilots.Find(actor)!.ActiveShipId;
            var fitted = action.Filter<OwnedItem>(item => item.LocationId == ship).ToArray();
            foreach (var item in fitted.Where(item => InventoryDefinitions.IsHighSlot(item.FlagId)))
            {
                action.RemoveRange(action.Filter<OwnedItem>(charge => charge.LocationId == item.Id).ToArray());
                action.Remove(item);
            }
            CapsuleerCommunityStore.GrantRequirements(action, catalog, actor, armorRepairer, []);
            module = InventoryPersistence.NextId(action);
            action.Add(
                new OwnedItem
                {
                    Id = module,
                    OwnerId = actor,
                    LocationId = ship,
                    TypeId = armorRepairer,
                    Quantity = 1,
                    Singleton = true,
                    Online = true,
                    FlagId = (int)InventoryFlag.HighSlot0,
                }
            );
            action.Commit();
        }
        var gang = fixture.Form() with { Phase = RoamingGangPhase.Hunting };
        var logistics = gang.Members.Single(member => member.PilotId == actor);
        var wing = gang.Members.First(member => member.PilotId != actor);
        Assert.Equal(PvpRole.Logistics, logistics.Role);
        Assert.False(logistics.DamageCapable);
        var health = fixture.Host.GetRequiredService<IPilotHealth>();
        double armor = health.Read(wing.PilotId, fixture.Clock.Now).Defense.Armor;
        using (var action = fixture.Live.Economy.Begin())
        {
            var position = SystemObjects.Geometry(catalog, Home).First(body => body.DestinationGateId is not null).Position;
            SqliteWorld.SetPosition(action, catalog, logistics.ShipId, position, Home, fixture.Clock.Now);
            SqliteWorld.SetPosition(action, catalog, wing.ShipId, position + new SpacePosition(1_000, 0, 0), Home, fixture.Clock.Now);
            var damage = action.Set<ShipHealthState>().Find(wing.ShipId) ?? action.Add(new ShipHealthState { ShipId = wing.ShipId }).Entity;
            damage.ArmorDamage = armor / 2;
            damage.UpdatedAt = fixture.Clock.Now;
            action.Commit();
        }
        var pilot = fixture.Host.GetRequiredService<SqliteWorld>().FindPilot(-1, actor)!;
        var defense = fixture.Host.GetRequiredService<CapsuleerDefense>();
        double before = health.Read(wing.PilotId, fixture.Clock.Now).Remaining.Armor;
        Assert.Equal(armor / 2, before);
        Assert.Contains(
            defense.Observe(pilot, fixture.Live.CapsuleerActivity.Read().ElapsedTicks),
            contact => contact.ShipId == wing.ShipId
        );
        CapsuleerDefenseResult Advance(CapsuleerDefenseState? state, long now) =>
            defense.Advance(pilot, new(), state, now, 0, [], pvpRole: PvpRole.Logistics, gang: gang);

        var acquiring = Assert.IsType<CapsuleerDefenseState>(Advance(null, fixture.Clock.Now).State);
        Assert.Empty(acquiring.RemoteRepairs);
        Assert.Equal(wing.ShipId, acquiring.RepairLock!.TargetId);
        var locked = Assert.IsType<CapsuleerDefenseState>(Advance(acquiring, acquiring.RepairLock.ReadyAt).State);
        var cycle = Assert.Single(locked.RemoteRepairs);
        Assert.Equal(module, cycle.Module.ItemId);
        Assert.Equal(RemoteRepairKind.Armor, cycle.Module.Kind);
        Assert.Equal(before, health.Read(wing.PilotId, cycle.StartedAt).Remaining.Armor);
        _ = Advance(locked, cycle.CompletesAt);
        Assert.True(health.Read(wing.PilotId, cycle.CompletesAt).Remaining.Armor > before);
    }

    [Fact]
    public void GangFormsInUnattendedNullsec()
    {
        using var fixture = new Fixture(unattended: true);
        var activity = fixture.Host.GetRequiredService<IHumanPresence>();
        Assert.True(activity.Read().Active);
        Assert.Empty(activity.Read().ActiveSystems);

        var gang = fixture.Form();

        Assert.Equal(HomeStation, gang.HomeStationId);
        Assert.Equal(4, gang.Members.Length);
        Assert.Equal(RoamingGangPhase.Forming, gang.Phase);
        Assert.Empty(activity.Read().ActiveSystems);
        Assert.Equal(0, fixture.Scheduler.Read().Failures);
    }

    [Fact]
    public async Task GangFormsTravelsWithoutAnObserverAndReturnsAfterRestart()
    {
        using var fixture = new Fixture();
        RoamingGang? original = null;
        for (int turn = 0; turn < 120; turn++)
        {
            fixture.Tick();
            original = fixture
                .Live.HaulerCheckpoints.Values.Select(checkpoint => checkpoint.Work.Gang)
                .FirstOrDefault(gang => gang is not null);
            if (original is not null)
            {
                break;
            }
        }
        Assert.True(
            original is not null,
            string.Join(
                Environment.NewLine,
                fixture.Live.HaulerCheckpoints.Values.Select(value =>
                    $"{value.PilotId}: {value.Work.Activity}, {value.Work.WaitingReason}, gang {value.Work.Gang}"
                )
            )
        );
        Assert.Equal(4, original.Members.Length);
        Assert.Contains(original.Members, member => member.Role == PvpRole.Scout);
        Assert.Contains(original.Members, member => member.Role == PvpRole.Tackle);
        Assert.All(original.Members, member => Assert.Equal(original.Id, fixture.Live.HaulerCheckpoints[member.PilotId].Work.Gang!.Id));
        var ids = original.Members.Select(member => member.PilotId).ToArray();
        var visited = new HashSet<long>();
        for (int turn = 0; turn < 240; turn++)
        {
            fixture.Tick();
            foreach (long pilot in ids)
            {
                if (fixture.Scheduler.Hauler(pilot)!.Pilot.SystemId == Away)
                {
                    visited.Add(pilot);
                }
            }
            if (visited.Count > 0)
            {
                break;
            }
        }
        Assert.NotEmpty(visited);
        Assert.DoesNotContain(Away, fixture.Host.GetRequiredService<IHumanPresence>().Read().ActiveSystems);
        var before = fixture.Live.HaulerCheckpoints[original.Id].Work.Gang!;
        await fixture.Live.FlushAsync();
        fixture.Restart();
        _ = fixture.Scheduler.Jobs();
        var restored = fixture.Live.HaulerCheckpoints[original.Id].Work.Gang!;
        Assert.Equal(before.Id, restored.Id);
        Assert.Equal(before.Sequence, restored.Sequence);
        Assert.Equal(before.LeaderId, restored.LeaderId);
        Assert.Equal(before.Members, restored.Members);
        Assert.Equal(before.Systems, restored.Systems);
        for (int turn = 0; turn < 1200; turn++)
        {
            fixture.Tick();
            foreach (long pilot in ids)
            {
                if (fixture.Scheduler.Hauler(pilot)!.Pilot.SystemId == Away)
                {
                    visited.Add(pilot);
                }
            }
            if (ids.All(pilot => fixture.Live.HaulerCheckpoints[pilot].Work.Gang is { Phase: RoamingGangPhase.Complete }))
            {
                break;
            }
        }
        Assert.Equal(ids.Length, visited.Count);
        Assert.All(
            ids,
            pilot =>
            {
                var observation = fixture.Scheduler.Hauler(pilot)!;
                Assert.True(
                    observation.Work.Gang?.Phase == RoamingGangPhase.Complete,
                    $"Pilot {pilot}: {observation.Work.Gang}, station {observation.Pilot.StationId}, work {observation.Work.Activity}, "
                        + $"due {observation.Work.DueTicks}, tick {observation.Work.ActiveTicks}, {observation.Work.WaitingReason}, "
                        + string.Join(',', observation.Work.Gang!.Members.Select(member => $"{member.PilotId}:{member.Status}"))
                );
                Assert.Null(observation.Pilot.Position);
                Assert.Equal(HomeStation, observation.Pilot.StationId);
                Assert.Equal(
                    RoamingGangMemberStatus.Returned,
                    observation.Work.Gang!.Members.Single(member => member.PilotId == pilot).Status
                );
            }
        );
        Assert.Equal(0, fixture.Scheduler.Read().Failures);
    }

    [Fact]
    public void RejectedGangPublicationPreservesMembersAndWarmPublicationUsesNoSql()
    {
        using var fixture = new Fixture();
        for (int turn = 0; turn < 120 && !fixture.Live.HaulerCheckpoints.Values.Any(checkpoint => checkpoint.Work.Gang is not null); turn++)
        {
            fixture.Tick();
        }
        var checkpoint = fixture.Live.HaulerCheckpoints.Values.First(value => value.Work.Gang is not null);
        var gang = checkpoint.Work.Gang!;
        var nextGang = RoamingGangRules.Report(gang, 99, Home, 50009991, 0);
        var job = fixture.Live.CapsuleerJobs[checkpoint.PilotId];
        using (var rejected = new CapsuleerOperation(fixture.Database, job, fixture.Host.GetRequiredService<MarketChangeSignal>()))
        {
            rejected.GangEnrollments.Add(checkpoint with { Work = checkpoint.Work with { Gang = nextGang } });
        }
        Assert.Same(gang, fixture.Live.HaulerCheckpoints[checkpoint.PilotId].Work.Gang);
        using (
            var stale = new CapsuleerOperation(
                fixture.Database,
                job with
                {
                    Revision = job.Revision - 1,
                },
                fixture.Host.GetRequiredService<MarketChangeSignal>()
            )
        )
        {
            Assert.Throws<InvalidOperationException>(() =>
                stale.Commit(job.Next(job.DueTicks, job.Action), null, checkpoint with { Work = checkpoint.Work with { Gang = nextGang } })
            );
        }
        Assert.All(gang.Members, member => Assert.Same(gang, fixture.Live.HaulerCheckpoints[member.PilotId].Work.Gang));
        using (var metrics = SessionPerformance.Begin("warm gang publication", _ => { }, force: true)!)
        {
            using var operation = new CapsuleerOperation(fixture.Database, job, fixture.Host.GetRequiredService<MarketChangeSignal>());
            operation.Commit(job.Next(job.DueTicks, job.Action), null, checkpoint with { Work = checkpoint.Work with { Gang = nextGang } });
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        Assert.All(gang.Members, member => Assert.Same(nextGang, fixture.Live.HaulerCheckpoints[member.PilotId].Work.Gang));
        var current = fixture.Live.CapsuleerJobs[checkpoint.PilotId];
        using (var staleWorker = new CapsuleerOperation(fixture.Database, current, fixture.Host.GetRequiredService<MarketChangeSignal>()))
        {
            staleWorker.Commit(current.Next(current.DueTicks, current.Action), null, checkpoint);
        }
        Assert.All(gang.Members, member => Assert.Same(nextGang, fixture.Live.HaulerCheckpoints[member.PilotId].Work.Gang));
        using var captured = Assert.IsType<WorldSnapshot>(fixture.Live.CaptureSnapshot());
        captured.Project();
        using var reopened = new WorldDbContext(captured.Database);
        Assert.All(
            gang.Members,
            member =>
            {
                var restored = HaulerCheckpoint.Read(
                    reopened.Set<SavedCapsuleerHauler>().Single(row => row.PilotId == member.PilotId).Progress
                )!;
                Assert.Equal(nextGang.Revision, restored.Gang!.Revision);
                Assert.Equal(99, restored.Gang.Sighting!.ShipId);
            }
        );
    }

    [Fact]
    public void UnobservedAutonomousContactCanBeLockedTackledAndDamagedWithoutSql()
    {
        using var fixture = new Fixture();
        var gang = fixture.Form();
        long attackerId = gang.Members.Single(member => member.Role == PvpRole.Tackle).PilotId;
        long victimId;
        long victimShip;
        var ships = fixture.Host.GetRequiredService<SqliteWorld>();
        DockedPilot attacker;
        using (var catalog = new CatalogDbContext(fixture.Database.CatalogPath))
        using (var action = fixture.Live.Economy.Begin())
        {
            var victim = action
                .Set<SavedCapsuleerHauler>()
                .OrderBy(row => row.PilotId)
                .First(row => !gang.Members.Any(member => member.PilotId == row.PilotId));
            victimId = victim.PilotId;
            victimShip = action.Pilots.Find(victimId)!.ActiveShipId;
            action.Remove(action.Set<SavedCapsuleerSuspension>().Find(victimId)!);
            var anchor = SystemObjects.Geometry(catalog, Away).Single(body => body.Id == 50009992).Position;
            var attackerRow = action.Pilots.Find(attackerId)!;
            SqliteWorld.SetPosition(action, catalog, attackerRow.ActiveShipId, anchor, Away, fixture.Clock.Now);
            SqliteWorld.SetPosition(action, catalog, victimShip, anchor + new SpacePosition(1_000, 0, 0), Away, fixture.Clock.Now);
            attacker = ships.FindPilot(action, attackerRow.AccountId, attackerId)!;
            GateCloakPersistence.Start(action, attacker.ShipId, fixture.Clock.Now);
            action.Commit();
        }
        fixture.Scheduler.PopulationPrepared(Away);
        fixture.Live.HaulerCheckpoints[victimId] = new(
            victimId,
            new(HaulerActivity.Waiting, 0, 0, victimShip, AwayStation, 0, new NavigationState().Capture())
        );
        var original = fixture.Live.HaulerCheckpoints[attackerId];
        fixture.Live.HaulerCheckpoints[attackerId] = original with
        {
            Work = original.Work with { Navigation = new NavigationState().Capture(), Activity = HaulerActivity.Flying, ArrivalUntil = 0 },
        };
        var presence = fixture.Host.GetRequiredService<IPilotCombatPresence>();
        var native = fixture.Host.GetRequiredService<ICapsuleerScene>();
        native.Apply(new(new(0, 0, null, false), [], []) { Revision = long.MaxValue });
        Assert.Equal(0, native.MaterializedPilots);
        Assert.NotNull(presence.FindOnline(Away, victimShip));
        Assert.Contains(presence.Observe(Away, attacker.ShipId, attacker.Position!, 0), contact => contact.ShipId == victimShip);
        var defense = fixture.Host.GetRequiredService<CapsuleerDefense>();
        var health = fixture.Host.GetRequiredService<IPilotHealth>();
        var before = health.Read(victimId, fixture.Clock.Now).Remaining;
        var modules = defense
            .Profile(attackerId)
            .Modules.Where(module => module.Effect is DogmaEffect.LaserFired or DogmaEffect.ProjectileFired)
            .Select(module => module.Item.Id)
            .ToArray();
        long Charges() =>
            fixture.Live.Economy.Read(action =>
                action.Set<OwnedItem>().Where(item => Enumerable.Contains(modules, item.LocationId)).Sum(item => (long)item.Quantity)
            );
        long charges = Charges();
        NavigationState navigation = new();
        CapsuleerDefenseState? state = null;
        void Fire(int turn)
        {
            fixture.Clock.Seconds++;
            var target = Assert.IsType<CapsuleerAttacker>(
                defense.PatrolTarget(attacker, victimShip, attacker.Position!, fixture.Clock.Now)
            );
            var result = defense.Advance(
                attacker,
                navigation,
                state,
                fixture.Clock.Now,
                turn,
                [],
                proactive: target,
                pvpRole: PvpRole.Tackle
            );
            attacker = result.Pilot;
            state = result.State;
        }
        var space = fixture.Host.GetRequiredService<SharedSpace>();
        Assert.True(space.IsGateCloaked(attacker.ShipId));
        Fire(0);
        Assert.NotEmpty(state!.Locks);
        Assert.False(space.IsGateCloaked(attacker.ShipId));
        for (int turn = 1; turn < 8; turn++)
        {
            Fire(turn);
        }
        using (var metrics = SessionPerformance.Begin("unobserved paid gang combat", _ => { }, force: true)!)
        {
            for (int turn = 8; turn < 16; turn++)
            {
                Fire(turn);
            }
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        var after = health.Read(victimId, fixture.Clock.Now).Remaining;
        Assert.True(after.Shield + after.Armor + after.Structure < before.Shield + before.Armor + before.Structure);
        Assert.True(Charges() < charges);
        Assert.Contains(
            fixture.Host.GetRequiredService<Eden.Gameplay.Propulsion.IPilotTackle>().Incoming(victimShip),
            effect => effect.SourceShipId == attacker.ShipId
        );
        Assert.Equal(0, native.MaterializedPilots);
        var saved = fixture.Live.HaulerCheckpoints[victimId];
        fixture.Live.HaulerCheckpoints[victimId] = saved with { Work = saved.Work with { Activity = HaulerActivity.Jumping } };
        Assert.Null(presence.FindOnline(Away, victimShip));
        Assert.True(presence.IsAreaProtected(Away, victimShip));
        Assert.DoesNotContain(presence.Observe(Away, attacker.ShipId, attacker.Position!, 0), contact => contact.ShipId == victimShip);
    }

    [Fact]
    public async Task RealLeaderLossElectsASurvivorAndRetainsTheGangOnRestart()
    {
        using var fixture = new Fixture();
        var gang = fixture.Form();
        HaulerObservation leader = fixture.Scheduler.Hauler(gang.LeaderId)!;
        for (int turn = 0; turn < 100 && leader.Pilot.Position is null; turn++)
        {
            fixture.Tick();
            leader = fixture.Scheduler.Hauler(gang.LeaderId)!;
        }
        Assert.NotNull(leader.Pilot.Position);
        using (var catalog = new CatalogDbContext(fixture.Database.CatalogPath))
        using (var action = fixture.Live.Economy.Begin())
        {
            var victim = action.Pilots.Find(gang.LeaderId)!;
            var position = victim.ActiveShip.Position!;
            var attacker = action.Pilots.Find(Human)!;
            ShipLossPersistence.Apply(
                action,
                catalog,
                victim,
                null,
                victim.ActiveShipId,
                leader.Pilot.SystemId,
                position,
                fixture.Clock.Now,
                new DropNothing(),
                PilotInteractionHistoryStore.Player(action, attacker, attacker.ActiveShipId)
            );
            action.Commit();
        }
        for (int turn = 0; turn < 20; turn++)
        {
            fixture.Tick();
            if (
                fixture.Live.HaulerCheckpoints[gang.Id].Work.Gang!.Members.Single(member => member.PilotId == gang.LeaderId).Status
                == RoamingGangMemberStatus.Lost
            )
            {
                break;
            }
        }
        var updated = fixture.Live.HaulerCheckpoints[gang.Id].Work.Gang!;
        Assert.NotEqual(gang.LeaderId, updated.LeaderId);
        Assert.Equal(RoamingGangMemberStatus.Lost, updated.Members.Single(member => member.PilotId == gang.LeaderId).Status);
        Assert.False(fixture.Live.Economy.ActiveShip(gang.LeaderId, leader.Pilot.ShipId));
        Assert.Equal(1, fixture.Live.Economy.Read(action => action.Set<ShipLoss>().Count(loss => loss.ShipId == leader.Pilot.ShipId)));
        await fixture.Live.FlushAsync();
        fixture.Restart();
        _ = fixture.Scheduler.Jobs();
        var restored = fixture.Live.HaulerCheckpoints[gang.Id].Work.Gang!;
        Assert.Equal(updated.LeaderId, restored.LeaderId);
        Assert.Equal(updated.Members, restored.Members);
        Assert.False(fixture.Live.Economy.ActiveShip(gang.LeaderId, leader.Pilot.ShipId));
    }

    private sealed class DropNothing : IShipLootRoll
    {
        public bool Survives() => false;
    }

    [Fact]
    public void GangPausesWhenTheLastHumanLeavesWithoutConsumingItsSortie()
    {
        using var fixture = new Fixture();
        var gang = fixture.Form();
        fixture.PauseHuman();
        fixture.Tick();
        var before = fixture.Live.CapsuleerJobs.ToDictionary(pair => pair.Key, pair => pair.Value);
        long elapsed = fixture.Host.GetRequiredService<IHumanPresence>().Read().ElapsedTicks;
        for (int turn = 0; turn < 30; turn++)
        {
            fixture.Tick();
        }
        Assert.Equal(elapsed, fixture.Host.GetRequiredService<IHumanPresence>().Read().ElapsedTicks);
        Assert.All(before, pair => Assert.Equal(pair.Value, fixture.Live.CapsuleerJobs[pair.Key]));
        Assert.All(gang.Members, member => Assert.Equal(gang.ReturnAt, fixture.Live.HaulerCheckpoints[member.PilotId].Work.Gang!.ReturnAt));
    }

    internal sealed class Fixture : IDisposable
    {
        private readonly CapsuleerHaulerTests.Fixture _world;
        private IDisposable? _presence;
        internal WorldDatabase Database => _world.Database;
        internal TestClock Clock => _world.Clock;
        internal ServiceProvider Host { get; private set; } = null!;
        internal LiveWorld Live => Host.GetRequiredService<LiveWorld>();
        internal CapsuleerScheduler Scheduler => Host.GetRequiredService<CapsuleerScheduler>();

        // These world seeds select one of each fitted hull in the first four home slots.
        internal const int FrigateSeed = 5401985;
        internal const int DestroyerSeed = 558797;
        internal const int CruiserSeed = 14909981;
        internal const int HeavySeed = 1913549;
        internal const int CatalogSeed = 3437;

        internal Fixture(
            bool regional = false,
            bool splitRegions = false,
            bool supportCatalog = false,
            int? targetLimit = null,
            bool thermalCatalog = false,
            int gangSize = 4,
            int? patrolSeed = null,
            int? soloHull = null,
            TrafficProfile[]? snapshot = null,
            bool unattended = false,
            Action<string>? additionalCatalogData = null,
            int remoteMembers = 0,
            bool logisticsCatalog = false,
            bool lowsecHome = false,
            CapsuleerRegionalPolicy? regionalRoutine = null,
            CapsuleerCombatRoutinePolicy? combatRoutine = null,
            int roamPercent = 100
        )
        {
            _world = new(legacyFounders: false, isolateRoute: true, additionalCatalogData: additionalCatalogData);
            PassiveCatalogFixture.LoadFrigateHulls(Database.CatalogPath);
            PassiveCatalogFixture.Load(Database.CatalogPath);
            PassiveCatalogFixture.LoadTackleTiers(Database.CatalogPath);
            if (logisticsCatalog)
            {
                PassiveCatalogFixture.LoadRemoteRepairs(Database.CatalogPath);
            }
            if (patrolSeed is { } seed)
            {
                PassiveCatalogFixture.LoadTechTwoHulls(Database.CatalogPath);
                PassiveCatalogFixture.LoadProjectileTiers(Database.CatalogPath, new HashSet<int> { 484, 185, 489, 193, 490 });
                PassiveCatalogFixture.LoadWeaponTiers(Database.CatalogPath, new HashSet<int> { 10678, 562, 222, 566, 230, 571, 238 });
                PassiveCatalogFixture.LoadMissileTiers(Database.CatalogPath, new HashSet<int> { 499, 210, 501, 209, 13320, 203 });
                PassiveCatalogFixture.LoadEnergyTiers(
                    Database.CatalogPath,
                    new HashSet<int> { 450, 246, 456, 254, 460, 262, 3303, 3306, 3309 }
                );
                PassiveCatalogFixture.LoadSmallHulls(Database.CatalogPath);
                PassiveCatalogFixture.LoadCombatHulls(
                    Database.CatalogPath,
                    new HashSet<int>
                    {
                        CapsuleerPatrolFit.Caracal,
                        CapsuleerPatrolFit.Stabber,
                        CapsuleerPatrolFit.Moa,
                        CapsuleerPatrolFit.Thorax,
                        CapsuleerPatrolFit.Drake,
                        CapsuleerPatrolFit.Hurricane,
                        CapsuleerPatrolFit.Raven,
                        CapsuleerPatrolFit.Megathron,
                        // Rapid light launcher, dual 150mm railgun and its medium charge.
                        1875,
                        567,
                        223,
                        // Medium and large weapons, racial battlecruisers and battleships.
                        3304,
                        3305,
                        3307,
                        3324,
                        3326,
                        3336,
                        3338,
                        33096,
                        33098,
                    }
                );
                PassiveCatalogFixture.LoadActiveTiers(Database.CatalogPath, new HashSet<int> { 12056, 3528, 10836, 12066, 3538, 10838 });
                using var setup = new WorldDbContext(Database.Path);
                setup.Database.ExecuteSql($"UPDATE WorldCapsuleerProvisioning SET WorldSeed={seed}");
                using var catalog = new CatalogDbContext(Database.CatalogPath);
                var combat = CapsuleerPatrolFit.Starter(catalog)!;
                var imported = Enumerable
                    .Range(1, 32)
                    .Select(index =>
                        TrafficSnapshotTests.Profile(900000100 + index, $"Snapshot Pilot {index}") with
                        {
                            KillId = index,
                            HullTypeId = combat.HullTypeId,
                            Equipment = combat.Equipment,
                        }
                    )
                    .ToArray();
                TrafficSnapshotTests.Install(Database, imported);
            }
            if (supportCatalog)
            {
                PassiveCatalogFixture.LoadPlayerEwar(Database.CatalogPath);
            }
            if (thermalCatalog)
            {
                // Only Thermodynamics and its prerequisites are missing from this combat fixture.
                const int scienceSkill = 3402;
                PassiveCatalogFixture.LoadOverload(
                    Database.CatalogPath,
                    new HashSet<int>
                    {
                        Eden.Gameplay.Thermal.OverloadRules.ThermodynamicsSkill,
                        (int)FittingSkill.PowerGridManagement,
                        (int)FittingSkill.CapacitorManagement,
                        scienceSkill,
                    }
                );
            }
            using (var catalog = new CatalogDbContext(Database.CatalogPath, writable: true))
            {
                if (targetLimit is { } limit)
                {
                    int targetAttribute = (int)DogmaAttributeId.MaxLockedTargets;
                    catalog.Database.ExecuteSql(
                        $"UPDATE TypeAttribute SET Value={limit} WHERE ItemTypeId=603 AND AttributeId={targetAttribute}"
                    );
                }
                if (regional)
                {
                    const int rivalConstellation = 20009999;
                    int region = catalog.RequireSystem(Home).RegionId;
                    catalog.Database.ExecuteSql(
                        $"INSERT INTO Constellation VALUES ({rivalConstellation},'Rival test constellation',{region})"
                    );
                    catalog.Database.ExecuteSql($"UPDATE SolarSystem SET ConstellationId={rivalConstellation} WHERE Id={Away}");
                    if (splitRegions)
                    {
                        int remoteRegion = region + 1000;
                        catalog.Database.ExecuteSql($"INSERT INTO Region VALUES ({remoteRegion},'Remote test region')");
                        catalog.Database.ExecuteSql($"UPDATE Constellation SET RegionId={remoteRegion} WHERE Id={rivalConstellation}");
                    }
                }
                foreach (int system in new[] { Home, Away })
                {
                    TestCatalog.SetSystemSecurity(catalog, system, system == Home && lowsecHome ? 0.2 : -0.2);
                }
            }
            if (snapshot is not null)
            {
                TrafficSnapshotTests.Install(Database, snapshot);
            }
            var store = new WorldConfigurationStore(Database, _world.Clock);
            var saved = store.Read();
            var settings = saved.Active.Draft.Settings;
            settings = settings with
            {
                Capsuleers = settings.Capsuleers with
                {
                    TrafficMultiplier = 10,
                    RoamingGangSize = gangSize,
                    RegionalRoutine = regionalRoutine ?? CapsuleerRegionalPolicy.Default,
                    CombatRoutine = combatRoutine ?? CapsuleerCombatRoutinePolicy.Default,
                    RoamingGangs = soloHull is null,
                    NullsecExpeditions = soloHull is null,
                    GateVisitors = 0,
                    Miners = false,
                    GeneratedCombatPercent = 100,
                    InterdictorPercent = 0,
                    RoamPercent = roamPercent,
                    GateCamps = false,
                    BeltRatting = false,
                    AnomalyRatting = false,
                },
            };
            store.Save(saved.Generation, saved.Active.Draft with { Settings = settings }, "gang fixture");
            WorldInitialization.Initialize(Database, _world.Clock);
            using (var provisioner = new CapsuleerProvisioner(Database, _world.Clock))
            {
                if (patrolSeed.HasValue)
                {
                    Host = ServerServices.Build(Database, _world.Clock, liveWorld: true);
                    var synchronization = Host.GetRequiredService<IWorldSynchronization>();
                    CapsuleerProvisioningTurn? turn = null;
                    for (int batch = 0; batch < 32 && turn?.HasMoreWork != false; batch++)
                    {
                        turn = provisioner.PrepareBackgroundSystem(Home, synchronization, () => true, CancellationToken.None);
                        Assert.NotNull(turn);
                    }
                    Assert.False(turn!.HasMoreWork);
                    if (regional)
                    {
                        using (var action = Live.Economy.Begin())
                        {
                            action.Set<SavedCapsuleerProvisioning>().Single().WorldSeed = 2;
                            action.Commit();
                        }
                        provisioner.EnsureSystem(Away);
                    }
                }
                else
                {
                    provisioner.EnsureSystem(Home);
                    if (regional)
                    {
                        // Both one-gate branches need a nonempty cast for this conflict scenario.
                        using var setup = new WorldDbContext(Database.Path);
                        setup.Database.ExecuteSqlRaw("UPDATE WorldCapsuleerProvisioning SET WorldSeed=2");
                        provisioner.EnsureSystem(Away);
                    }
                    Host = ServerServices.Build(Database, _world.Clock, liveWorld: true);
                }
            }
            using (var action = Live.Economy.Begin())
            {
                var roster = action
                    .Set<SavedCapsuleerHauler>()
                    .AsEnumerable()
                    .OrderBy(row => action.Set<SavedCapsuleerAgent>().Find(row.PilotId)!.CommunitySystemId != Home)
                    .ThenBy(row => row.PilotId)
                    .ToArray();
                Assert.True(roster.Length >= 4);
                int corporation = action.Pilots.Find(roster[0].PilotId)!.CorporationId;
                foreach (var (row, index) in roster.Take(4).Select((row, index) => (row, index)))
                {
                    var pilot = action.Pilots.Find(row.PilotId)!;
                    pilot.CorporationId = corporation;
                    var ship = action.Ships.Find(pilot.ActiveShipId)!;
                    if (action.Positions.Find(ship.Id) is { } position)
                    {
                        action.Remove(position);
                    }
                    bool remote = index >= 4 - remoteMembers;
                    ship.StationId = remote ? AwayStation : HomeStation;
                    row.SourceStationId = ship.StationId;
                    row.DestinationStationId = remote ? HomeStation : AwayStation;
                    row.RouteSystems = remote ? [Away, Home] : [Home, Away];
                    row.Progress = null;
                }
                foreach (
                    var row in roster.Where(
                        (row, index) => index >= 4 || soloHull is { } hull && action.Ships.Find(row.FounderShipId)!.TypeId != hull
                    )
                )
                {
                    action.Add(new SavedCapsuleerSuspension { PilotId = row.PilotId });
                }
                action.Commit();
            }
            if (unattended)
            {
                Host.GetRequiredService<CapsuleerActivitySource>().StartUnattended();
                Scheduler.PopulationPrepared(Home);
            }
            else
            {
                SelectHome();
            }
        }

        internal void Tick()
        {
            _world.Clock.Seconds++;
            Host.GetRequiredService<CapsuleerMaintenance>().Tick();
        }

        internal RoamingGang Form()
        {
            for (int turn = 0; turn < 120; turn++)
            {
                Tick();
                var gang = Live.HaulerCheckpoints.Values.Select(value => value.Work.Gang).FirstOrDefault(value => value is not null);
                if (gang is not null)
                {
                    return gang;
                }
            }
            throw new InvalidOperationException("The fixture could not form its gang.");
        }

        private void SelectHome()
        {
            _presence = Host.GetRequiredService<IHumanPresence>().Select(Human, Home);
            Scheduler.PopulationPrepared(Home);
        }

        internal void Restart(bool unattended = false)
        {
            _presence?.Dispose();
            Host.Dispose();
            Host = ServerServices.Build(Database, _world.Clock, liveWorld: true);
            if (unattended)
            {
                Host.GetRequiredService<CapsuleerActivitySource>().StartUnattended();
                Scheduler.PopulationPrepared(Home);
            }
            else
            {
                SelectHome();
            }
        }

        internal void PauseHuman()
        {
            _presence?.Dispose();
            _presence = null;
        }

        public void Dispose()
        {
            _presence?.Dispose();
            Host.Dispose();
            _world.Dispose();
        }
    }
}
