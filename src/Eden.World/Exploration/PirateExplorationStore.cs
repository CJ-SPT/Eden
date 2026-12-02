using System.Collections.Concurrent;
using System.Security.Cryptography;
using Eden.Data.Catalog.Exploration;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.FactionWarfare;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Exploration;

[Injectable(InjectionType.Singleton)]
internal sealed partial class PirateExplorationStore(
    WorldDatabase database,
    SqliteWorld lookup,
    PilotLossSettlement losses,
    IPilotDamageEvents damageEvents,
    Eden.Gameplay.Sovereignty.ISovereigntyResources? sovereignty = null
) : IPirateExploration, IPilotHacking
{
    private sealed record View(
        long Catalog,
        long Deadline,
        bool Enabled,
        IReadOnlyList<CombatAnomaly> Sites,
        long Version = 0,
        long SovereigntyVersion = 0,
        MilitiaFaction? OperationOccupier = null
    );

    private readonly ConcurrentDictionary<int, View> _views = [];

    public GhostDungeonState? CurrentGhostDungeon(int systemId, SpacePosition position, long now)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Ghost dungeon state requires the resident world.");
        if (!database.Settings.NpcPopulation.Pirates)
        {
            return null;
        }
        return live.Economy.Inspect(world =>
        {
            var site = world
                .Filter<SavedExplorationSite>(site =>
                    site.SystemId == systemId && site.Kind == (int)ExplorationKind.Ghost && site.ReplaceAt == null && site.ExpiresAt > now
                )
                .FirstOrDefault(site => GhostSiteRules.IsOnGrid(position, new(site.X, site.Y, site.Z)));
            if (site is null)
            {
                return null;
            }
            using CatalogDbContext catalog = new(database.CatalogPath);
            var definition = Definition(catalog, site);
            long? end = site.ResponseSpawned && !site.Detonated ? site.ResponseAt + GhostSiteRules.VisibleCountdown : null;
            return new GhostDungeonState(site.DungeonId, definition.RoomId, site.Id, end > now ? end : null);
        });
    }

    public IReadOnlyList<CombatAnomaly> Signatures(int systemId, long now)
    {
        return LiveWorld.Execute(database.Path, systemId, () => SignaturesOwned(systemId, now), nameof(Signatures));
    }

    private IReadOnlyList<CombatAnomaly> SignaturesOwned(int systemId, long now)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            sovereignty?.AdvanceSites(systemId);
            long sovereigntyVersion = Eden.World.Sovereignty.SovereigntySites.Version(database.Path, systemId);
            var live = LiveWorld.Find(database.Path);
            MilitiaFaction? operationOccupier =
                live is not null && FactionWarzoneCatalog.Systems.ContainsKey(systemId)
                    ? live.Economy.Inspect(world =>
                        FactionWarzoneStore.System(world, systemId)
                            is { Adjacency: WarzoneAdjacency.Rearguard, PendingTransferAt: null } info
                            ? info.Occupier
                            : (MilitiaFaction?)null
                    )
                    : null;
            long generation = database.Catalog.Identity.Generation;
            bool enabled = database.Settings.NpcPopulation.Pirates;
            long version = WormholeRules.IsWormholeSystem(systemId) ? CombatAnomalyStore.ResidentVersion(database.Path, systemId) : 0;
            if (
                _views.TryGetValue(systemId, out var view)
                && view.Catalog == generation
                && view.Enabled == enabled
                && view.Version == version
                && view.SovereigntyVersion == sovereigntyVersion
                && view.OperationOccupier == operationOccupier
                && now < view.Deadline
            )
            {
                return view.Sites;
            }
            using CatalogDbContext catalog = new(database.CatalogPath);
            var system = catalog.FindSystem(systemId);
            var faction = system is null ? null : NpcRegions.Pirates(system.RegionId);
            bool wormhole = WormholeRules.IsWormholeSystem(systemId);
            bool ordinary = enabled && (faction is not null || wormhole);
            bool warzone = live is not null && FactionWarzoneCatalog.Systems.ContainsKey(systemId);
            var rare =
                enabled && live is not null && !wormhole && system is not null && system.RegionId != HomeStationRules.PochvenRegion
                    ? RareExplorationCatalog.Read(catalog)
                    : [];
            if (system is null || !ordinary && !warzone && rare.IsEmpty)
            {
                _views[systemId] = new(generation, long.MaxValue, enabled, [], version, sovereigntyVersion);
                return _views[systemId].Sites;
            }
            int wormholeClass = wormhole ? (int)(catalog.Read(CatalogData.Client.Systems, (long)systemId)?.WormholeClassID ?? 0) : 0;
            var sleeperClasses = SleeperRules.SiteClasses(wormholeClass);
            var sleepers = sleeperClasses is { } classes
                ? SleeperSiteCatalog.Exploration(catalog).Where(site => classes.Contains(site.WormholeClass)).ToArray()
                : [];
            if (sleepers.Length > 0 && live is null)
            {
                throw new InvalidOperationException("Guarded wormhole exploration requires the resident world.");
            }
            using WorldActionScope transaction = new(database, select: world => ExplorationParticipants(world, systemId, now));
            var world = transaction.World;
            double security = catalog.Read(CatalogData.Client.Systems, (long)systemId)?.SecurityStatus ?? 0.7;
            int band =
                security >= 0.45 ? 0
                : security > 0 ? 1
                : 2;
            List<CombatAnomaly> sites = [];
            long deadline = long.MaxValue;
            int explorationTier = Eden.World.Sovereignty.SovereigntySites.Read(world, catalog, systemId).Exploration;
            foreach (var kind in ordinary ? Enum.GetValues<ExplorationKind>() : [])
            {
                if (wormhole && kind != ExplorationKind.Ghost && sleeperClasses is null)
                {
                    continue;
                }
                int existingSlots = 0;
                if (world is EconomyTransaction)
                {
                    // Positive slot buckets are small even when the base site's archive is large.
                    for (
                        int candidate = 1;
                        candidate <= Eden.Gameplay.Sovereignty.SovereigntyResourceRules.MaximumDetectionTier;
                        candidate++
                    )
                    {
                        if (
                            world
                                .Filter<SavedExplorationSite>(site =>
                                    site.SovereigntySlot == candidate && site.SystemId == systemId && site.Kind == (int)kind
                                )
                                .Any()
                        )
                        {
                            existingSlots = candidate;
                        }
                    }
                }
                int slots = wormhole || kind == ExplorationKind.Ghost ? 0 : Math.Max(explorationTier, existingSlots);
                for (int sovereigntySlot = 0; sovereigntySlot <= slots; sovereigntySlot++)
                {
                    var candidatesForSlot = world.Filter<SavedExplorationSite>(site =>
                        site.SystemId == systemId && site.Kind == (int)kind && site.SovereigntySlot >= 0
                    );
                    if (slots > 0)
                    {
                        candidatesForSlot = candidatesForSlot.Where(site => site.SovereigntySlot == sovereigntySlot);
                    }
                    long? siteId = candidatesForSlot.Select(site => (long?)site.Id).OrderByDescending(id => id).FirstOrDefault();
                    var row = siteId is long selected ? world.Set<SavedExplorationSite>().Find(selected) : null;
                    if (row is not null && row.ExpiresAt <= now && row.ReplaceAt is null)
                    {
                        Retire(world, row, row.ExpiresAt);
                    }
                    if (sovereigntySlot > explorationTier && (row is null || row.ReplaceAt is not null))
                    {
                        continue;
                    }
                    if (row is null || row.ReplaceAt <= now)
                    {
                        IEnumerable<ExplorationDefinition> candidates =
                            kind == ExplorationKind.Ghost ? GhostSiteCatalog.Read(catalog)
                            : wormhole ? sleepers
                            : HackingCatalog.Sites;
                        var eligible = candidates
                            .Where(s =>
                                (wormhole || s.FactionId == (int?)faction)
                                && s.Kind == kind
                                && (
                                    (wormhole && kind != ExplorationKind.Ghost) || s.Band == (wormhole ? GhostSiteRules.WormholeBand : band)
                                )
                                && s.Containers.All(c =>
                                    catalog.FittingType(c.TypeId)?.GroupId is int group
                                    && (
                                        group
                                            == (kind == ExplorationKind.Ghost ? GhostSiteRules.ContainerGroup : HackingRules.ContainerGroup)
                                        || s.WormholeClass > 0 && group == SleeperRules.RelicContainerGroup
                                    )
                                )
                            )
                            .ToArray();
                        if (eligible.Length == 0)
                        {
                            continue;
                        }
                        long id = Math.Max(
                            HackingRules.FirstSiteId,
                            (world.Filter<SavedExplorationSite>(_ => true).Max(s => (long?)s.Id) ?? 0) + 1
                        );
                        int prior =
                            row is not null && wormhole && kind != ExplorationKind.Ghost
                                ? Array.FindIndex(eligible, candidate => candidate.DungeonId == row.DungeonId)
                                : -1;
                        var definition = eligible[(int)((prior >= 0 ? prior + 1 : id + systemId) % eligible.Length)];
                        row = CreateSite(world, catalog, systemId, sovereigntySlot, definition, id, now);
                        if (row is null)
                        {
                            continue;
                        }
                    }
                    if (row.ReplaceAt is long due)
                    {
                        deadline = Math.Min(deadline, due);
                        continue;
                    }
                    var profile = Definition(catalog, row);
                    WorldCombatAnomaly? guarded = null;
                    if (profile.WormholeClass > 0)
                    {
                        guarded = CombatAnomalyStore.EnsureGuarded(
                            world,
                            catalog,
                            row.Id,
                            systemId,
                            row.DungeonId,
                            new(row.X, row.Y, row.Z)
                        );
                        deadline = Math.Min(deadline, CombatAnomalyStore.AdvanceGuarded(world, catalog, row.Id, now));
                    }
                    if (kind == ExplorationKind.Ghost)
                    {
                        deadline = Math.Min(deadline, AdvanceGhostSite(world, catalog, row, profile, now));
                    }
                    var containers = world.Filter<SavedHackingContainer>(c => c.SiteId == row.Id).OrderBy(c => c.Index).ToArray();
                    if (profile.WormholeClass > 0)
                    {
                        RecoverExplorationHacks(world, catalog, row, containers, now);
                    }
                    if (containers.All(c => c.Destroyed || c.Hacked && c.Empty))
                    {
                        Retire(world, row, now);
                        deadline = Math.Min(deadline, row.ReplaceAt!.Value);
                        continue;
                    }
                    var beacon =
                        guarded is null || profile.WormholeClass < 5
                            ? null
                            : CombatAnomalyStore.SleeperBeacon(world, guarded, CombatAnomalyCatalog.Find(catalog, row.DungeonId)!);
                    sites.Add(SiteContact(world, catalog, row, profile, containers, guarded is { Wave: >= 0 }, beacon));
                    deadline = Math.Min(deadline, row.ExpiresAt);
                }
            }
            if (!rare.IsEmpty && world is EconomyTransaction)
            {
                ReadRareSites(world, catalog, systemId, faction, band, now, rare, sites, ref deadline);
            }
            if (warzone)
            {
                ReadOperationCenter(world, catalog, systemId, operationOccupier, now, sites, ref deadline);
            }
            transaction.Commit();
            _views[systemId] = new(generation, deadline, enabled, sites.ToArray(), version, sovereigntyVersion, operationOccupier);
            return _views[systemId].Sites;
        }
    }

    private static SavedExplorationSite? CreateSite(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        int slot,
        ExplorationDefinition definition,
        long id,
        long now
    )
    {
        var anchor = catalog.CelestialsInSystem(system).OrderBy(c => c.Id).FirstOrDefault();
        if (anchor is null)
        {
            return null;
        }
        double offset = CombatAnomalyRules.PlacementOffset * (10 + (int)definition.Kind + slot * 4);
        if (definition.RareKind is not null)
        {
            offset = CombatAnomalyRules.PlacementOffset * (30 - slot);
        }
        SavedExplorationSite row = new()
        {
            Id = id,
            SystemId = system,
            Kind = (int)definition.Kind,
            SovereigntySlot = slot,
            DungeonId = definition.DungeonId,
            X = anchor.X - offset,
            Y = anchor.Y + offset,
            Z = anchor.Z + offset,
            ExpiresAt = checked(now + (definition.WormholeClass > 0 ? SleeperRules.SiteLifetime : HackingRules.SiteLifetime)),
        };
        world.Add(row);
        for (int index = 0; index < definition.Containers.Count; index++)
        {
            if (definition.Containers[index].Optional && !SleeperRules.HasTalocan(id))
            {
                continue;
            }
            world.Add(
                new SavedHackingContainer
                {
                    Id = ContainerId(id, index),
                    SiteId = id,
                    Index = index,
                    LootSeed = RandomNumberGenerator.GetInt32(int.MaxValue),
                }
            );
        }
        world.SaveChanges();
        return row;
    }

    private static long ContainerId(long site, int index) =>
        checked(HackingRules.FirstContainerId + (site - HackingRules.FirstSiteId) * HackingRules.ContainersPerSite + index);

    private static CombatAnomaly SiteContact(
        WorldAction world,
        CatalogDbContext catalog,
        SavedExplorationSite row,
        ExplorationDefinition profile,
        IReadOnlyList<SavedHackingContainer> containers,
        bool guarded = false,
        StaticSpaceObject? sleeperBeacon = null
    )
    {
        SpacePosition origin = new(row.X, row.Y, row.Z);
        bool ghost = profile.Kind == ExplorationKind.Ghost;
        return new(
            row.Id,
            ScannerTargetIds.FromExplorationSequence(row.Id - HackingRules.FirstSiteId),
            row.SystemId,
            profile.DungeonId,
            profile.NameId,
            profile.Difficulty,
            origin,
            row.ResponseAt is not null || guarded,
            containers
                .Where(c => !c.Destroyed && Unlocked(world, row, profile.Containers[c.Index]))
                .Select(c => Object(catalog, row, c, world.Filter<SavedHackingAttempt>(a => a.ContainerId == c.Id).Any(), profile))
                .Concat(
                    profile.Scenery.Select(
                        (body, index) =>
                            body with
                            {
                                Id =
                                    GhostSiteRules.FirstSceneryId
                                    + (row.Id - HackingRules.FirstSiteId) * HackingRules.ContainersPerSite
                                    + index,
                                Position = origin + body.Position,
                            }
                    )
                )
                .Concat(sleeperBeacon is null ? [] : [sleeperBeacon])
                .ToArray(),
            profile.FactionId,
            true,
            profile.Kind,
            GhostCountdownEnd: ghost && row.ResponseSpawned && !row.Detonated ? row.ResponseAt + GhostSiteRules.VisibleCountdown : null,
            GhostRoomId: profile.RoomId
        );
    }

    private static bool Unlocked(WorldAction world, SavedExplorationSite site, ExplorationContainerDefinition definition) =>
        definition.UnlockAfter is not int prerequisite
        || world.Set<SavedHackingContainer>().Find(ContainerId(site.Id, prerequisite)) is { Hacked: true };

    private static ExplorationDefinition Definition(CatalogDbContext catalog, SavedExplorationSite site) =>
        site.SovereigntySlot == MilitiaOperationSlot
            ? MilitiaOperationCatalog.Find(catalog, site.DungeonId) ?? throw new InvalidDataException("Unknown Operation Center.")
        : RareExplorationRules.Kind(site.SovereigntySlot) is not null
            ? RareExplorationCatalog.Read(catalog).Single(d => d.DungeonId == site.DungeonId)
        : site.Kind == (int)ExplorationKind.Ghost ? GhostSiteCatalog.Find(catalog, site.DungeonId)
        : WormholeRules.IsWormholeSystem(site.SystemId)
        && SleeperSiteCatalog.Exploration(catalog).FirstOrDefault(d => d.DungeonId == site.DungeonId) is { } sleeper
            ? sleeper
        : HackingCatalog.Sites.Single(d => d.DungeonId == site.DungeonId);

    private static StaticSpaceObject Object(
        CatalogDbContext catalog,
        SavedExplorationSite site,
        SavedHackingContainer container,
        bool busy = false,
        ExplorationDefinition? profile = null
    )
    {
        var definition = (profile ?? Definition(catalog, site)).Containers[container.Index];
        var type =
            catalog.FittingType(definition.TypeId) ?? throw new InvalidDataException("The exploration container type is unavailable.");
        return new(
            container.Id,
            type.Id,
            type.GroupId,
            type.CategoryId,
            checked((int)container.OwnerId),
            new SpacePosition(site.X, site.Y, site.Z) + definition.Position,
            (float)(type.Radius ?? 0)
        )
        {
            Name = type.Name,
            Solid = false,
            IsGlobal = false,
            HackingState =
                container.Hacked ? 2
                : busy ? 1
                : 0,
            Container = new(container.OwnerId, container.Empty),
        };
    }

    private void Retire(WorldAction world, SavedExplorationSite site, long now)
    {
        site.ReplaceAt = checked(now + HackingRules.ReplacementDelay);
        RetireResponse(world, site, now);
        CombatAnomalyStore.RetireGuarded(world, site.Id, now);
        var containers = world.Filter<SavedHackingContainer>(c => c.SiteId == site.Id).ToArray();
        foreach (var container in containers)
        {
            if (
                world
                    .Filter<SavedHackingAttempt>(a => a.ContainerId == container.Id)
                    .AsEnumerable()
                    .SingleOrDefault(a => world.Entry(a).State != EntityState.Deleted) is
                { } attempt
            )
            {
                ReleaseModule(world, attempt);
                world.Remove(attempt);
            }
            world.RemoveRange(world.Filter<OwnedItem>(i => i.LocationId == container.Id).ToArray());
        }
        Invalidate(world, site.SystemId);
    }

    private void CompleteIfEmpty(WorldAction world, SavedExplorationSite site, long now)
    {
        world.SaveChanges();
        if (!world.Filter<SavedHackingContainer>(c => c.SiteId == site.Id && !c.Destroyed && (!c.Hacked || !c.Empty)).Any())
        {
            Retire(world, site, now);
        }
        Invalidate(world, site.SystemId);
    }

    private void Invalidate(WorldAction world, int system) => world.AfterCommit(() => _views.TryRemove(system, out _));
}
