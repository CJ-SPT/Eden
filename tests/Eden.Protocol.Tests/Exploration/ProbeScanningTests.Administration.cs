using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.Protocol.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed partial class ProbeScanningTests
{
    [Fact]
    public async Task NativeQaProbeExpiryTracksTheExactResidentDeadline()
    {
        using var f = Prepare();
        long launcher = Load(f);
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        using LiveWorld live = new(database, f.Clock, _ => { });
        using var scope = f.Db.Services.CreateScope();
        using var normalScope = f.Db.Services.CreateScope();
        using var qa = BookmarkContext(f, scope.ServiceProvider, PilotRole.QualityAssurance);
        using var ordinary = BookmarkContext(f, normalScope.ServiceProvider);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var normalRouter = normalScope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var handler = scope.ServiceProvider.GetRequiredService<ProbeScanningHandler>();
        var scanning = scope.ServiceProvider.GetRequiredService<IPilotProbeScanning>();
        var scanner = BoundSystemScan(router, qa);
        var normalScanner = BoundSystemScan(normalRouter, ordinary);
        var probe = Assert.Single(LaunchRecoveryProbes(router, qa, launcher, 1));
        long otherPilot = f.Db.Store.FindPilot(1000002)!.PilotId;
        using (var transaction = live.Economy.Begin(new(pilots: [otherPilot], systems: [probe.SystemId])))
        {
            transaction.Add(
                new SavedScanProbe
                {
                    Id = transaction.NextItemId(),
                    PilotId = otherPilot,
                    SystemId = probe.SystemId,
                    TypeId = probe.TypeId,
                    X = probe.Position.X,
                    Y = probe.Position.Y,
                    Z = probe.Position.Z,
                    ExpiresAt = probe.ExpiresAt,
                    ProfileJson = JsonSerializer.Serialize(probe.Profile),
                }
            );
            transaction.Commit();
        }
        qa.Notifications.Clear();
        Assert.Same(PilotCallResult.Unsupported, CallProbeService(normalRouter, ordinary, normalScanner, "QAOverrideProbeExpiry", [1L]));
        Assert.IsType<PilotCallResult.Failure>(CallProbeService(router, qa, scanner, "QAOverrideProbeExpiry", [-1L]));
        Assert.Equal(probe.ExpiresAt, Assert.Single(scanning.List(f.PilotId, probe.SystemId, f.Clock.Now)).ExpiresAt);

        const long duration = 1_234L;
        long deadline = f.Clock.Now + duration * TimeSpan.TicksPerMillisecond;
        Assert.Same(PilotCallResult.None, CallProbeService(router, qa, scanner, "QAOverrideProbeExpiry", [duration]));
        Assert.Equal(deadline, Assert.Single(scanning.List(f.PilotId, probe.SystemId, f.Clock.Now)).ExpiresAt);
        Assert.Equal(probe.ExpiresAt, Assert.Single(scanning.List(otherPilot, probe.SystemId, f.Clock.Now)).ExpiresAt);
        await live.FlushAsync();
        using (WorldDbContext saved = new(f.Db.Path))
        {
            Assert.Equal(deadline, saved.Set<SavedScanProbe>().Find(probe.Id)!.ExpiresAt);
        }

        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - f.Clock.Now - 1));
        handler.Advance(qa);
        Assert.Empty(qa.Notifications.OfType<RemoveScanProbe>());
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        handler.Advance(qa);
        handler.Advance(qa);
        Assert.Equal(probe.Id, Assert.Single(qa.Notifications.OfType<RemoveScanProbe>()).Id);
        Assert.Empty(scanning.List(f.PilotId, probe.SystemId, f.Clock.Now));
        Assert.Equal(probe.ExpiresAt, Assert.Single(scanning.List(otherPilot, probe.SystemId, f.Clock.Now)).ExpiresAt);
    }

    [Fact]
    public async Task NativeQaSignatureScanResolvesOnlyRequestedLiveSites()
    {
        using var f = Prepare();
        PassiveCatalogFixture.LoadMining(f.CatalogPath);
        _ = Load(f);
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        var sites = f.Db.Services.GetRequiredService<ICombatAnomalies>();
        var scanning = f.Db.Services.GetRequiredService<IPilotProbeScanning>();
        using (LiveWorld live = new(database, f.Clock, _ => { }))
        {
            using var scope = f.Db.Services.CreateScope();
            using var normalScope = f.Db.Services.CreateScope();
            using var qa = BookmarkContext(f, scope.ServiceProvider, PilotRole.QualityAssurance);
            using var ordinary = BookmarkContext(f, normalScope.ServiceProvider);
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            var normalRouter = normalScope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            string scanner = BoundSystemScan(router, qa);
            string normalScanner = BoundSystemScan(normalRouter, ordinary);
            int system = qa.Pilot.SystemId;
            var available = sites.Signatures(system, f.Clock.Now);
            var selected = available.First();
            Assert.Contains(available, site => site.Id != selected.Id);
            object?[] selection = [new object?[] { selected.TargetId.ToLowerInvariant(), long.MaxValue }];
            Assert.Same(PilotCallResult.Unsupported, CallProbeService(normalRouter, ordinary, normalScanner, "QAScanSites", selection));
            Assert.IsType<PilotCallResult.Failure>(
                CallProbeService(router, qa, scanner, "QAScanSites", [new List<object?> { selected.Id }])
            );
            Assert.False(scanning.Resolved(f.PilotId, selected.Id, system, f.Clock.Now));

            var reply = Assert.IsType<PilotCallResult.Success>(CallProbeService(router, qa, scanner, "QAScanSites", selection));
            var result = Assert.Single(Assert.IsType<List<object?>>(BlueMarshal.Decode(BlueMarshal.Encode(reply.Reply))));
            var fields = Assert.IsType<Dictionary<string, object?>>(Assert.IsType<BlueInstance>(result).State);
            Assert.Equal(selected.TargetId, BlueRead.Text(fields["id"]));
            Assert.Equal(1d, fields["certainty"]);
            Assert.Equal(ProbeScanningWire.Position(selected.Position), Assert.IsType<object?[]>(fields["data"]));
            Assert.True(scanning.Resolved(f.PilotId, selected.Id, system, f.Clock.Now));
            Assert.False(scanning.Resolved(f.Db.Store.FindPilot(1000002)!.PilotId, selected.Id, system, f.Clock.Now));
            Assert.All(
                available.Where(site => site.Id != selected.Id),
                site => Assert.False(scanning.Resolved(f.PilotId, site.Id, system, f.Clock.Now))
            );

            Assert.IsType<PilotCallResult.Success>(CallProbeService(router, qa, scanner, "QAScanSites", [Array.Empty<object?>()]));
            Assert.All(available, site => Assert.True(scanning.Resolved(f.PilotId, site.Id, system, f.Clock.Now)));
            await live.FlushAsync();
        }
        using LiveWorld reopened = new(database, f.Clock, _ => { });
        var current = sites.Signatures(CombatAnomalyRules.SystemId, f.Clock.Now);
        Assert.NotEmpty(current);
        Assert.All(current, site => Assert.True(scanning.Resolved(f.PilotId, site.Id, site.SystemId, f.Clock.Now)));
    }
}
