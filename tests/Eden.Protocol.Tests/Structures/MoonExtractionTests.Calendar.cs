using Eden.Gameplay.Calendar;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Structures;
using Eden.Protocol.Calendar;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Docking;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Structures;

public sealed partial class MoonExtractionTests
{
    [Fact]
    public async Task NativeMoonExtractionSchedulesAndCancelsALinkedCorporationCalendarEventAcrossReopen()
    {
        const long account = 1000002;
        const long seconds = MoonMiningRules.MinimumExtractionSeconds;
        using StructureTests.Fixture f = new(liveWorld: true);
        var refinery = OnlineCalendarRefinery(f);

        long readyAt = f.Clock.Now + seconds * TimeSpan.TicksPerSecond;
        var month = DateTime.FromFileTimeUtc(readyAt);
        object?[] start = [refinery.Id, seconds, true];
        long eventId;
        using (var scope = f.Db.Services.CreateScope())
        {
            IServiceProvider services = scope.ServiceProvider;
            using (var outsider = MoonExtractionCalendarPilot(services, account))
            {
                Assert.IsType<PilotCallResult.Failure>(MoonExtractionCall(services, outsider, "StartNewExtraction", start));
            }
            var calendar = f.Db.Services.GetRequiredService<ICorporationCalendar>();
            Assert.Empty(calendar.Month(f.PilotId, month.Month, month.Year));
            Assert.Null(f.Db.Services.GetRequiredService<IMoonExtractions>().Current(f.PilotId, refinery.Id));

            var member = f.Db.Store.FindPilot(account)!;
            var membership = f.Db.Services.GetRequiredService<ICorporationMembership>();
            var invitation = membership.Invite(f.PilotId, member.PilotId);
            membership.Update(
                member.PilotId,
                new(invitation.Id, member.PilotId, f.CorporationId, "", CorporationApplicationStatus.Joined, "", invitation.AppliedAt)
            );
            f.Db.Services.GetRequiredService<ICorporationRoles>()
                .UpdateMembers(
                    f.PilotId,
                    [new(member.PilotId, null, null, null, new((long)CorporationRole.StationManager, 0, 0, 0, 0, 0, 0, 0), null, 0)]
                );
            f.Db.Store.SetPosition(member.ShipId, StructureTests.Fixture.Point, refinery.SystemId);
            var docked = f.Db.Services.GetRequiredService<IStationDocking>().Dock(member.PilotId, member.ShipId, refinery.Id);
            Assert.Equal(refinery.Id, docked.DockedLocationId);

            using var manager = MoonExtractionCalendarPilot(services, account);
            Assert.Equal(new object?[] { null, null }, ReadMoonExtractionWindow(services, manager));
            Assert.IsType<PilotCallResult.Failure>(
                MoonExtractionCall(services, manager, "CreateCorporationEvent", [readyAt, 60L, "Manual event", "", false], "calendarMgr")
            );
            Assert.IsType<PilotCallResult.Success>(MoonExtractionCall(services, manager, "StartNewExtraction", start));
            var window = ReadMoonExtractionWindow(services, manager);
            var extraction = BlueRead.Fields(Assert.IsType<BlueInstance>(window[0]).State);
            Assert.Equal(refinery.Id, Assert.IsType<long>(extraction["structureID"]));
            Assert.Equal(readyAt, Assert.IsType<long>(extraction["chunkAvailableTime"]));
            eventId = Assert.IsType<long>(window[1]);
            Assert.True(eventId > 0);
            Assert.IsType<PilotCallResult.Failure>(MoonExtractionCall(services, manager, "StartNewExtraction", start));
            Assert.Equal(eventId, Assert.IsType<long>(ReadMoonExtractionWindow(services, manager)[1]));
            var entry = Assert.Single(MoonExtractionCalendarMonth(services, manager, month).Events);
            Assert.Equal(eventId, entry.Id);
            Assert.Equal(f.CorporationId, entry.OwnerId);
            Assert.Equal(readyAt, entry.Time);
            Assert.False(entry.Deleted);
        }

        await f.Db.Services.GetRequiredService<LiveWorld>().FlushAsync();
        f.Db.Services.Dispose();
        using var reopened = ServerServices.Build(new WorldDatabase(f.Db.Path), f.Clock, liveWorld: true);
        using var reopenedScope = reopened.CreateScope();
        var restored = reopenedScope.ServiceProvider;
        using var client = MoonExtractionCalendarPilot(restored, account);
        var saved = ReadMoonExtractionWindow(restored, client);
        Assert.Equal(eventId, Assert.IsType<long>(saved[1]));
        var reopenedEntry = Assert.Single(MoonExtractionCalendarMonth(restored, client, month).Events);
        Assert.Equal(eventId, reopenedEntry.Id);
        Assert.Equal(readyAt, reopenedEntry.Time);
        Assert.False(reopenedEntry.Deleted);

        using var gm = MoonExtractionCalendarPilot(restored, account, PilotRole.GameMasterLow);
        Reschedule("mid", f.Clock.Now + seconds * TimeSpan.TicksPerSecond / 2);
        long expediteAt = f.Clock.Now + TimeSpan.TicksPerMinute;
        Reschedule("stop", expediteAt);
        var expeditedMonth = DateTime.FromFileTimeUtc(expediteAt);

        Assert.Same(PilotCallResult.None, MoonExtractionCall(restored, client, "CancelExtraction", []));
        Assert.Equal(new object?[] { null, null }, ReadMoonExtractionWindow(restored, client));
        var cancelled = Assert.Single(MoonExtractionCalendarMonth(restored, client, expeditedMonth).Events);
        Assert.Equal(eventId, cancelled.Id);
        Assert.True(cancelled.Deleted);
        Assert.IsType<PilotCallResult.Failure>(MoonExtractionCall(restored, client, "CancelExtraction", []));
        Assert.Equal(cancelled, Assert.Single(MoonExtractionCalendarMonth(restored, client, expeditedMonth).Events));

        Assert.IsType<PilotCallResult.Success>(MoonExtractionCall(restored, client, "StartNewExtraction", [refinery.Id, seconds, false]));
        var optedOut = ReadMoonExtractionWindow(restored, client);
        Assert.IsType<BlueInstance>(optedOut[0]);
        Assert.Equal(0L, Assert.IsType<long>(optedOut[1]));
        Assert.Equal(cancelled, Assert.Single(MoonExtractionCalendarMonth(restored, client, expeditedMonth).Events));
        Assert.DoesNotContain(MoonExtractionCalendarMonth(restored, client, month).Events, entry => !entry.Deleted);

        void Reschedule(string phase, long nextReadyAt)
        {
            Assert.Same(PilotCallResult.None, MoonExtractionCall(restored, gm, "SlashCmd", [$"/extraction advance {phase}"], "slash"));
            var nextWindow = ReadMoonExtractionWindow(restored, client);
            var extraction = BlueRead.Fields(Assert.IsType<BlueInstance>(nextWindow[0]).State);
            Assert.Equal(nextReadyAt, Assert.IsType<long>(extraction["chunkAvailableTime"]));
            Assert.Equal(eventId, Assert.IsType<long>(nextWindow[1]));
            var entry = Assert.Single(MoonExtractionCalendarMonth(restored, client, DateTime.FromFileTimeUtc(nextReadyAt)).Events);
            Assert.Equal(eventId, entry.Id);
            Assert.Equal(nextReadyAt, entry.Time);
            Assert.False(entry.Deleted);
        }
    }

