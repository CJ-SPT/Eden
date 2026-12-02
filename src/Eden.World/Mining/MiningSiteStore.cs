using Eden.Data.Catalog.Mining;
using Eden.Data.World.Mining;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Exploration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Mining;

internal sealed record MiningSiteView(long Deadline, IReadOnlyList<CombatAnomaly> Sites);

[Injectable(InjectionType.Singleton)]
internal sealed partial class MiningSiteStore(WorldDatabase database, Eden.Gameplay.Sovereignty.ISovereigntyResources? sovereignty = null)
    : IMiningSites
{
    // Keep resource sites apart from combat placements and vary replacement fields.
    private const int GasPlacement = 25;
    private const int IcePlacement = 26;
    private const int OrePlacement = 27;
    private const int ShatteredDebrisPlacement = 31;
    private const int PhasedFieldPlacement = 37;
    private const int PlacementSteps = 97;
    private const double PlacementScale = 100;

    public IReadOnlyList<CombatAnomaly> Signatures(int systemId, long now)
    {
        var gas = Get(systemId, now, MiningFamily.Gas);
        var phased = Get(systemId, now, MiningFamily.Phased);
        return phased.Count == 0 ? gas : [.. gas, .. phased];
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<
        int,
        (
            IReadOnlyList<CombatAnomaly> Ice,
            IReadOnlyList<CombatAnomaly> Ore,
            IReadOnlyList<CombatAnomaly> Sovereignty,
            IReadOnlyList<CombatAnomaly> Bulwark,
            IReadOnlyList<CombatAnomaly> Combined
        )
    > _combined = new();

    public IReadOnlyList<CombatAnomaly> Anomalies(int systemId, long now)
    {
        sovereignty?.AdvanceSites(systemId);
        var ice = Get(systemId, now, MiningFamily.Ice);
        var ore = Get(systemId, now, MiningFamily.Ore);
        var sovereigntyOres = SovereigntyOres(systemId, now);
        var bulwark = BulwarkAnomalies(systemId, now);
        if (ore.Count == 0 && sovereigntyOres.Count == 0 && bulwark.Count == 0)
        {
            return ice;
        }
        if (
            _combined.TryGetValue(systemId, out var cached)
            && ReferenceEquals(cached.Ice, ice)
            && ReferenceEquals(cached.Ore, ore)
            && ReferenceEquals(cached.Sovereignty, sovereigntyOres)
            && ReferenceEquals(cached.Bulwark, bulwark)
        )
        {
            return cached.Combined;
        }
        CombatAnomaly[] result = [.. ice, .. ore, .. sovereigntyOres, .. bulwark];
        _combined[systemId] = (ice, ore, sovereigntyOres, bulwark, result);
        return result;
    }

    private IReadOnlyList<CombatAnomaly> Get(int systemId, long now, MiningFamily family)
    {
        return LiveWorld.Execute(database.Path, systemId, () => GetOwned(systemId, now, family), nameof(Get));
    }

    private IReadOnlyList<CombatAnomaly> GetOwned(int systemId, long now, MiningFamily family)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            return (
                LiveReadModels
                    .Find(database.Path)
                    ?.MiningSites(systemId, family, database.Catalog.Identity.Generation, now, () => Read(systemId, now, family))
                ?? Read(systemId, now, family)
            ).Sites;
        }
    }

    private MiningSiteView Read(int systemId, long now, MiningFamily family) => ReadSites(systemId, now, family, database);

    internal static void EnsureIce(EconomyTransaction world, CatalogDbContext catalog, int systemId, long now) =>
        ReadSites(systemId, now, MiningFamily.Ice, null, world, catalog);

    private static MiningSiteView ReadSites(
        int systemId,
        long now,
        MiningFamily family,
        WorldDatabase? database,
        EconomyTransaction? resident = null,
        CatalogDbContext? existingCatalog = null
    )
    {
        using var opened = database is null ? null : new CatalogDbContext(database.CatalogPath);
        var catalog = existingCatalog ?? opened!;
        int wormholeClass = WormholeRules.IsWormholeSystem(systemId)
            ? (int)(catalog.Read(CatalogData.Client.Systems, (long)systemId)?.WormholeClassID ?? 0)
            : 0;
        var eligible = MiningSiteCatalog.Eligible(catalog, systemId, wormholeClass, family).ToArray();
        if (eligible.Length == 0 || catalog.CelestialsInSystem(systemId).OrderBy(c => c.Id).FirstOrDefault() is not { } anchor)
        {
            return new(long.MaxValue, []);
        }
        if (
            wormholeClass > 0
            && database is not null
            && LiveWorld.Find(database.Path) is null
            && eligible.Any(e => e.Guarded || SleeperSiteCatalog.Read(catalog).Any(s => s.DungeonId == e.DungeonId))
        )
        {
            throw new InvalidOperationException("Guarded mining sites require the resident world.");
        }
        using var transaction = database is null ? null : new WorldActionScope(database, new(systems: [systemId]));
        var world = resident ?? transaction!.World;
        var latest = world
            .Filter<SavedMiningSite>(s => s.SystemId == systemId && s.Family == family)
            .AsEnumerable()
            .Where(s => MiningSiteCatalog.Find(s.DungeonId) is not null)
            .GroupBy(s => MiningSiteCatalog.SlotDungeon(s.DungeonId))
            .ToDictionary(group => group.Key, group => group.MaxBy(site => site.Id)!.Id);
        var slots = eligible
            .GroupBy(s => MiningSiteCatalog.SlotDungeon(s.DungeonId))
            .Select(group =>
                ReadSlot(
                    world,
                    catalog,
                    systemId,
                    now,
                    family,
                    wormholeClass,
                    new(anchor.X, anchor.Y, anchor.Z),
                    group.ToArray(),
                    latest.GetValueOrDefault(group.Key)
                )
            )
            .ToArray();
        transaction?.Commit();
        return slots.Length == 1 ? slots[0] : new(slots.Min(slot => slot.Deadline), slots.SelectMany(slot => slot.Sites).ToArray());
    }

    private static MiningSiteView ReadSlot(
        WorldAction world,
        CatalogDbContext catalog,
        int systemId,
        long now,
        MiningFamily family,
        int wormholeClass,
        SpacePosition anchor,
        MiningSiteDefinition[] eligible,
        long siteId
    )
    {
        var site = world.Set<SavedMiningSite>().Find(siteId);
        if (site is not null && site.ExpiresAt <= now && site.ReplaceAt is null)
        {
            Retire(world, site, site.ExpiresAt);
        }
        if (site is null || site.ReplaceAt <= now)
        {
            long id = Math.Max(MiningSiteRules.FirstSiteId, (world.Filter<SavedMiningSite>(_ => true).Max(s => (long?)s.Id) ?? 0) + 1);
            int prior = site is not null ? Array.FindIndex(eligible, definition => definition.DungeonId == site.DungeonId) : -1;
            long next = prior >= 0 ? prior + 1 : id - MiningSiteRules.FirstSiteId + systemId;
            var definition = eligible[(int)(next % eligible.Length)];
            double offset =
                CombatAnomalyRules.PlacementOffset
                * (
                    family switch
                    {
                        MiningFamily.Gas => GasPlacement,
                        MiningFamily.Ice => IcePlacement + (id - MiningSiteRules.FirstSiteId) % PlacementSteps / PlacementScale,
                        MiningFamily.Phased => PhasedFieldPlacement,
                        _ => (definition.DungeonId == MiningSiteCatalog.ShatteredDebrisDungeon ? ShatteredDebrisPlacement : OrePlacement)
                            + (id - MiningSiteRules.FirstSiteId) % PlacementSteps / PlacementScale,
                    }
                );
            site = new()
            {
                Id = id,
                SystemId = systemId,
                Family = family,
                DungeonId = definition.DungeonId,
                X = anchor.X + offset,
                Y = anchor.Y - offset,
                Z = anchor.Z + offset,
                ExpiresAt = family == MiningFamily.Ice && !definition.Guarded ? long.MaxValue : checked(now + MiningSiteRules.Lifetime),
            };
            world.Add(site);
            CreateDeposits(world, site, definition);
        }
        if (site.ReplaceAt is long replacement)
        {
            return new(replacement, []);
        }
        var profile = MiningSiteCatalog.Find(site.DungeonId)!;
        long deadline = site.ExpiresAt;
        IReadOnlyList<StaticSpaceObject> scenery = [];
        int factionId = 0;
        bool started = true;
        if (
            wormholeClass > 0
            && (profile.Guarded || profile.WormholeClasses is not null)
            && SleeperSiteCatalog.Read(catalog).FirstOrDefault(s => s.DungeonId == site.DungeonId) is { } sleeper
        )
        {
            var encounter = CombatAnomalyStore.EnsureGuarded(
                world,
                catalog,
                site.Id,
                systemId,
                site.DungeonId,
                new(site.X, site.Y, site.Z)
            );
            deadline = Math.Min(deadline, CombatAnomalyStore.AdvanceGuarded(world, catalog, site.Id, now));
            scenery = CombatAnomalyStore.GuardedObjects(encounter, sleeper);
            factionId = SleeperRules.FactionId;
            started = world.Set<Eden.Data.World.Exploration.SavedSleeperSite>().Find(encounter.Id)!.ActivatedAt.HasValue;
        }
        else if (
            world is EconomyTransaction
            && world.Settings.NpcPopulation.Pirates
            && family == MiningFamily.Gas
            && profile.Guarded
            && MiningGasGuardCatalog.Find(catalog, site.DungeonId) is { } guards
        )
        {
            var encounter = CombatAnomalyStore.EnsureGuarded(world, site.Id, systemId, guards, new(site.X, site.Y, site.Z));
            deadline = Math.Min(deadline, CombatAnomalyStore.AdvanceGuarded(world, catalog, site.Id, now));
            factionId = (int)guards.Faction;
            started = world.Set<Eden.Data.World.Exploration.SavedSleeperSite>().Find(encounter.Id)!.ActivatedAt.HasValue;
        }
        bool phased = family == MiningFamily.Phased;
        var contact = new CombatAnomaly(
            site.Id,
            ScannerTargetIds.FromMiningSequence(site.Id - MiningSiteRules.FirstSiteId),
            systemId,
            site.DungeonId,
            profile.NameId,
            profile.Difficulty,
            new(site.X, site.Y, site.Z),
            started,
            scenery,
            FactionId: factionId,
            IsSignature: family == MiningFamily.Gas || phased,
            Mining: phased ? MiningFamily.Ore : site.Family
        )
        {
            ArchetypeId = phased ? PhasedMiningRules.Archetype : null,
        };
        return new(deadline, [contact]);
    }

    private static void CreateDeposits(WorldAction world, SavedMiningSite site, MiningSiteDefinition definition)
    {
        for (int index = 0; index < definition.Deposits.Count; index++)
        {
            var deposit = definition.Deposits[index];
            long id = checked(
                MiningSiteRules.FirstDepositId + (site.Id - MiningSiteRules.FirstSiteId) * MiningSiteRules.DepositsPerSite + index
            );
            if (!MiningSiteRules.IsDeposit(id))
            {
                throw new InvalidDataException("The mining deposit identifier range is exhausted.");
            }
            var position = new SpacePosition(site.X, site.Y, site.Z) + deposit.Position;
            world.Add(
                new WorldAsteroid
                {
                    Id = id,
                    SystemId = site.SystemId,
                    TypeId = deposit.TypeId,
                    Quantity = deposit.Quantity,
                    X = position.X,
                    Y = position.Y,
                    Z = position.Z,
                    Radius = deposit.Radius,
                }
            );
            world.Add(new SavedMiningDeposit { Id = id, SiteId = site.Id });
        }
    }

    internal static void Collected(WorldDbContext world, long depositId, long now) => Collected(new SqlWorldAction(world), depositId, now);
}
