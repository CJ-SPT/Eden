using Eden.Gameplay.Exploration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed partial class ProbeScanningTests
{
    [Fact]
    public async Task Version249UpgradePreservesDeployedProbesAsActive()
    {
        using var f = Prepare();
        long launcher = Load(f);
        WorldDatabase database = new(f.Db.Path);
        var scanning = f.Db.Services.GetRequiredService<IPilotProbeScanning>();
        ScanProbe launched;
        using (LiveWorld live = new(database, f.Clock, _ => { }))
        {
            launched = Assert.Single(scanning.Launch(f.PilotId, launcher, 1, f.Clock.Now).Probes);
            await live.FlushAsync();
        }
        using (var connection = WorldConnections.FileConnection(f.Db.Path))
        using (WorldDbContext old = new(connection))
        {
            old.Database.ExecuteSqlRaw(
                """
                ALTER TABLE WorldScanProbe DROP COLUMN Inactive;
                ALTER TABLE WorldScanProbe DROP COLUMN TransitJson;
                ALTER TABLE WorldScanProbe DROP COLUMN ReturnAt;
                PRAGMA user_version=249;
                """
            );
        }

        WorldInitialization.Initialize(database, f.Clock);
        using LiveWorld reopened = new(database, f.Clock, _ => { });
        var restored = Assert.Single(scanning.List(f.PilotId, launched.SystemId, f.Clock.Now));
        Assert.Equal(launched, restored);
        Assert.False(restored.Inactive);
        Assert.True(Assert.Single(scanning.SetActivity(f.PilotId, [restored.Id], false, f.Clock.Now)).Inactive);
    }
}