    [Fact]
    public async Task Version250MoonExtractionsKeepTheirDeadlineAndHaveNoCalendarEventAfterUpgrade()
    {
        using StructureTests.Fixture f = new(liveWorld: true);
        var refinery = OnlineCalendarRefinery(f);
        var events = f.Db.Services.GetRequiredService<ICorporationCalendar>();
        var extractions = f.Db.Services.GetRequiredService<IMoonExtractions>();
        var legacy = extractions.Start(f.PilotId, refinery.Id, MoonMiningRules.MinimumExtractionSeconds);
        long priorId = events.Create(f.PilotId, new(legacy.ReadyAt, 60, "Separate operation", "", false));
        f.Db.Services.GetRequiredService<IStationDocking>().Dock(f.PilotId, f.ShipId, refinery.Id);
        await f.Db.Services.GetRequiredService<LiveWorld>().FlushAsync();
        f.Db.Services.Dispose();

        using (WorldDbContext saved = new(f.Db.Path))
        {
            saved.Database.ExecuteSqlRaw("ALTER TABLE WorldMoonExtraction DROP COLUMN CalendarEventId; PRAGMA user_version=250;");
        }
        WorldDatabase database = new(f.Db.Path);
        WorldInitialization.Initialize(database, f.Clock);
        using (WorldDbContext saved = new(database.Path))
        {
            Assert.Equal(WorldMigration.CurrentVersion, saved.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single());
        }
        using var reopened = ServerServices.Build(database, f.Clock, liveWorld: true);
        Assert.Equal(legacy, reopened.GetRequiredService<IMoonExtractions>().Current(f.PilotId, refinery.Id));
        using var scope = reopened.CreateScope();
        var restored = scope.ServiceProvider;
        using var context = MoonExtractionCalendarPilot(restored, 1000001);
        var window = ReadMoonExtractionWindow(restored, context);
        var extraction = BlueRead.Fields(Assert.IsType<BlueInstance>(window[0]).State);
        Assert.Equal(legacy.Id, Assert.IsType<long>(extraction["extractionID"]));
        Assert.Equal(legacy.ReadyAt, Assert.IsType<long>(extraction["chunkAvailableTime"]));
        Assert.Equal(0L, Assert.IsType<long>(window[1]));
        var activeEvent = Assert.Single(MoonExtractionCalendarMonth(restored, context, DateTime.FromFileTimeUtc(legacy.ReadyAt)).Events);
        Assert.Equal(priorId, activeEvent.Id);
        Assert.Equal("Separate operation", activeEvent.Title);
        Assert.False(activeEvent.Deleted);
    }

