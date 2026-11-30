using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Exploration;
using Eden.Protocol.Docking;
using Eden.Protocol.Information;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Propulsion;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Information;

public sealed partial class InformationTests
{
    [Fact]
    public void DirectionalScanReturnsTheNativeContactForACloakedPilotsProbe()
    {
        const int combatProbeType = 30028;
        const int expandedProbeLauncher = 18639;
        const int heron = 605;
        using Fixture f = Prepare();
        PassiveCatalogFixture.LoadProbes(f.CatalogPath);
        using (WorldDbContext setup = new(f.Db.Path))
        {
            setup.Ships.Find(f.ShipId)!.TypeId = heron;
            setup.SaveChanges();
        }
        long launcher = f.Fit(expandedProbeLauncher);
        long charge = f.Grant(combatProbeType);
        var load = f
            .Db.Services.GetRequiredService<IPilotAmmunition>()
            .Load(f.PilotId, f.ShipId, [launcher], [charge], f.StationId, f.Clock.Now);
        long magazineReady = Assert.Single(load.Magazines).Current!.ReadyAt;
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(magazineReady - f.Clock.Now));
        Space(f);
        var owner = f.Db.Store.FindPilot(1000001)!;
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }, residentReads: true);
        var launch = f.Db.Services.GetRequiredService<IPilotProbeScanning>().Launch(owner.PilotId, launcher, 1, f.Clock.Now);
        var probe = Assert.Single(launch.Probes);
        Assert.Equal(owner.Position, probe.Position);
        using (var cloak = live.Economy.Begin(new(pilots: [owner.PilotId], ships: [owner.ShipId])))
        {
            GateCloakPersistence.Start(cloak, owner.ShipId, f.Clock.Now);
            cloak.Commit();
        }

        using var source = Client(f, 1000002);
        using var scope = f.Db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        Assert.NotEqual(source.Pilot.PilotId, owner.PilotId);
        Assert.Null(source.Flight.FindTarget(probe.Id));
        Assert.Empty(Names().Locations);
        var binding = Assert.IsType<BlueObjectReference>(
            Assert.IsType<PilotCallResult.Success>(Call("scanMgr", "GetSystemScanMgr")).Reply.ToBlue()
        );
        string service = router.ResolveService(source, [1L, (long)PilotLogin.NodeId, null, 0L], binding.Id);
        Assert.Equal("@systemScan", service);
        var reply = Assert.IsType<DirectionalScanReply>(Assert.IsType<PilotCallResult.Success>(Call(service, "ConeScan", Cone())).Reply);
        Assert.DoesNotContain(reply.Contacts, contact => contact.Id == owner.ShipId);
        var rows = Assert.IsType<List<object?>>(BlueMarshal.Decode(BlueMarshal.Encode(reply.ToBlue())));
        var fields = Assert.Single(
            rows.OfType<BlueInstance>().Where(row => row.Name == "utillib.KeyVal").Select(row => BlueRead.Fields(row.State)),
            row => Equals(row["id"], probe.Id)
        );
        Assert.Equal(new[] { "groupID", "id", "typeID" }, fields.Keys.Order().ToArray());
        Assert.Equal((long)combatProbeType, fields["typeID"]);
        Assert.Equal((long)ProbeScanRules.ProbeGroup, fields["groupID"]);
        Assert.Equal(new LocationRow(probe.Id, "Combat Scanner Probe I", owner.SystemId, 0, 0, 0), Assert.Single(Names().Locations));

        PilotCallResult Call(string target, string method, params object?[] args) => router.Call(source, target, method, args, _ => { });

        LocationTable Names() =>
            Assert.IsType<LocationTable>(
                Assert.IsType<PilotCallResult.Success>(Call("config", "GetMultiLocationsEx", new List<object?> { probe.Id })).Reply
            );
    }
}
