using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Exploration;
using Eden.Data.World.Flight;
using Eden.Data.World.Inventory;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Maps;
using Eden.Gameplay.Propulsion;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Catalog;
using Eden.World.Exploration;
using Eden.World.Flight;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Flight;

public sealed class TravelFilamentTests
{
    private const long OwnerAccount = 1000001;
    private const long PassengerAccount = 1000002;
    private const int Origin = 30000142;
    private const int NullSystem = 30000145;
    private const int Filament = 53977;
    private const int IceFilament = 90703;
    private const int CladisticFilament = 56070;
    private const int TriglavianSystem = 30001372;
    private const int ExtractionFilament = 56068;
    private const int ExordiumFilament = 95274;
    private const int Manifest = 30100032;
    private static readonly SpacePosition s_openSpace = new(300_000_000, 90_000_000, 50_000_000);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task FleetTraceConsumesOneSpoolsAndMovesLinkedFleetAtomically(bool disrupted, bool undockProtection)
    {
        using Fixture f = new();
        SeedCatalog(f);
        SetSafety(f, ShipSafetyLevel.Partial);
        long filament = f.Grant(Filament, 2, cargo: true);
        long tackle = disrupted ? f.Fit(3651) : 0;
        var owner = f.Db.Store.FindPilot(OwnerAccount)!;
        var passenger = f.Db.Store.FindPilot(PassengerAccount)!;
        long ownerShip = owner.ShipId;
        long passengerShip = passenger.ShipId;
        var services = f.Db.Services;
        var shared = services.GetRequiredService<SharedSpace>();
        var travel = services.GetRequiredService<IPilotTravelFilaments>();
        var systems = services.GetRequiredService<ISystemObjects>();
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        f.Db.Store.SetPosition(ownerShip, s_openSpace, Origin);
        f.Db.Store.SetPosition(passengerShip, s_openSpace with { X = s_openSpace.X + 800 }, Origin);
        using var ownerContext = Context(OwnerAccount);
        using var passengerContext = Context(PassengerAccount);
        var fleets = services.GetRequiredService<ICooperativeFleets>();
        foreach (var pilot in new[] { ownerContext.Pilot, passengerContext.Pilot })
        {
            fleets.Update(Guid.NewGuid(), new(pilot.PilotId, pilot.CorpId, pilot.ShipId, pilot.ShipTypeId, Origin, pilot.Position));
        }
        var fleet = fleets.Create(owner.PilotId);
        fleets.Invite(owner.PilotId, fleet.Id, passenger.PilotId, new(FleetRules.NoGroup, FleetRules.NoGroup, FleetRole.Member));
        fleets.Accept(passenger.PilotId, fleet.Id);

        TravelFilamentHandler handler = new(travel, systems);
        var deploy = Assert.IsType<PilotCallResult.Success>(
            handler.Call(ownerContext, "randomJumpMgr", "ActivateRandomJumpFilament", [filament])
        );
        Assert.Null(deploy.Reply.ToBlue());
        Assert.Equal(1, live.Economy.Inspect(world => world.Set<OwnedItem>().Find(filament)!.Quantity));
        var trace = Assert.Single(travel.Traces(Origin));
        using (var measured = SessionPerformance.Begin("resident travel trace read", _ => { }, force: true)!)
        {
            Assert.Equal(trace, Assert.Single(travel.Traces(Origin)));
            Assert.Empty(travel.Traces(NullSystem));
            Assert.Equal(0, measured.Commands);
            Assert.Equal(0, measured.Connections);
            Assert.Equal(0, measured.FittingCalculations);
        }
        long readyAt = f.Clock.Now + TimeSpan.FromSeconds(30).Ticks;
        Assert.Equal(new(owner.PilotId, readyAt, false), trace.TravelFilament);
        var slim = Assert.IsType<BlueInstance>(new StaticSlimItem(trace).ToBlue());
        var fields = Assert.IsType<Dictionary<string, object?>>(slim.State);
        Assert.Equal(owner.PilotId, fields["ownerID"]);
        Assert.Equal([false, readyAt], Assert.IsType<object?[]>(fields["component_activate"]));
        Assert.Contains(
            services.GetRequiredService<IPilotInformation>().Directional(owner.PilotId, Math.PI * 2, 10_000, new(1, 0, 0), f.Clock.Now),
            contact => contact.Id == trace.Id
        );
        using (CatalogDbContext catalog = new(f.CatalogPath))
        {
            var contacts = live.Economy.Inspect(world =>
                CombatProbeContacts.Read(world, catalog, Origin, ownerShip, f.Clock.Now, _ => true).ToArray()
            );
            Assert.Equal(CombatProbeGroup.FilamentTrace, Assert.Single(contacts, contact => contact.ItemId == trace.Id).ScanGroup);
        }

        object?[] jump = [trace.Id, "filamentSpoolup", "JumpThroughRandomFilamentGate"];
        Assert.IsType<PilotCallResult.NamedFailure>(handler.Call(passengerContext, "beyonce", "CallComponentFromClient", jump));
        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(30) - TimeSpan.FromTicks(1));
        Assert.IsType<PilotCallResult.NamedFailure>(handler.Call(ownerContext, "beyonce", "CallComponentFromClient", jump));
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.True(Assert.Single(travel.Traces(Origin)).TravelFilament!.Ready);

