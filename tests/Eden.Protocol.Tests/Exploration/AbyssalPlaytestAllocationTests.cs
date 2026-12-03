using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Exploration;
using Eden.World.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class AbyssalPlaytestAllocationTests
{
    [Fact]
    public void RewardedRunsSkipTheEnabledPlaytestSystemBeforeAnyoneEnters()
    {
        using Fixture fixture = new();
        AbyssalTests.Prepare(fixture);
        long shipId = fixture.ShipId;
        long filament = fixture.Grant(AbyssalRules.TranquilDarkFilament, cargo: true);
        using var host = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true, abyssalPlaytest: new(true));
        var live = host.GetRequiredService<LiveWorld>();
        Assert.False(live.Economy.Inspect(AbyssalPlaytestStore.HasLease));
        var deployed = host.GetRequiredService<IAbyssalDeadspace>().Deploy(fixture.PilotId, shipId, filament, AbyssalMode.Cruiser);
        Assert.Equal(AbyssalPlaytestRules.SystemId + 1, deployed.Run.SystemId);
    }

    [Fact]
    public async Task RewardedRunsKeepTheCheckpointedPlaytestSlotPrivateUntilRecovery()
    {
        using Fixture fixture = new();
        AbyssalTests.Prepare(fixture);
        long shipId = fixture.ShipId;
        long filament = fixture.Grant(AbyssalRules.TranquilDarkFilament, cargo: true);
        const long qaAccount = 1_000_002;
        var qa = fixture.Db.Store.FindPilot(qaAccount)!;
        var origin = fixture.Db.Store.FindPilot(1_000_001)!.SystemId;
        fixture.Db.Store.SetPosition(qa.ShipId, new SpacePosition(2_500_000_000, 0, 0), origin);
        using (CatalogDbContext catalog = new(fixture.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemGroup VALUES (226,'Beacon',2);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (10124,'Beacon',226);
                """
            );
        }
        using (var host = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true, abyssalPlaytest: new(true)))
        {
            var playtest = host.GetRequiredService<IAbyssalPlaytest>();
            playtest.Enter(new(qaAccount, qa.PilotId, qa.ShipId, SessionId: 42));
            var live = host.GetRequiredService<LiveWorld>();
            Assert.True(live.Economy.Inspect(AbyssalPlaytestStore.HasLease));
            await live.FlushAsync();
        }

        // Exercise allocation during the first frame of a disabled host, before maintenance restores the QA pilot.
        using var disabled = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, abyssalPlaytest: new(false));
        using LiveWorld reopened = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        Assert.True(reopened.Economy.Inspect(AbyssalPlaytestStore.HasLease));
        var deployed = disabled.GetRequiredService<IAbyssalDeadspace>().Deploy(fixture.PilotId, shipId, filament, AbyssalMode.Cruiser);
        Assert.Equal(AbyssalPlaytestRules.SystemId + 1, deployed.Run.SystemId);
        Assert.True(reopened.Economy.Inspect(AbyssalPlaytestStore.HasLease));
    }
}
