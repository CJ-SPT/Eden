using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;
using Eden.World.Exploration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed partial class HackingWorldTests
{
    [Fact]
    public async Task SleeperCacheStagesHazardAndAnalyzerLootSurviveCheckpoint()
    {
        using var f = Prepare();
        PassiveCatalogFixture.LoadRareExploration(f.CatalogPath);
        long data = f.Fit(22175);
        long relic = f.Fit(22177);
        long ship = f.ShipId;
        int system = CombatAnomalyRules.SystemId;
        SeekRareDay(f.Clock, system, RareExplorationKind.SleeperCache, roll => RareExplorationRules.CacheTier(roll, 0) == 0);
        var store = Reopen(f);
        var database = new WorldDatabase(f.Db.Path);
        long siteId;
        long depotId;
        using (LiveWorld live = new(database, f.Clock, _ => { }))
        {
            var site = Assert.Single(store.Signatures(system, f.Clock.Now), s => s.DungeonId == RareExplorationRules.LimitedSleeperCache);
            siteId = site.Id;
            var generator = Assert.Single(site.Objects);
            f.Db.Store.SetPosition(ship, generator.Position, system);
            long hidden = generator.Id + 1;
            Assert.Throws<InvalidDataException>(() => store.Begin(f.PilotId, data, hidden, new HashSet<long> { hidden }, f.Clock.Now));
            WinResident(store, live, f.PilotId, data, generator.Id, f.Clock.Now);

            var opened = Assert.Single(store.Signatures(system, f.Clock.Now), s => s.Id == siteId);
            Assert.Equal(4, opened.Objects.Count);
            var shutdown = opened.Objects.Single(body => body.Id == hidden);
            var depot = opened.Objects.First(body => body.Id > hidden);
            depotId = depot.Id;
            f.Db.Store.SetPosition(ship, shutdown.Position, system);
            var health = f.Db.Services.GetRequiredService<IPilotHealth>();
            long deadline = f.Clock.Now + RareExplorationRules.AlarmDelay;
            var safe = health.Read(f.PilotId, f.Clock.Now).Remaining.Shield;
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - f.Clock.Now - 1));
            store.Signatures(system, f.Clock.Now);
            Assert.Equal(safe, health.Read(f.PilotId, f.Clock.Now).Remaining.Shield);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            store.Signatures(system, f.Clock.Now);
            Assert.True(health.Read(f.PilotId, f.Clock.Now).Remaining.Shield < safe);
            WinResident(store, live, f.PilotId, data, shutdown.Id, f.Clock.Now);
            Assert.Null(live.Economy.Inspect(world => world.Set<SavedExplorationSite>().Find(siteId)!.ResponseAt));
            f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(15));
            f.Db.Store.SetPosition(ship, depot.Position, system);
            Assert.Throws<InvalidDataException>(() => store.Begin(f.PilotId, data, depotId, new HashSet<long> { depotId }, f.Clock.Now));
            WinResident(store, live, f.PilotId, relic, depotId, f.Clock.Now);
            await live.FlushAsync();
        }
        using LiveWorld reopened = new(database, f.Clock, _ => { });
        store = Reopen(f);
        var restored = Assert.Single(store.Signatures(system, f.Clock.Now), s => s.Id == siteId);
        Assert.Contains(restored.Objects, body => body.Id == depotId && body.HackingState == 2);
        Assert.Contains(store.Read(f.PilotId, depotId, f.Clock.Now).Items, item => item.TypeId is >= 30744 and <= 30747);
        Assert.Throws<InvalidDataException>(() => store.Begin(f.PilotId, relic, depotId, new HashSet<long> { depotId }, f.Clock.Now));
    }

    [Theory]
    [InlineData(-0.5, NpcRegion.Oasa, RareExplorationKind.DroneResearch)]
    [InlineData(0.2, NpcRegion.TheForge, RareExplorationKind.AegisVault)]
    [InlineData(0.2, NpcRegion.TheForge, RareExplorationKind.ChemicalLab)]
    public void ResearchFailureReleasesOneResidentResponseAndRecoverableRewards(double security, NpcRegion region, RareExplorationKind kind)
    {
        using var f = Prepare();
        PassiveCatalogFixture.LoadRareExploration(f.CatalogPath);
        int system = CombatAnomalyRules.SystemId;
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            if (catalog.Set<Region>().Find((int)region) is null)
            {
                catalog.Add(new Region { Id = (int)region, Name = region.ToString() });
            }
            catalog.Set<SolarSystem>().AsTracking().Include(s => s.Constellation).Single(s => s.Id == system).Constellation.RegionId =
                (int)region;
            catalog.SaveChanges();
            string source = JsonSerializer.Serialize(new { securityStatus = security });
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems',{system.ToString()},{source})");
        }
        long module = f.Fit(22175);
        long ship = f.ShipId;
        var store = Reopen(f);
        SeekRareDay(f.Clock, system, kind);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var site = Assert.Single(
            store.Signatures(system, f.Clock.Now),
            candidate => live.Economy.Inspect(world => world.Set<SavedExplorationSite>().Find(candidate.Id)?.SovereigntySlot == (int)kind)
        );
        using CatalogDbContext definitions = new(f.CatalogPath);
        var rare = RareExplorationCatalog.Read(definitions);
        Assert.Equal(20, rare.Length);
        var profile = rare.Single(definition => definition.DungeonId == site.DungeonId);
        int type =
            kind == RareExplorationKind.AegisVault
                ? profile.Containers[0].TypeId
                : profile.Containers.MaxBy(container => container.Difficulty)!.TypeId;
        var target = site.Objects.First(body => body.TypeId == type);
        f.Db.Store.SetPosition(ship, target.Position, system);
        store.Begin(f.PilotId, module, target.Id, new HashSet<long> { target.Id }, f.Clock.Now);
        store.Cancel(f.PilotId, f.Clock.Now);
        store.Cancel(f.PilotId, f.Clock.Now);
        var health = f.Db.Services.GetRequiredService<IPilotHealth>();
        double shield = health.Read(f.PilotId, f.Clock.Now).Remaining.Shield;
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(RareExplorationRules.AlarmDelay));
        store.Signatures(system, f.Clock.Now);
        store.Signatures(system, f.Clock.Now);
        if (kind == RareExplorationKind.ChemicalLab)
        {
            Assert.True(health.Read(f.PilotId, f.Clock.Now).Remaining.Shield < shield);
            Assert.Null(live.Economy.Inspect(world => world.Set<SavedExplorationSite>().Find(site.Id)!.ResponseAt));
            WinResident(store, live, f.PilotId, module, target.Id, f.Clock.Now);
            var loot = store.Read(f.PilotId, target.Id, f.Clock.Now).Items;
            Assert.Contains(loot, item => item.TypeId == 25309 && item.Singleton);
            var formula = Assert.Single(loot, item => item.TypeId is >= 46219 and <= 46251);
            var recipe = definitions.Require(CatalogData.Client.Blueprints, formula.TypeId.ToString()).Activities!.Reaction!;
            int material = checked((int)Assert.Single(recipe.Products!.Value).TypeID!.Value);
            Assert.Contains(
                loot,
                item =>
                    item.Singleton
                    && definitions
                        .Require(CatalogData.Client.Blueprints, item.TypeId.ToString())
                        .Activities!.Manufacturing!.Materials!.Value.Any(input => input.TypeID == material)
            );
            return;
        }
        Assert.Equal(3, live.Economy.Inspect(world => world.Filter<WorldNpc>(npc => npc.EncounterId == site.Id).Count()));
        WinResident(store, live, f.PilotId, module, target.Id, f.Clock.Now);
        if (kind == RareExplorationKind.AegisVault)
        {
            target = store.Signatures(system, f.Clock.Now).Single(candidate => candidate.Id == site.Id).Objects.MaxBy(body => body.TypeId)!;
            f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(10));
            f.Db.Store.SetPosition(ship, target.Position, system);
            WinResident(store, live, f.PilotId, module, target.Id, f.Clock.Now);
            Assert.Contains(store.Read(f.PilotId, target.Id, f.Clock.Now).Items, item => item.TypeId == 57450);
        }
        else
        {
            var blueprint = Assert.Single(store.Read(f.PilotId, target.Id, f.Clock.Now).Items, item => item.Singleton);
            Assert.Equal(1, live.Economy.Inspect(world => world.Set<OwnedItem>().Find(blueprint.Id)!.BlueprintRuns));
        }
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(RareExplorationRules.DefenderLifetime));
        store.Signatures(system, f.Clock.Now);
        Assert.Equal(
            3,
            live.Economy.Inspect(world => world.Filter<WorldNpc>(npc => npc.EncounterId == site.Id && npc.RetiredAt != null).Count())
        );
    }

    private static void WinResident(PirateExplorationStore store, LiveWorld live, long pilot, long module, long container, long now)
    {
        var contact = store.Begin(pilot, module, container, new HashSet<long> { container }, now);
        using (var world = live.Economy.Begin())
        {
            world.Set<SavedHackingAttempt>().Find(pilot)!.ContactJson = JsonSerializer.Serialize(contact with { Board = WinningBoard() });
            world.Commit();
        }
        Assert.Equal(HackingOutcome.Won, store.Act(pilot, new(HackingActionKind.Click, new(1, 0)), now).Current.Outcome);
    }

    private static void SeekRareDay(TestClock clock, int system, RareExplorationKind kind, Func<uint, bool>? pick = null)
    {
        clock.AdvanceWallTime(TimeSpan.FromDays(1) - clock.UtcNow.TimeOfDay + TimeSpan.FromHours(12));
        for (int day = 0; day < 1024; day++)
        {
            uint roll = RareExplorationRules.PlacementRoll(system, clock.Now, kind);
            if (RareExplorationRules.Eligible(roll, kind) && (pick?.Invoke(roll) ?? true))
            {
                return;
            }
            clock.AdvanceWallTime(TimeSpan.FromDays(1));
        }
        throw new InvalidOperationException("No eligible exploration day in the replay interval.");
    }
}