        if (disrupted)
        {
            using var action = live.Economy.Begin(new(systems: [Origin]));
            action.Add(
                new WorldTackle
                {
                    TargetId = passengerShip,
                    TargetKind = TackleTargetKind.Ship,
                    SystemId = Origin,
                    PilotId = owner.PilotId,
                    SourceShipId = ownerShip,
                    ModuleId = tackle,
                    Strength = 1,
                    ExpiresAt = f.Clock.Now + TimeSpan.FromMinutes(1).Ticks,
                }
            );
            action.Commit();
        }
        if (undockProtection)
        {
            var contact = Assert.Single(shared.Peers(ownerContext.Pilot), peer => peer.Pilot.ShipId == passengerShip);
            shared.Publish(contact with { UndockProtectionUntil = f.Clock.Now });
            Assert.Null(shared.Blocker(Origin, passengerShip, requireOnline: true));
            shared.Publish(contact with { UndockProtectionUntil = f.Clock.Now + TimeSpan.TicksPerSecond });
            Assert.Equal(TravelFilamentError.Invulnerable, shared.Blocker(Origin, passengerShip, requireOnline: true));
        }
        var result = handler.Call(ownerContext, "beyonce", "CallComponentFromClient", jump);
        bool leftBehind = disrupted || undockProtection;
        if (leftBehind)
        {
            var confirmation = Assert.IsType<PilotCallResult.ClientCall>(result);
            Assert.Equal("YesNo", confirmation.Dialog.Method);
            Assert.Equal(Origin, ownerContext.Pilot.SystemId);
            Assert.NotNull(Assert.Single(travel.Traces(Origin)).TravelFilament);
            Assert.IsType<PilotCallResult.Success>(confirmation.Dialog.Complete(false));
            var retry = Assert.IsType<PilotCallResult.ClientCall>(handler.Call(ownerContext, "beyonce", "CallComponentFromClient", jump));
            result = retry.Dialog.Complete(true);
        }
        Assert.IsType<PilotCallResult.Success>(result);
        Assert.Equal(NullSystem, ownerContext.Pilot.SystemId);
        Assert.Equal(!leftBehind, handler.AdoptPassenger(passengerContext));
        Assert.Equal(leftBehind ? Origin : NullSystem, passengerContext.Pilot.SystemId);
        Assert.Empty(travel.Traces(Origin));
        Assert.IsType<PilotCallResult.NamedFailure>(handler.Call(ownerContext, "beyonce", "CallComponentFromClient", jump));

