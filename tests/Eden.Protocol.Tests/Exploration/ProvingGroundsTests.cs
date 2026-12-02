using Eden.Data.World.Characters;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Redemption;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Exploration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class ProvingGroundsTests
{
    internal const long FirstAccount = 1000001;
    internal const long SecondAccount = 1000002;
    internal const int Filament = 63715;
    private const int MatchType = 105;
    private const int RotationSchedule = 10000;
    private static readonly SpacePosition s_secondOrigin = new(2_000_010_000, 0, 0);

    [Fact]
    public void InstalledCalendarReusesEveryNonQaCcpFormat()
    {
        if (Environment.GetEnvironmentVariable("EDEN_TEST_PROVING_CATALOG") is not { Length: > 0 } path)
        {
            return;
        }
        using CatalogDbContext catalog = new(path);
        long now = ProvingRules.Opening(new(2028, 7, 3));
        var events = ProvingCatalog.Events(catalog, now);
        var archived = events.Where(e => e.ScheduleId < RotationSchedule && !e.Qa).ToArray();
        var recurring = events.Where(e => e.ScheduleId >= RotationSchedule).ToArray();
        Assert.Equal(83, archived.Length);
        Assert.Equal(81, archived.Select(e => e.Format.Id).Distinct().Count());
        var completeCycle = recurring.Take(81).ToArray();
        Assert.Equal(archived.Select(e => e.Format.Id).Distinct().Order(), completeCycle.Select(e => e.Format.Id).Distinct().Order());
        Assert.All(
            completeCycle,
            e =>
            {
                Assert.Equal(ProvingRules.FilamentGroup, catalog.RequireItem(e.Format.FilamentType).GroupId);
                Assert.NotNull(catalog.Read(CatalogData.Client.Typelist, e.Format.HullList));
                Assert.True(e.IsOpen(e.OpensAt));
                Assert.False(e.IsOpen(e.ClosesAt));
            }
        );
    }

    [Fact]
    public async Task NativeQueuePaysOnMatchAndWinnerReturnsWithCheckpointedStandings()
    {
        using Fixture f = new();
        Prepare(f);
        var handler = f.Db.Services.GetRequiredService<ProvingGroundsHandler>();
        var proving = f.Db.Services.GetRequiredService<IProvingGrounds>();
        long firstItem = f.Grant(Filament, 2, cargo: true);
        long secondItem = GrantSecond(f);
        int origin = f.Db.Store.FindPilot(FirstAccount)!.SystemId;
        long deadline;
        long arenaId;
        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        using (var first = Context(f, FirstAccount))
        using (var second = Context(f, SecondAccount))
        {
            using var scope = f.Db.Services.CreateScope();
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            var active = Assert.IsType<PilotCallResult.Success>(Call(first, "GetActiveEvents"));
            var events = Assert.IsType<Dictionary<string, object?>>(active.Reply.ToBlue());
            var scheduled = Assert.IsType<ProvingEventReply>(Assert.Single(events).Value);
            Assert.Equal((MatchType, RotationSchedule), (scheduled.Event.Format.Id, scheduled.Event.ScheduleId));
            var date = Assert.IsType<BlueConstructor>(
                Assert.IsType<PilotCallResult.Success>(Call(first, "GetNextEventDate")).Reply.ToBlue()
            );
            Assert.Equal("datetime.date", date.Name);

            Joined(Call(first, "JoinPVPQueue", firstItem, (long)Filament));
            proving.Advance();
            Assert.False(handler.Adopt(first));
            Assert.Equal(2, Quantity(firstItem));
            Assert.Same(PilotCallResult.None, Call(first, "LeavePVPQueue", firstItem, (long)Filament));
            Joined(Call(second, "JoinPVPQueue", secondItem, (long)Filament));
            proving.Advance();
            Assert.Equal(2, Quantity(firstItem));
            Assert.Equal(2, Quantity(secondItem));

            Joined(Call(first, "JoinPVPQueue", firstItem, (long)Filament));
            proving.Advance();
            Assert.True(handler.Adopt(first));
            Assert.True(handler.Adopt(second));
            Assert.Equal(ProvingRules.FirstSystem, first.Pilot.SystemId);
            Assert.Equal(first.Pilot.SystemId, second.Pilot.SystemId);
            Assert.Equal(1, Quantity(firstItem));
            Assert.Equal(1, Quantity(secondItem));
            Assert.Contains(first.NotificationsBeforeFlight, notice => notice is ProvingMatchFound);
            var arena = proving.Read(first.Pilot.SystemId, first.Pilot.PilotId)!;
            arenaId = arena.Id;
            deadline = arena.Deadline;
            Assert.Equal(f.Clock.Now + ProvingRules.MatchDuration, deadline);
            Assert.IsType<PilotCallResult.NamedFailure>(Call(first, "AbyssalPVPEndGateActivation", ProvingRules.Gate(arenaId)));
            await live.FlushAsync();

            int Quantity(long id) => live.Economy.Inspect(world => world.Set<OwnedItem>().Find(id)!.Quantity);
            PilotCallResult Call(PilotCallContext context, string method, params object?[] args) =>
                router.Call(context, "pvpFilamentMgr", method, args, _ => { });
        }
        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        using (var winner = Context(f, FirstAccount))
        {
            Assert.Equal(deadline, proving.Read(winner.Pilot.SystemId, winner.Pilot.PilotId)!.Deadline);
            // Advance resolves actual resident ship loss, regardless of which configured combat service applied it.
            var loser = f.Db.Store.FindPilot(SecondAccount)!;
            f.Db.Store.SetPosition(loser.ShipId, new(80_000, 0, 0), loser.SystemId);
            proving.Advance();
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(ProvingRules.BoundaryGrace));
            proving.Advance();
            Assert.True(proving.Read(winner.Pilot.SystemId, winner.Pilot.PilotId)!.Resolved);
            Assert.True(Assert.Single(proving.Objects(winner.Pilot.SystemId), body => body.Id == ProvingRules.Gate(arenaId)).Abyssal!.Open);
            var standings = proving.Standings(MatchType, RotationSchedule);
            Assert.Collection(standings, first => Assert.Equal(1, first.Wins), second => Assert.Equal(1, second.Losses));
            Assert.Contains(
                live.Economy.Inspect(world =>
                    world
                        .Filter<OwnedItem>(item => item.OwnerId == winner.Pilot.PilotId && item.TypeId == ProvingRules.SurveyDatabase)
                        .ToArray()
                ),
                item => item.Quantity == 10
            );

            long ship = winner.Pilot.ShipId;
            f.Db.Store.SetPosition(ship, new(7_500, 0, 0), winner.Pilot.SystemId);
            var savedWinner = f.Db.Store.FindPilot(FirstAccount)!;
            winner.Flight.RelocateAbyssal(savedWinner, proving.Objects(savedWinner.SystemId));
            Assert.Same(
                PilotCallResult.None,
                handler.Call(winner, "pvpFilamentMgr", "AbyssalPVPEndGateActivation", [ProvingRules.Gate(arenaId)])
            );
            Assert.Equal(origin, winner.Pilot.SystemId);
            Assert.Contains(winner.Notifications, notice => notice is ProvingFinished);
            proving.Advance();
            Assert.Empty(proving.Objects(ProvingRules.FirstSystem));
            f.Clock.UtcNow = new(2026, 12, 4, 11, 0, 0, TimeSpan.Zero);
            proving.Advance();
            proving.Advance();
            var redemption = f.Db.Services.GetRequiredService<IAccountRedemption>();
            Assert.Equal(5, Assert.Single(redemption.Read(FirstAccount), prize => prize.Label == "Proving Grounds").Quantity);
            Assert.DoesNotContain(redemption.Read(SecondAccount), prize => prize.Label == "Proving Grounds");
            await live.FlushAsync();
        }
        using WorldDbContext disk = new(f.Db.Path);
        var match = disk.Set<SavedProvingMatch>().Find(arenaId)!;
        Assert.Equal(RotationSchedule, match.ScheduleId);
        Assert.False(match.Active);
        Assert.NotNull(match.Winner);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExactDeadlineUsesTheLastPreCutoffHullLoss(bool killBeforeExpiry)
    {
        using Fixture f = new();
        Prepare(f);
        long item = f.Grant(Filament, 2, cargo: true);
        long rivalItem = GrantSecond(f);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        using var first = Context(f, FirstAccount);
        using var second = Context(f, SecondAccount);
        var handler = f.Db.Services.GetRequiredService<ProvingGroundsHandler>();
        var proving = f.Db.Services.GetRequiredService<IProvingGrounds>();
        proving.Join(first.Pilot.PilotId, first.Pilot.ShipId, item, Filament);
        proving.Join(second.Pilot.PilotId, second.Pilot.ShipId, rivalItem, Filament);
        proving.Advance();
        Assert.True(handler.Adopt(first));
        Assert.True(handler.Adopt(second));
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(ProvingRules.MatchDuration - 1));
        proving.Advance();
        Assert.NotEmpty(proving.Objects(first.Pilot.SystemId));
        if (killBeforeExpiry)
        {
            using CatalogDbContext catalog = new(f.CatalogPath);
            using var action = live.Economy.Begin(new(pilots: [second.Pilot.PilotId], systems: [second.Pilot.SystemId]));
            var victim = action.Pilots.Find(second.Pilot.PilotId)!;
            var losses = f.Db.Services.GetRequiredService<PilotLossSettlement>();
            losses.Apply(
                action,
                catalog,
                victim,
                victim.ActiveShipId,
                second.Pilot.SystemId,
                victim.ActiveShip.Position!,
                f.Clock.Now,
                null
            );
            action.Commit();
        }
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.Empty(proving.Objects(first.Pilot.SystemId));
        proving.Advance();
        proving.Advance();

        if (killBeforeExpiry)
        {
            var standings = proving.Standings(MatchType, RotationSchedule);
            Assert.Collection(standings, winner => Assert.Equal(1, winner.Wins), loser => Assert.Equal(1, loser.Losses));
            Assert.Equal(first.Pilot.ShipId, f.Db.Store.FindPilot(FirstAccount)!.ShipId);
            Assert.True(
                Assert.Single(proving.Objects(first.Pilot.SystemId), body => body.TypeId == ProvingRules.ExitGateType).Abyssal!.Open
            );
            await live.FlushAsync();
            return;
        }
        foreach (var account in new[] { FirstAccount, SecondAccount })
        {
            var docked = f.Db.Store.FindPilot(account)!;
            Assert.Null(docked.Position);
            Assert.False(AbyssalRules.IsSystem(docked.SystemId));
            var standing = Assert.Single(proving.Standings(MatchType, RotationSchedule), row => row.PilotId == docked.PilotId);
            Assert.Equal((0, 0, 1), (standing.Wins, standing.Losses, standing.Draws));
        }
        await live.FlushAsync();
    }

    private static void Joined(PilotCallResult result) =>
        Assert.True(
            result is PilotCallResult.Success,
            result is PilotCallResult.NamedFailure { Values: ProvingErrors values } ? values.Error.Error.ToString() : result.ToString()
        );

    internal static void Prepare(Fixture f)
    {
        f.Clock.UtcNow = new(2026, 12, 2, 15, 0, 0, TimeSpan.Zero);
        AbyssalTests.Prepare(f);
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemGroup VALUES (4050,'Proving Filament',5),(366,'Warp Gate',2);
                INSERT OR REPLACE INTO ItemType VALUES (63715,'1v1 Cruiser Proving Filament',4050,0,1,0);
                INSERT OR REPLACE INTO ItemType VALUES (49563,'Proving Conduit (Triglavian)',366,0,5000,0);
                INSERT INTO SolarSystem VALUES (32000161,'AD161',20000020);
                INSERT INTO SourceRecord VALUES
                ('client/types','63715','{{"typeID":63715,"groupID":4050,"published":0,"volume":0.1,"radius":1}}'),
                ('client/systems','32000161','{{"securityStatus":-0.99,"wormholeClassID":23}}'),
                ('client/pvpfilamenteventdates','145','{{"QA":0,"startDate":"2022-06-04","endDate":"2022-06-05",
                "region":"ccp","matchTypeID":105}}'),
                ('client/pvpfilamentmatchtypes','105','{{"filamentTypeID":63715,"fleetSize":1,"numberOfFleets":2,"shipRestrictions":323,
                "moduleAndImplantMetaLevelRestrictions":4,"numberOfLimitedModules":1,"minimumQueueSizeMultiplier":2,
                "provingGroundLootTableID":10479,"eventNameID":606783,"eventDescriptionID":606784,
                "rewards":[{{"typeID":48121,"amount":5}}]}}'),
                ('client/typelist','323','{{"includedTypeIDs":[621,622,623,624,626,627,629,2006]}}');
                """
            );
        }
        var first = f.Db.Store.FindPilot(FirstAccount)!;
        var second = f.Db.Store.FindPilot(SecondAccount)!;
        using (WorldDbContext db = new(f.Db.Path))
        {
            db.Ships.Find(second.ShipId)!.TypeId = 621;
            db.Pilots.Find(first.PilotId)!.SafetyLevel = ShipSafetyLevel.Partial;
            db.Pilots.Find(second.PilotId)!.SafetyLevel = ShipSafetyLevel.Partial;
            db.SaveChanges();
        }
        f.Db.Store.SetPosition(second.ShipId, s_secondOrigin, first.SystemId);
    }

    internal static long GrantSecond(Fixture f)
    {
        var pilot = f.Db.Store.FindPilot(SecondAccount)!;
        using WorldDbContext world = new(f.Db.Path);
        var item = world
            .Add(
                new OwnedItem
                {
                    OwnerId = pilot.PilotId,
                    TypeId = Filament,
                    LocationId = pilot.ShipId,
                    FlagId = (int)InventoryFlag.Cargo,
                    Quantity = 2,
                }
            )
            .Entity;
        world.SaveChanges();
        return item.Id;
    }

    internal static PilotCallContext Context(Fixture f, long account)
    {
        var pilot = f.Db.Store.FindPilot(account)!;
        var shared = f.Db.Services.GetRequiredService<SharedSpace>();
        var systems = f.Db.Services.GetRequiredService<ISystemObjects>();
        PilotCallContext context = new(
            account,
            pilot.Account,
            [pilot],
            selected => new FlightSession(f.Db.Store, selected, f.Clock, shared, systems.Load(selected.SystemId)),
            account,
            SignedSettings.Empty
        );
        context.Select(pilot);
        context.Flight.Snapshot();
        return context;
    }
}
