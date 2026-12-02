using Eden.Gameplay.Structures;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Structures;
using Eden.Protocol.Tests.PilotSessions;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class StructureProfileMonitorTests
{
    [Fact]
    public void CommittedEditsRefreshCorporationPeersAndOnlyTheAffectedDockingSystem()
    {
        using Fixture fixture = new(liveWorld: true);
        var structure = fixture.Online();
        var profiles = fixture.Db.Services.GetRequiredService<IStructureAccessProfiles>();
        long profile = profiles.Create(fixture.PilotId, "Docking changes", "");
        using CorporationTestClient owner = new(fixture.Db, 1000001);
        using CorporationTestClient remotePeer = new(fixture.Db, 1000002);
        var secondPilot = remotePeer.Context.Pilot;
        Assert.NotEqual(structure.SystemId, secondPilot.SystemId);
        remotePeer.Context.Select(secondPilot with { Identity = secondPilot.Identity with { CorporationId = fixture.CorporationId } });
        fixture.Db.Store.SetPosition(secondPilot.ShipId, Fixture.Point, structure.SystemId);
        using CorporationTestClient localVisitor = new(fixture.Db, 1000002);
        using var peerScope = fixture.Db.Services.CreateScope();
        using var visitorScope = fixture.Db.Services.CreateScope();
        var peers = peerScope.ServiceProvider.GetRequiredService<StructureProfileMonitor>();
        var visitors = visitorScope.ServiceProvider.GetRequiredService<StructureProfileMonitor>();
        peers.Enter(remotePeer.Context);
        visitors.Enter(localVisitor.Context);

        Assert.IsType<PilotCallResult.Failure>(
            owner.CallService("structureProfiles", "ChangeProfiles", [new List<object?> { structure.Id, long.MaxValue }, profile])
        );
        peers.Advance(remotePeer.Context);
        visitors.Advance(localVisitor.Context);
        Assert.Empty(remotePeer.Context.Notifications);
        Assert.Empty(localVisitor.Context.Notifications);

        Assert.Same(
            PilotCallResult.None,
            owner.CallService("structureProfiles", "ChangeProfiles", [new List<object?> { structure.Id }, profile])
        );
        Assert.Same(
            PilotCallResult.None,
            owner.CallService(
                "structureProfiles",
                "SaveProfileSettings",
                [profile, new List<object?> { new object?[] { (long)StructureSetting.CanDock, 0d, 0L } }]
            )
        );
        peers.Advance(remotePeer.Context);
        visitors.Advance(localVisitor.Context);
        Assert.Contains(remotePeer.Context.Notifications, item => item is StructureCorporationDirectoryChanged);
        Assert.Equal(
            profile,
            Assert.Single(Assert.Single(remotePeer.Context.Notifications.OfType<StructureProfileSettingsChanged>()).ProfileIds)
        );
        Assert.DoesNotContain(remotePeer.Context.Notifications, item => item is StructureDockingAccessChanged);
        Assert.IsType<StructureDockingAccessChanged>(Assert.Single(localVisitor.Context.Notifications));
    }
}
