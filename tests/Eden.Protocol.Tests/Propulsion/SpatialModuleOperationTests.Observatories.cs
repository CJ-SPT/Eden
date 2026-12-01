using Eden.Data.World.Combat;
using Eden.Data.World.Fittings;
using Eden.Data.World.Flight;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Flight;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Flight;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Propulsion;

public sealed partial class SpatialModuleOperationTests
{
    private const int StrongVeilguard = 59633;
    private const int Anchoring = 11584;

    [Theory]
    [InlineData(false, 15)]
    [InlineData(true, 45)]
    public void ObservatoryDecloaksAtOrdinaryAndVeilguardDeadlines(bool useBooster, int minutes)
    {
        using Fixture f = Prepare();
        PassiveCatalogFixture.LoadCombatBoosters(f.CatalogPath, new HashSet<int> { StrongVeilguard });
        long module = f.Fit(Prototype);
        f.Train(Anchoring, 3);
        long inventory = f.Grant(MobileObservatoryRules.TypeId, cargo: true);
        long booster = useBooster ? f.Grant(StrongVeilguard, cargo: true) : 0;
        Space(f);
        var pilot = f.Db.Store.FindPilot(1000001)!;
        var site = pilot.Position! + new SpacePosition(2_000_000, 10_000_000, 0);
        f.Db.Store.SetPosition(pilot.ShipId, site, pilot.SystemId);
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            const string lowSecurity = "{\"securityStatus\":0.4}";
            catalog.Database.ExecuteSql(
                $"INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems',{pilot.SystemId.ToString()},{lowSecurity})"
            );
        }
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var travel = Assert.IsType<PilotCapitalTravelStore>(f.Db.Services.GetRequiredService<IPilotCapitalTravel>());
        var deployment = travel.Deploy(pilot.PilotId, pilot.ShipId, [inventory], new(1, 0, 0));
        var contact = Assert.Single(travel.Deployables(pilot.SystemId));
        Assert.Equal(deployment.Launched[inventory], contact.Id);
        Assert.True(contact.IsGlobal);
        Assert.Equal(f.Clock.Now + TimeSpan.FromMinutes(10).Ticks, contact.CynoDeployable!.NextDecloakPingAt);
        Assert.False(contact.CynoDeployable.Active);
        var slim = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(new StaticSlimItem(contact))));
        var fields = Assert.IsType<Dictionary<string, object?>>(slim.State);
        Assert.Equal(contact.CynoDeployable.NextDecloakPingAt, fields["component_decloakemitter_nextPing"]);
        f.Db.Store.SetPosition(pilot.ShipId, site + new SpacePosition(100_000, 0, 0), pilot.SystemId);
        f.Clock.AdvanceWallTime(TimeSpan.FromMinutes(5));
        var boosters = f.Db.Services.GetRequiredService<IPilotBoosters>();
        if (useBooster)
        {
            boosters.Consume(pilot.PilotId, booster, pilot.ShipId);
        }
        Store(f).Activate(pilot.PilotId, module, DogmaEffect.PrototypeCloaking, new(1, 0, 0), SpacePosition.Zero, f.Clock.Now);
        long until = f.Clock.Now + TimeSpan.FromMinutes(minutes).Ticks;
        Assert.Equal(until, Store(f).Status(pilot.ShipId).CloakStabilizedUntil);
        CommandBurstBoost otherBuff = new(10, 10, until + TimeSpan.TicksPerSecond);
        Assert.Equal(
            [otherBuff, new(MobileObservatoryRules.CloakStabilizationCollection, 1, until)],
            DbuffEntry.WithCloakStabilization([otherBuff], until, f.Clock.Now)
        );

        f.Clock.AdvanceWallTime(TimeSpan.FromMinutes(minutes) - TimeSpan.FromTicks(1));
        travel.AdvanceObservatories(f.Clock.Now, () => throw new InvalidOperationException("A stabilized cloak was rolled."));
        Assert.Equal(module, Store(f).Status(pilot.ShipId).CloakModuleId);
        if (useBooster)
        {
            Assert.Empty(boosters.Read(pilot.PilotId).Boosters);
        }
        live.Economy.Flush();
        using (WorldDbContext saved = new(f.Db.Path))
        {
            Assert.Equal(until, saved.Set<SpatialNavigationState>().Find(pilot.ShipId)!.CloakStabilizedUntil);
            Assert.Equal(until, saved.Set<SavedCynoDeployable>().Find(contact.Id)!.NextDecloakPingAt);
        }

        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        int rolls = 0;
        double SuccessfulRoll()
        {
            rolls++;
            return 0;
        }
        travel.AdvanceObservatories(f.Clock.Now, SuccessfulRoll);
        travel.AdvanceObservatories(f.Clock.Now, SuccessfulRoll);
        Assert.Equal(1, rolls);
        var status = Store(f).Status(pilot.ShipId);
        Assert.Equal(0, status.CloakModuleId);
        Assert.Equal(0, status.CloakStabilizedUntil);
        Assert.Equal(until + TimeSpan.FromSeconds(15).Ticks, status.TargetingReadyAt);
        Assert.Equal([otherBuff], DbuffEntry.WithCloakStabilization([otherBuff], until, f.Clock.Now));
        live.Economy.Flush();
        using WorldDbContext world = new(f.Db.Path);
        Assert.Null(world.Set<ActiveFittedModule>().Find(module));
        Assert.Equal(until + TimeSpan.FromSeconds(30).Ticks, world.Set<ModuleCooldown>().Find(module)!.ReadyAt);
        Assert.Equal(until + TimeSpan.FromMinutes(10).Ticks, world.Set<SavedCynoDeployable>().Find(contact.Id)!.NextDecloakPingAt);
    }
}