        await live.FlushAsync();
        using WorldDbContext disk = new(f.Db.Path);
        Assert.Equal(NullSystem, disk.Positions.Find(ownerShip)!.SystemId);
        Assert.Equal(leftBehind ? Origin : NullSystem, disk.Positions.Find(passengerShip)!.SystemId);
        Assert.Equal(1, disk.Set<OwnedItem>().Find(filament)!.Quantity);
        Assert.Null(disk.Set<SavedTravelFilament>().Find(trace.Id));
        Assert.Equal(f.Clock.Now + CrimewatchRules.PvpDuration.Ticks, disk.Set<SavedCrimewatch>().Find(owner.PilotId)!.PvpUntil);

        PilotCallContext Context(long account)
        {
            var pilot = f.Db.Store.FindPilot(account)!;
            var context = new PilotCallContext(
                account,
                f.Db.Store.ReadAccount(account),
                [pilot],
                selected => new FlightSession(f.Db.Store, selected, f.Clock, shared, systems.Load(Origin)),
                account,
                new([], [])
            );
            context.Select(pilot);
            context.Flight.Snapshot();
            return context;
        }
    }

    [Fact]
    public async Task TraceSurvivesReopenAndClosesWhenOwnerMovesOutOfRange()
    {
        using Fixture f = new();
        SeedCatalog(f);
        SetSafety(f, ShipSafetyLevel.Partial);
        f.Clock.UtcNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
        var travel = f.Db.Services.GetRequiredService<IPilotTravelFilaments>();
        long ship = f.ShipId;
        long item = f.Grant(IceFilament, 2, cargo: true);
        long id;
        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            f.Db.Store.SetPosition(ship, s_openSpace, Origin);
            travel.Deploy(f.PilotId, ship, item);
            var trace = Assert.Single(travel.Traces(Origin));
            id = trace.Id;
            Assert.Equal(TravelFilamentRules.IceStormTrace, trace.TypeId);
            await live.FlushAsync();
        }
        using (LiveWorld reopened = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            Assert.Equal(id, Assert.Single(travel.Traces(Origin)).Id);
            var position = s_openSpace with { X = s_openSpace.X + TravelFilamentRules.LinkRange + 1 };
            f.Db.Store.SetPosition(ship, position, Origin);
            Assert.Empty(travel.Traces(Origin));
            f.Db.Store.SetPosition(ship, s_openSpace, Origin);
            Assert.Equal(
                TravelFilamentError.NotActive,
                Assert.Throws<TravelFilamentException>(() => travel.Jump(f.PilotId, ship, id, null)).Error
            );
            Assert.Equal(1, reopened.Economy.Inspect(world => world.Set<OwnedItem>().Find(item)!.Quantity));
            travel.Deploy(f.PilotId, ship, item);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(TravelFilamentRules.Lifetime - 1));
            Assert.Single(travel.Traces(Origin));
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            Assert.Empty(travel.Traces(Origin));
        }
    }

    [Fact]
    public void PinnedCladisticAndExtractionRoutesApplyOriginAndRange()
    {
        using Fixture f = new();
        SeedCatalog(f);
        using CatalogDbContext catalog = new(f.CatalogPath);
        long now = f.Clock.Now;
        var inbound = TravelFilamentCatalog.Read(catalog, CladisticFilament, f.PilotId);
        var outbound = TravelFilamentCatalog.Read(catalog, ExtractionFilament, f.PilotId);
        Assert.Equal(TimeSpan.FromSeconds(30).Ticks, inbound.SpoolUp);
        Assert.Equal(TimeSpan.FromSeconds(150).Ticks, outbound.SpoolUp);
        Assert.Equal(TriglavianSystem, TravelFilamentCatalog.Choose(catalog, inbound, Origin, f.PilotId, now, MapPilotPopulation.Empty));
        Assert.Equal(
            NullSystem,
            TravelFilamentCatalog.Choose(catalog, outbound, TriglavianSystem, f.PilotId, now, MapPilotPopulation.Empty)
        );
        Assert.Equal(
            TravelFilamentError.TriglavianSpaceOnly,
            Assert
                .Throws<TravelFilamentException>(() =>
                    TravelFilamentCatalog.Choose(catalog, outbound, Origin, f.PilotId, now, MapPilotPopulation.Empty)
                )
                .Error
        );
    }

    [Fact]
    public void DeploymentRejectsSecondaryIncursionGridWithoutConsumingCargo()
    {
        using Fixture f = new();
        SeedCatalog(f);
        SetSafety(f, ShipSafetyLevel.Partial);
        f.Clock.UtcNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
        long item = f.Grant(IceFilament, 1, cargo: true);
        long ship = f.ShipId;
        var pocket = s_openSpace + IncursionSiteCatalog.CombatGrids(IncursionSiteCatalog.NationRebirthFacility)[^1];
        Assert.True(pocket.DistanceTo(s_openSpace) > TravelFilamentRules.DeploymentClearance);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        using (var action = live.Economy.Begin(new(systems: [Origin])))
        {
            action.Add(
                new WorldCombatAnomaly
                {
                    Id = CombatAnomalyRules.FirstSiteId,
                    SystemId = Origin,
                    DungeonId = IncursionSiteCatalog.NationRebirthFacility,
                    X = s_openSpace.X,
                    Y = s_openSpace.Y,
                    Z = s_openSpace.Z,
                }
            );
            action.Commit();
        }
        f.Db.Store.SetPosition(ship, pocket, Origin);
        var travel = f.Db.Services.GetRequiredService<IPilotTravelFilaments>();
        Assert.Equal(
            TravelFilamentError.Deadspace,
            Assert.Throws<TravelFilamentException>(() => travel.Deploy(f.PilotId, ship, item)).Error
        );
        Assert.Equal(1, live.Economy.Inspect(world => world.Set<OwnedItem>().Find(item)!.Quantity));
        Assert.Empty(travel.Traces(Origin));
    }

    [Fact]
    public void ExordiumFilamentUsesThePinnedThirtyFiveDayLimit()
    {
        using Fixture f = new();
        SeedCatalog(f);
        SetSafety(f, ShipSafetyLevel.Partial);
        long item = f.Grant(ExordiumFilament, 1, cargo: true);
        long ship = f.ShipId;
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        f.Db.Store.SetPosition(ship, s_openSpace, Origin);
        var travel = f.Db.Services.GetRequiredService<IPilotTravelFilaments>();
        long cutoff = f.Clock.Now - TimeSpan.FromDays(35).Ticks;
        Created(cutoff);
        Assert.Equal(
            TravelFilamentError.CharacterAgeLimit,
            Assert.Throws<TravelFilamentException>(() => travel.Deploy(f.PilotId, ship, item)).Error
        );
        Assert.Equal(1, live.Economy.Inspect(world => world.Set<OwnedItem>().Find(item)!.Quantity));

        Created(cutoff + 1);
        travel.Deploy(f.PilotId, ship, item);
        var trace = Assert.Single(travel.Traces(Origin));
        Assert.Equal(f.Clock.Now + TimeSpan.FromSeconds(3).Ticks, trace.TravelFilament!.ReadyAt);
        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(3));
        Assert.Equal(Manifest, travel.Jump(f.PilotId, ship, trace.Id, null).Arrival!.Pilot.SystemId);

        void Created(long time)
        {
            using var action = live.Economy.Begin(new(pilots: [f.PilotId]));
            action.Set<Pilot>().Find(f.PilotId)!.CreatedAt = time;
            action.Commit();
        }
    }

    private static void SetSafety(Fixture f, ShipSafetyLevel safety)
    {
        using WorldDbContext db = new(f.Db.Path);
        foreach (var pilot in db.Pilots.ToArray())
        {
            pilot.SafetyLevel = safety;
        }
        db.SaveChanges();
    }

    private static void SeedCatalog(Fixture f)
    {
        using CatalogDbContext catalog = new(f.CatalogPath, writable: true);
        catalog.Database.ExecuteSql(
            $"""
            INSERT INTO Region VALUES (10000070,'Pochven');
            INSERT INTO Region VALUES (10001004,'Exordium');
            INSERT INTO Constellation(Id,Name,RegionId) VALUES (20000787,'Krai Perun',10000070);
            INSERT INTO Constellation(Id,Name,RegionId) VALUES (20010001,'The Cradle',10001004);
            INSERT INTO SolarSystem(Id,Name,ConstellationId) VALUES
                ({NullSystem},'Null Destination',20000020),({TriglavianSystem},'Kino',20000787),({Manifest},'Manifest',20010001);
            INSERT OR IGNORE INTO ItemGroup VALUES (4041,'Random Jump Key',5),(4087,'Triglavian Space Filament',5),(1991,'Abyssal Trace',2);
            INSERT INTO ItemType(Id,Name,GroupId,Radius) VALUES
                ({Filament},'Noise-5 Needlejack Filament',4041,1),({IceFilament},'DSHR-01H Highsec Ice Storm Filament',4041,1),
                ({CladisticFilament},'Cladistic-5 Krai Perun Filament',4087,1),
                ({ExtractionFilament},'Proximity-5 Extraction Filament',4087,1),
                ({ExordiumFilament},'Exordium Filament',4041,1),
                (53451,'Needlejack Trace',1991,500),(56879,'Ice Storm Trace',1991,500),(56693,'Triglavian Space Trace',1991,500);
            INSERT OR IGNORE INTO DogmaAttribute VALUES (2067,'mjfgRadius'),(2832,'mjdShipJumpCap'),(3026,'FilamentDescriptionMessageID'),
                (3096,'locationListID'),(3097,'lightYearDistanceMax'),(5783,'filamentSpoolupTimeSeconds'),
                (6214,'filamentCharacterSPLimit'),(6215,'filamentCharacterAgeLimit');
            INSERT INTO TypeAttribute VALUES
                ({Filament},2067,6000),({Filament},2832,5),({Filament},3026,561098),({Filament},5783,30),
                ({IceFilament},2067,6000),({IceFilament},2832,1),({IceFilament},3026,554512),({IceFilament},5783,15),
                ({CladisticFilament},2067,6000),({CladisticFilament},2832,5),({CladisticFilament},3096,4510),({CladisticFilament},5783,30),
                ({ExtractionFilament},2067,6000),({ExtractionFilament},2832,5),({ExtractionFilament},3096,4569),
                ({ExtractionFilament},3097,2.5),({ExtractionFilament},5783,150),
                ({ExordiumFilament},2067,6000),({ExordiumFilament},2832,1),({ExordiumFilament},3096,5079),
                ({ExordiumFilament},5783,3),({ExordiumFilament},6214,2000000),({ExordiumFilament},6215,840);
            INSERT INTO SourceRecord VALUES
                ('client/systems','30000145',json_object('securityStatus',-0.6,'center',json_object('x',10000,'y',0,'z',0))),
                ('client/systems','30001372',json_object('securityStatus',-1,'center',json_object('x',0,'y',0,'z',0))),
                ('client/solarsystemcontent','30000145',json_object('security',-0.6));
            INSERT INTO SourceRecord SELECT 'client/types',CAST(Id AS TEXT),json_object('published',1,'volume',1)
                FROM ItemType WHERE Id IN ({Filament},{IceFilament},{CladisticFilament},{ExtractionFilament},{ExordiumFilament});
            """
        );
        TestCatalog.SetSystemSecurity(catalog, Origin, 0.9);
        TestCatalog.SetSystemSecurity(catalog, 30000144, 0.9);
        TestCatalog.SetSystemSecurity(catalog, Manifest, 1.0);
    }
}