    private static StructureSnapshot OnlineCalendarRefinery(StructureTests.Fixture fixture)
    {
        SeedMoon(fixture);
        var refinery = fixture.Online(Athanor);
        long drill = fixture.Item(StandupMoonDrill);
        fixture.Structures.FitService(fixture.PilotId, refinery.Id, drill, StructureRules.FirstServiceSlot);
        fixture.Structures.DepositFuel(fixture.PilotId, refinery.Id, fixture.Item(FuelBlock, 1_000), 1_000);
        fixture.Structures.SetServiceOnline(fixture.PilotId, refinery.Id, drill, true);
        return refinery;
    }

    private static PilotCallContext MoonExtractionCalendarPilot(IServiceProvider services, long account, PilotRole roles = PilotRole.Player)
    {
        var pilot = services.GetRequiredService<SqliteWorld>().FindPilot(account)!;
        var factory = services.GetRequiredService<FlightSessionFactory>();
        PilotCallContext context = new(account, pilot.Account, [pilot], factory.Create, account, SignedSettings.Empty)
        {
            Roles = (long)roles,
        };
        context.Select(pilot);
        return context;
    }

    private static PilotCallResult MoonExtractionCall(
        IServiceProvider services,
        PilotCallContext context,
        string method,
        object?[] args,
        string service = "moonExtractions"
    ) =>
        services
            .GetRequiredService<PilotCallRouter>()
            .Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });

    private static object?[] ReadMoonExtractionWindow(IServiceProvider services, PilotCallContext context)
    {
        var response = MoonExtractionCall(services, context, "GetExtractionAndEventIDFromStructureID", []);
        var reply = Assert.IsType<PilotCallResult.Success>(response).Reply;
        return BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(reply)), 2);
    }

    private static CalendarMonthReply MoonExtractionCalendarMonth(IServiceProvider services, PilotCallContext context, DateTime date)
    {
        var result = MoonExtractionCall(services, context, "GetEventList", [(long)date.Month, (long)date.Year], "calendarProxy");
        return Assert.IsType<CalendarMonthReply>(Assert.IsType<PilotCallResult.Success>(result).Reply);
    }
}
