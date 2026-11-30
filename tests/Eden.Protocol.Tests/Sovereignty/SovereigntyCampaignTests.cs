using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Sovereignty;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Sovereignty;

public sealed class SovereigntyCampaignTests
{
    [Fact]
    public void RivalAttackReadsLiveSidesAndPreservesBotCampaignCredit()
    {
        const long owner = SovereigntyCaptureFixture.PilotId;
        const long rival = SovereigntyCaptureFixture.OtherPilotId;
        const int sourceSystem = SovereigntyCaptureFixture.SystemId;
        using SovereigntyCaptureFixture fixture = new();
        long defenseModule = fixture.Fit();
        long attackModule = fixture.Fit(pilot: rival);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 100);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 100, pilot: rival);
        long hub = Claim(fixture, defenseModule);
        Reinforce(fixture, attackModule, hub);
        var claim = fixture.Claims.Read(sourceSystem);
        long at = fixture.Entosis.Hub(sourceSystem)!.Conflict!.CampaignAt!.Value;
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(at - fixture.Clock.Now));
        fixture.Entosis.AdvanceAll();
        var node = Nodes(fixture).First();
        SovereigntyAttackObjective source = new(sourceSystem, hub, fixture.AllianceId);
        fixture.Position(new(node.X + 1_000, node.Y, node.Z), rival, node.SystemId);
        fixture.Position(new(node.X + 2_000, node.Y, node.Z), owner, node.SystemId);
        fixture.Lock(node.Id, rival);
        fixture.Lock(node.Id, owner);
        var warmup = fixture.Entosis.Activate(rival, fixture.Ship(rival), attackModule, node.Id, 2, fixture.Clock.Now).Cycle;
        fixture.Entosis.Activate(owner, fixture.Ship(), defenseModule, node.Id, 2, fixture.Clock.Now);
        Assert.Equal(new(false, false, true), Links(fixture.OtherAllianceId));
        Assert.Equal(default, Links(fixture.OtherAllianceId + 1));

        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(warmup.EndsAt - fixture.Clock.Now));
        Assert.NotNull(fixture.Entosis.Renew(rival, attackModule, fixture.Clock.Now));
        Assert.NotNull(fixture.Entosis.Renew(owner, defenseModule, fixture.Clock.Now));
        Assert.Equal(new(false, true, true), Links(fixture.OtherAllianceId));
        Assert.Equal(new(false, true, false), Links(fixture.OtherAllianceId + 1));
        using (var contribution = fixture.Live.Economy.Begin(TransactionParticipants.None))
        {
            contribution.Add(
                new SavedSovereigntyCampaignCredit
                {
                    HubId = hub,
                    AllianceId = fixture.OtherAllianceId,
                    SystemId = sourceSystem,
                }
            );
            contribution.Commit();
        }
        Assert.Equal(new(true, true, false), Links(fixture.OtherAllianceId));
        fixture.Locks.Remove(fixture.Ship(rival), node.Id);
        Assert.Equal(new(false, true, false), Links(fixture.OtherAllianceId));
        Assert.Equal(claim, fixture.Claims.Read(sourceSystem));

        SovereigntyAttackLinks Links(int alliance)
        {
            using CatalogDbContext catalog = new(new WorldDatabase(fixture.World.Path).CatalogPath);
            var entosis = Assert.IsType<PilotEntosisStore>(fixture.Entosis);
            return fixture.Live.Economy.Read(world =>
                entosis.AttackLinks(world, catalog, source, node.SystemId, node.Id, alliance, fixture.Clock.Now)
            );
        }
    }

    [Fact]
    public void DefensiveCoverageFollowsTheLivePaidCycleAndNativeLock()
    {
        const long owner = SovereigntyCaptureFixture.PilotId;
        const long wing = SovereigntyCaptureFixture.OtherPilotId;
        const int system = SovereigntyCaptureFixture.SystemId;
        using SovereigntyCaptureFixture fixture = new();
        long ownModule = fixture.Fit();
        long wingModule = fixture.Fit(pilot: wing);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 20);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 20, pilot: wing);
        long hub = Claim(fixture, ownModule);
        using (var affiliation = fixture.Live.Economy.Begin(TransactionParticipants.None))
        {
            affiliation.Pilots.Find(wing)!.CorporationId = fixture.CorporationId;
            affiliation.Commit();
        }
        fixture.Position(new(2_000_070_000, 0, 0), wing);
        fixture.Lock(hub, wing);
        var single = fixture.Entosis.Activate(wing, fixture.Ship(wing), wingModule, hub, 0, fixture.Clock.Now).Cycle;
        Assert.False(Covered());
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(single.EndsAt - fixture.Clock.Now));
        Assert.Null(fixture.Entosis.Renew(wing, wingModule, fixture.Clock.Now));

        fixture.Entosis.Activate(wing, fixture.Ship(wing), wingModule, hub, 2, fixture.Clock.Now);
        Assert.True(Covered());
        fixture.Entosis.Activate(owner, fixture.Ship(), ownModule, hub, 2, fixture.Clock.Now);
        Assert.False(Covered(ownModule));
        fixture.Locks.Remove(fixture.Ship(), hub);
        Assert.True(Covered(ownModule));
        fixture.Locks.Remove(fixture.Ship(wing), hub);
        Assert.False(Covered());

        bool Covered(long? continuingModule = null)
        {
            using CatalogDbContext catalog = new(new WorldDatabase(fixture.World.Path).CatalogPath);
            var entosis = Assert.IsType<PilotEntosisStore>(fixture.Entosis);
            return fixture.Live.Economy.Read(world =>
                entosis.AnotherDefenderCovers(world, catalog, system, hub, fixture.AllianceId, fixture.Clock.Now, continuingModule)
            );
        }
    }

    [Fact]
    public async Task PaidAttackReinforcesAndNineAttackerNodesDestroyWithoutTransferringClaim()
    {
        using SovereigntyCaptureFixture fixture = new();
        long defender = fixture.Fit();
        long attacker = fixture.Fit(pilot: SovereigntyCaptureFixture.OtherPilotId);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 500);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 500, pilot: SovereigntyCaptureFixture.OtherPilotId);
        SovereigntyDevelopmentTests.AddClaim(fixture, 30003990);
        long hub = Claim(fixture, defender);
        var original = fixture.Claims.Read(SovereigntyCaptureFixture.SystemId)!;
        SovereigntyOwnershipChange gain = new(original.SystemId, original.AllianceId, null, original.ClaimedAt);
        Assert.Equal(gain, Assert.Single(fixture.Claims.RecentOwnershipChanges()));
        Assert.False(Screen(original.AllianceId));
        Reinforce(fixture, attacker, hub);
        var conflict = fixture.Entosis.Hub(SovereigntyCaptureFixture.SystemId)!.Conflict!;
        Assert.Equal(SovereigntyPhase.Reinforced, conflict.Phase);
        Assert.Equal(original, fixture.Claims.Read(SovereigntyCaptureFixture.SystemId));
        Assert.Equal(gain, Assert.Single(fixture.Claims.RecentOwnershipChanges()));
        Assert.False(Screen(original.AllianceId));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(conflict.CampaignAt!.Value - fixture.Clock.Now));
        fixture.Entosis.AdvanceAll();
        Assert.Equal(5, Nodes(fixture).Length);
        Assert.True(Screen(original.AllianceId));
        Assert.False(Screen(null));
        for (int captured = 0; captured < 9; captured++)
        {
            var node = Nodes(fixture).First();
            CaptureNode(fixture, attacker, node, SovereigntyCaptureFixture.OtherPilotId);
            if (captured < 8)
            {
                Assert.Equal(60 - (captured + 1) * 7, fixture.Entosis.Hub(SovereigntyCaptureFixture.SystemId)!.Conflict!.DefenderPoints);
                Assert.Equal(original, fixture.Claims.Read(SovereigntyCaptureFixture.SystemId));
            }
        }
        Assert.Null(fixture.Claims.Read(SovereigntyCaptureFixture.SystemId));
        Assert.False(Screen(original.AllianceId));
        Assert.Null(fixture.Entosis.Hub(SovereigntyCaptureFixture.SystemId));
        Assert.Empty(Nodes(fixture));
        long lostAt = fixture.Live.Economy.Inspect(world =>
        {
            var destroyed = world.Set<SavedStructure>().Find(hub)!;
            Assert.Equal(StructureState.Destroyed, destroyed.State);
            Assert.Null(world.Set<SavedSovereigntyConflict>().Find(SovereigntyCaptureFixture.SystemId));
            Assert.Empty(world.Set<SavedSovereigntyCampaignCredit>());
            return destroyed.StateStartedAt;
        });
        SovereigntyOwnershipChange[] history = [new(original.SystemId, null, original.AllianceId, lostAt), gain];
        Assert.Equal(history, fixture.Claims.RecentOwnershipChanges());
        long replacement = fixture.Deploy();
        Assert.NotEqual(hub, replacement);
        await fixture.Live.FlushAsync();
        fixture.World.Services.Dispose();
        using var reopened = Eden.Server.ServerServices.Build(new(fixture.World.Path), fixture.Clock, liveWorld: true);
        var restored = reopened.GetRequiredService<IPilotEntosis>();
        Assert.Equal(replacement, restored.Hub(SovereigntyCaptureFixture.SystemId)!.HubId);
        var sovereignty = reopened.GetRequiredService<ISovereignty>();
        Assert.Null(sovereignty.Read(SovereigntyCaptureFixture.SystemId));
        Assert.Equal(history, sovereignty.RecentOwnershipChanges());
        var live = reopened.GetRequiredService<Eden.World.Runtime.LiveWorld>();
        Assert.Empty(live.Economy.Inspect(world => world.Set<SavedSovereigntyNode>().ToArray()));
        Assert.Empty(live.Economy.Inspect(world => world.Set<SavedSovereigntyCampaignCredit>().ToArray()));
        Assert.Equal(StructureState.Destroyed, live.Economy.Inspect(world => world.Set<SavedStructure>().Find(hub)!.State));

        bool Screen(int? alliance) =>
            fixture.Live.Economy.Inspect(world =>
                RegionalConflictStore.ShouldScreen(world, SovereigntyCaptureFixture.SystemId, alliance, fixture.Clock.Now)
            );
    }

    [Theory]
    [InlineData(4)]
    [InlineData(72)]
    public void UnattendedCampaignDefendsAndKeepsOriginalClaimUntilNextDaysWindow(int hours)
    {
        using SovereigntyCaptureFixture fixture = new();
        long defender = fixture.Fit();
        long attacker = fixture.Fit(pilot: SovereigntyCaptureFixture.OtherPilotId);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 500);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 500, pilot: SovereigntyCaptureFixture.OtherPilotId);
        long hub = Claim(fixture, defender);
        var claim = fixture.Claims.Read(SovereigntyCaptureFixture.SystemId);
        Reinforce(fixture, attacker, hub);
        long at = fixture.Entosis.Hub(SovereigntyCaptureFixture.SystemId)!.Conflict!.CampaignAt!.Value;
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(at - fixture.Clock.Now) + TimeSpan.FromHours(hours));
        using (var action = fixture.Live.Economy.Begin(TransactionParticipants.None))
        {
            action.Add(
                new SavedSovereigntyCampaignCredit
                {
                    HubId = hub,
                    AllianceId = fixture.OtherAllianceId,
                    SystemId = SovereigntyCaptureFixture.SystemId,
                }
            );
            action.Commit();
        }
        fixture.Entosis.AdvanceAll();
        if (hours == 72)
        {
            var expected = SovereigntyWarfareRules.Window(18, fixture.Clock.Now, 3m);
            var immediate = fixture.Live.Economy.Inspect(world =>
            {
                var row = world.Set<SavedSovereigntyConflict>().Find(SovereigntyCaptureFixture.SystemId)!;
                return new VulnerabilityWindow(row.WindowStart, row.WindowEnd);
            });
            Assert.Equal(expected, immediate);
        }
        var result = fixture.Entosis.Hub(SovereigntyCaptureFixture.SystemId)!.Conflict!;
        Assert.Equal(SovereigntyPhase.Secure, result.Phase);
        Assert.Equal(100, result.DefenderPoints);
        Assert.Equal(claim, fixture.Claims.Read(SovereigntyCaptureFixture.SystemId));
        Assert.Empty(Nodes(fixture));
        Assert.Null(fixture.Live.Economy.Inspect(world => world.Set<SavedSovereigntyCampaignCredit>().Find(hub, fixture.OtherAllianceId)));
        if (hours == 4)
        {
            Assert.True(result.Window.StartsAt > fixture.Clock.Now);
        }
        Assert.True(result.Window.EndsAt > fixture.Clock.Now);
    }

    [Fact]
    public async Task ReinforcementAndPrimeTransitionReopenWithoutRerollOrOfflineScoring()
    {
        using SovereigntyCaptureFixture fixture = new();
        long defender = fixture.Fit();
        long attacker = fixture.Fit(pilot: SovereigntyCaptureFixture.OtherPilotId);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 500);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 500, pilot: SovereigntyCaptureFixture.OtherPilotId);
        long hub = Claim(fixture, defender);
        fixture.Entosis.SetPrimeHour(SovereigntyCaptureFixture.PilotId, 6);
        var prime = fixture.Entosis.PrimeTime(SovereigntyCaptureFixture.PilotId);
        Assert.Equal(18, prime.CurrentHour);
        Assert.Equal(6, prime.NewHour);
        Reinforce(fixture, attacker, hub);
        long at = fixture.Entosis.Hub(SovereigntyCaptureFixture.SystemId)!.Conflict!.CampaignAt!.Value;
        long attackingShip = fixture.Ship(SovereigntyCaptureFixture.OtherPilotId);
        await fixture.Live.FlushAsync();
        fixture.World.Services.Dispose();
        fixture.Clock.AdvanceWallTime(TimeSpan.FromHours(1));
        using var services = Eden.Server.ServerServices.Build(new(fixture.World.Path), fixture.Clock, liveWorld: true);
        var entosis = services.GetRequiredService<IPilotEntosis>();
        Assert.Equal(at, entosis.Hub(SovereigntyCaptureFixture.SystemId)!.Conflict!.CampaignAt);
        Assert.Equal(prime, entosis.PrimeTime(SovereigntyCaptureFixture.PilotId));
        Assert.Empty(entosis.CommandNodes(SovereigntyCaptureFixture.SystemId));
        Assert.Throws<InvalidDataException>(() =>
            entosis.Activate(SovereigntyCaptureFixture.OtherPilotId, attackingShip, attacker, hub, 10, fixture.Clock.Now)
        );
    }

    [Fact]
    public async Task ActiveNodeCheckpointKeepsGenerationAndRestartStopsAttackerScoring()
    {
        using SovereigntyCaptureFixture fixture = new();
        long defender = fixture.Fit();
        long attacker = fixture.Fit(pilot: SovereigntyCaptureFixture.OtherPilotId);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 500);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 500, pilot: SovereigntyCaptureFixture.OtherPilotId);
        long hub = Claim(fixture, defender);
        Reinforce(fixture, attacker, hub);
        long at = fixture.Entosis.Hub(SovereigntyCaptureFixture.SystemId)!.Conflict!.CampaignAt!.Value;
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(at - fixture.Clock.Now));
        fixture.Entosis.AdvanceAll();
        var node = Nodes(fixture)[0];
        fixture.Position(new(node.X + 1000, node.Y, node.Z), SovereigntyCaptureFixture.OtherPilotId, node.SystemId);
        fixture.Lock(node.Id, SovereigntyCaptureFixture.OtherPilotId);
        long ship = fixture.Ship(SovereigntyCaptureFixture.OtherPilotId);
        fixture.Entosis.Activate(SovereigntyCaptureFixture.OtherPilotId, ship, attacker, node.Id, 10, fixture.Clock.Now);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(2));
        fixture.Entosis.Renew(SovereigntyCaptureFixture.OtherPilotId, attacker, fixture.Clock.Now);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(60));
        fixture.Entosis.AdvanceAll();
        double score = Nodes(fixture).Single(row => row.Id == node.Id).Value;
        Assert.True(score < 0);
        using (var captured = Assert.IsType<Eden.World.Runtime.WorldSnapshot>(fixture.Live.CaptureSnapshot()))
        {
            fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(10));
            fixture.Entosis.AdvanceAll();
            captured.Project();
            using WorldDbContext image = new(captured.Database);
            Assert.Equal(score, image.Set<SavedSovereigntyNode>().Find(node.Id)!.Value);
            Assert.Equal(60, image.Set<SavedSovereigntyConflict>().Find(SovereigntyCaptureFixture.SystemId)!.DefenderPoints);
        }
        double saved = Nodes(fixture).Single(row => row.Id == node.Id).Value;
        await fixture.Live.FlushAsync();
        fixture.World.Services.Dispose();
        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        using var services = Eden.Server.ServerServices.Build(new(fixture.World.Path), fixture.Clock, liveWorld: true);
        var entosis = services.GetRequiredService<IPilotEntosis>();
        entosis.AdvanceAll();
        var live = services.GetRequiredService<Eden.World.Runtime.LiveWorld>();
        double restored = live.Economy.Inspect(world => world.Set<SavedSovereigntyNode>().Find(node.Id)!.Value);
        Assert.True(restored > saved);
        Assert.True(entosis.TravelLocked(ship, fixture.Clock.Now));
        Assert.Equal(60, entosis.Hub(SovereigntyCaptureFixture.SystemId)!.Conflict!.DefenderPoints);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(30));
        entosis.AdvanceAll();
        long[] ids = live.Economy.Inspect(world => world.Set<SavedSovereigntyNode>().Select(row => row.Id).ToArray());
        Assert.True(ids.Max() > node.Id);
        Assert.Equal(ids.Length, ids.Distinct().Count());
    }

    [Fact]
    public void ConcurrentConstellationCampaignsKeepSeparateScoresAndRespectNodeCaps()
    {
        using SovereigntyCaptureFixture fixture = new();
        long defender = fixture.Fit();
        long attacker = fixture.Fit(pilot: SovereigntyCaptureFixture.OtherPilotId);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 500);
        fixture.Grant(SovereigntyCaptureFixture.Strontium, 500, pilot: SovereigntyCaptureFixture.OtherPilotId);
        long hub = Claim(fixture, defender);
        Reinforce(fixture, attacker, hub);
        long at = fixture.Entosis.Hub(SovereigntyCaptureFixture.SystemId)!.Conflict!.CampaignAt!.Value;
        using (var action = fixture.Live.Economy.Begin(Eden.World.Storage.TransactionParticipants.None))
        {
            using Eden.World.Catalog.CatalogDbContext catalog = new(new WorldDatabase(fixture.World.Path).CatalogPath);
            foreach (
                int system in catalog
                    .Definitions.Systems.Values.Where(row =>
                        row.ConstellationId == 20000583 && row.Id != SovereigntyCaptureFixture.SystemId
                    )
                    .Select(row => row.Id)
            )
            {
                long id = Eden.World.Inventory.InventoryPersistence.NextId(action);
                action.Add(
                    new SavedStructure
                    {
                        Id = id,
                        TypeId = EntosisRules.HubTypeId,
                        CorporationId = fixture.CorporationId,
                        SystemId = system,
                        State = StructureState.ShieldVulnerable,
                    }
                );
                action.Add(
                    new SavedSovereigntyHub
                    {
                        SystemId = system,
                        HubId = id,
                        CaptureDuration = TimeSpan.FromSeconds(595).Ticks,
                        UpdatedAt = fixture.Clock.Now,
                    }
                );
                action.Add(
                    new SavedSovereigntyClaim
                    {
                        SystemId = system,
                        HubId = id,
                        CorporationId = fixture.CorporationId,
                        AllianceId = fixture.AllianceId,
                        ClaimedAt = fixture.Clock.Now,
                    }
                );
                action.Add(
                    new SavedSovereigntyConflict
                    {
                        SystemId = system,
                        HubId = id,
                        ConstellationId = 20000583,
                        DefenderAllianceId = fixture.AllianceId,
                        Phase = SovereigntyPhase.Reinforced,
                        DefenderPoints = 60,
                        CampaignAt = at,
                        UpdatedAt = fixture.Clock.Now,
                    }
                );
            }
            action.Commit();
        }
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(at - fixture.Clock.Now));
        fixture.Entosis.AdvanceAll();
        var nodes = Nodes(fixture);
        Assert.Equal(20, nodes.Length);
        Assert.All(nodes.GroupBy(row => row.SystemId), group => Assert.True(group.Count() <= 5));
        var chosen = nodes[0];
        CaptureNode(fixture, attacker, chosen, SovereigntyCaptureFixture.OtherPilotId);
        fixture.Live.Economy.Inspect(world =>
        {
            Assert.Equal(53, world.Set<SavedSovereigntyConflict>().Find(chosen.SourceSystemId)!.DefenderPoints);
            Assert.All(
                world.Set<SavedSovereigntyConflict>().Where(row => row.SystemId != chosen.SourceSystemId),
                row => Assert.Equal(60, row.DefenderPoints)
            );
            return true;
        });
        Assert.Equal(20, Nodes(fixture).Length);
    }

    internal static long Claim(SovereigntyCaptureFixture fixture, long module)
    {
        long hub = fixture.Deploy();
        fixture.Lock(hub);
        fixture.Entosis.Activate(SovereigntyCaptureFixture.PilotId, fixture.Ship(), module, hub, 10, fixture.Clock.Now);
        for (int cycle = 0; cycle < 6; cycle++)
        {
            fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(2));
            fixture.Entosis.Renew(SovereigntyCaptureFixture.PilotId, module, fixture.Clock.Now);
        }
        Assert.NotNull(fixture.Claims.Read(SovereigntyCaptureFixture.SystemId));
        return hub;
    }

    internal static void Reinforce(SovereigntyCaptureFixture fixture, long module, long hub)
    {
        fixture.Position(new(2_000_070_000, 0, 0), SovereigntyCaptureFixture.OtherPilotId);
        fixture.Lock(hub, SovereigntyCaptureFixture.OtherPilotId);
        fixture.Entosis.Activate(
            SovereigntyCaptureFixture.OtherPilotId,
            fixture.Ship(SovereigntyCaptureFixture.OtherPilotId),
            module,
            hub,
            40,
            fixture.Clock.Now
        );
        for (
            int cycle = 0;
            cycle < 40 && fixture.Entosis.Hub(SovereigntyCaptureFixture.SystemId)!.Conflict!.Phase == SovereigntyPhase.Secure;
            cycle++
        )
        {
            fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(2));
            fixture.Entosis.Renew(SovereigntyCaptureFixture.OtherPilotId, module, fixture.Clock.Now);
        }
        Assert.Equal(SovereigntyPhase.Reinforced, fixture.Entosis.Hub(SovereigntyCaptureFixture.SystemId)!.Conflict!.Phase);
    }

    internal static SavedSovereigntyNode[] Nodes(SovereigntyCaptureFixture fixture) =>
        fixture.Live.Economy.Inspect(world => world.Set<SavedSovereigntyNode>().OrderBy(row => row.Id).ToArray());

    internal static void CaptureNode(SovereigntyCaptureFixture fixture, long module, SavedSovereigntyNode node, long pilot)
    {
        // A completed node's last paid cycle remains reserved before the next target.
        var previous = fixture.Entosis.Cycles(pilot).FirstOrDefault(row => row.ModuleId == module);
        if (previous is not null && previous.EndsAt > fixture.Clock.Now)
        {
            fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(previous.EndsAt - fixture.Clock.Now));
        }
        fixture.Entosis.Renew(pilot, module, fixture.Clock.Now);
        fixture.Position(new(node.X + 1000, node.Y, node.Z), pilot, node.SystemId);
        fixture.Lock(node.Id, pilot);
        fixture.Entosis.Activate(pilot, fixture.Ship(pilot), module, node.Id, 40, fixture.Clock.Now);
        for (int cycle = 0; cycle < 40 && Nodes(fixture).Any(row => row.Id == node.Id); cycle++)
        {
            fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(2));
            fixture.Entosis.Renew(pilot, module, fixture.Clock.Now);
        }
        Assert.DoesNotContain(Nodes(fixture), row => row.Id == node.Id);
    }
}
