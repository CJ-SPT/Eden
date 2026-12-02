using System.Text.Json;
using Eden.Data.Catalog.Exploration;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Exploration;
using Eden.Data.World.Fittings;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.World.Agents;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.FactionWarfare;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Loot;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Eden.World.Thermal;

namespace Eden.World.Exploration;

internal sealed partial class PirateExplorationStore
{
    private static Pilot Pilot(WorldAction world, long id) =>
        world.Pilots.Find(id) ?? throw new InvalidDataException("Unknown hacking pilot.");

    private static HackingContact Contact(SavedHackingAttempt attempt) => JsonSerializer.Deserialize<HackingContact>(attempt.ContactJson)!;

    internal static void ReleaseModule(WorldAction world, SavedHackingAttempt attempt)
    {
        var contact = Contact(attempt);
        if (world.Set<ActiveFittedModule>().Find(contact.Module.Id) is { } active)
        {
            world.Remove(active);
        }
    }

    private sealed record HackingAccess(
        SavedExplorationSite? Site,
        SavedHackingContainer Container,
        StaticSpaceObject Object,
        ExplorationKind Kind,
        int Difficulty,
        int SystemId,
        bool Training = false,
        WorldCombatAnomaly? Incursion = null
    );

    internal sealed record ExplorationContainerAccess(
        SavedExplorationSite Site,
        SavedHackingContainer Container,
        StaticSpaceObject Object,
        ExplorationDefinition Profile
    );

    private static (SavedHackingContainer Container, SavedExplorationSite Site)? FindSiteContainer(WorldAction world, long id) =>
        HackingRules.IsContainer(id)
        && world.Set<SavedHackingContainer>().Find(id) is { } container
        && world.Set<SavedExplorationSite>().Find(container.SiteId) is { } site
            ? (container, site)
            : null;

    internal static int? SiteContainerSystem(WorldAction world, long id) => FindSiteContainer(world, id)?.Site.SystemId;

    private static HackingAccess Access(WorldAction world, CatalogDbContext catalog, Pilot pilot, long id, double range, long now)
    {
        if (IncursionObjectIds.IsArray(id))
        {
            var (incursion, arrayBody) = CombatAnomalyStore.AccessIncursionArray(world, catalog, pilot, id, range, now);
            var array =
                world.Set<SavedHackingContainer>().Find(id)
                ?? world
                    .Add(
                        new SavedHackingContainer
                        {
                            Id = id,
                            SiteId = incursion.Id,
                            LootSeed = unchecked((int)NpcSpawnRules.Seed(incursion.SystemId, incursion.Id)),
                        }
                    )
                    .Entity;
            return new(null, array, arrayBody, ExplorationKind.Data, 1, incursion.SystemId, Incursion: incursion);
        }
        if (
            MissionContainerRules.IsContainer(id)
            && world is EconomyTransaction
            && world.Set<SavedHackingContainer>().Find(id) is { } career
        )
        {
            var mission = PilotMissionStore.CareerHackAccess(world, catalog, pilot.Id, id, range, now);
            return new(null, career, mission.Object, mission.Analyzer, 0, mission.System, Training: true);
        }
        var access = AccessSiteContainer(world, catalog, pilot, id, now);
        var position = pilot.ActiveShip.Position!;
        if (
            new SpacePosition(position.X, position.Y, position.Z).DistanceTo(access.Object.Position)
                - (catalog.FittingType(pilot.ActiveShip.TypeId)!.Radius ?? 0)
                - access.Object.Radius
            > range
        )
        {
            throw new InvalidDataException("Move within the container's activation or transfer range.");
        }
        var definition = access.Profile.Containers[access.Container.Index];
        return new(
            access.Site,
            access.Container,
            access.Object,
            definition.AnalyzerKind ?? (ExplorationKind)access.Site.Kind,
            definition.Difficulty,
            access.Site.SystemId
        );
    }

    internal static ExplorationContainerAccess AccessSiteContainer(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        long id,
        long now
    )
    {
        if (
            FindSiteContainer(world, id) is not { } target
            || target.Site.ReplaceAt is not null
            || target.Site.ExpiresAt <= now
            || target.Container.Destroyed
            || pilot.ActiveShip.Position is not { } position
            || (position.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId) != target.Site.SystemId
        )
        {
            throw new InvalidDataException("This exploration container is unavailable in your current system.");
        }
        var (container, site) = target;
        if (
            site.SovereigntySlot == MilitiaOperationSlot
            && (
                world is not EconomyTransaction
                || FactionWarzoneStore.System(world, site.SystemId)
                    is not { Adjacency: WarzoneAdjacency.Rearguard, PendingTransferAt: null } system
                || Definition(catalog, site).FactionId != (int)system.Occupier
                || !MilitiaRules.AreEnemies(MilitiaEnlistmentStore.Effective(world, pilot), system.Occupier)
            )
        )
        {
            throw new InvalidDataException("Only opposing militia pilots may access this Operation Center.");
        }
        var profile = Definition(catalog, site);
        if (!Unlocked(world, site, profile.Containers[container.Index]))
        {
            throw new InvalidDataException("Unlock the associated exploration control before accessing this container.");
        }
        var body = Object(catalog, site, container, profile: profile);
        if (
            site.Kind == (int)ExplorationKind.Ghost
            && site.ResponseAt is long response
            && now >= response + GhostSiteRules.VisibleCountdown
            && !GhostSiteRules.IsBonusCache(body.TypeId)
        )
        {
            throw new InvalidDataException("This research cache has detonated.");
        }
        return new(site, container, body, profile);
    }

    public HackingContact Begin(long pilotId, long moduleId, long targetId, IReadOnlySet<long> locks, long now)
    {
        return LiveWorld.Execute(database.Path, () => BeginOwned(pilotId, moduleId, targetId, locks, now), nameof(Begin));
    }

    private HackingContact BeginOwned(long pilotId, long moduleId, long targetId, IReadOnlySet<long> locks, long now)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            using WorldActionScope transaction = new(database, select: world => HackingParticipants(world, pilotId, targetId));
            var world = transaction.World;
            using CatalogDbContext catalog = new(database.CatalogPath);
            var result = Begin(world, catalog, pilotId, moduleId, targetId, locks, now);
            transaction.Commit();
            return result;
        }
    }

    internal HackingContact Begin(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long moduleId,
        long targetId,
        IReadOnlySet<long> locks,
        long now
    )
    {
        var pilot = Pilot(world, pilotId);
        var item = world.Set<OwnedItem>().Find(moduleId);
        if (
            item is not { Online: true, Singleton: true }
            || item.OwnerId != pilotId
            || item.LocationId != pilot.ActiveShipId
            || !InventoryDefinitions.IsFittedSlot(item.FlagId)
            || !HackingCatalog.Supported(catalog, item.TypeId, catalog.FittingType(item.TypeId)?.GroupId ?? 0)
        )
        {
            throw new InvalidDataException("Activate a fitted, online data or relic analyzer.");
        }
        if (!locks.Contains(targetId))
        {
            throw new InvalidDataException("Lock the exploration container before activating the analyzer.");
        }
        PilotSkillReader.CheckRequirements(world, catalog, pilotId, item.TypeId);
        PilotFittingStore.CheckHull(catalog, item.TypeId, pilot.ActiveShip.TypeId);
        NaniteRepairPersistence.RequireAvailable(world, catalog, moduleId, now);
        var module = HackingCatalog.Module(
            moduleId,
            item.TypeId,
            PilotFittingStore.ReadModuleAttributes(world, catalog, pilotId, PilotInventoryStore.Read(catalog, item))
        );
        if (
            !double.IsFinite(module.DurationMs)
            || module.DurationMs <= 0
            || !double.IsFinite(module.Range)
            || module.Range <= 0
            || !double.IsFinite(module.CapacitorNeed)
            || module.CapacitorNeed < 0
        )
        {
            throw new InvalidDataException("Invalid fitted analyzer profile.");
        }
        var access = Access(world, catalog, pilot, targetId, module.Range, now);
        if (access.Incursion is { } incursion && !CombatAnomalyStore.MayOverrideArray(incursion, now))
        {
            throw new InvalidDataException("The logistics array has already transmitted its orders.");
        }
        var kind = access.Kind;
        int skill = kind != ExplorationKind.Relic ? HackingRules.HackingSkill : HackingRules.ArchaeologySkill;
        if (!HackingCatalog.MatchesAnalyzer(catalog, item.TypeId, skill) || !access.Training && HackingCatalog.IsCivilian(item.TypeId))
        {
            throw new InvalidDataException("Use the analyzer appropriate to this data or relic container.");
        }
        var cooldown = world.Set<ModuleCooldown>().Find(moduleId);
        if (
            access.Container.Hacked
            || (
                world.Set<SavedHackingAttempt>().Find(pilotId) is not null
                || world.Filter<SavedHackingAttempt>(a => a.ContainerId == targetId).Any()
            )
            || cooldown?.ReadyAt > now
            || world.Set<ActiveFittedModule>().Find(moduleId) is not null
        )
        {
            throw new InvalidDataException("The analyzer or container is already in use or has already been hacked.");
        }
        var ship = PilotFittingStore.ShipAttributes(world, catalog, pilot);
        if (PilotHealthStore.Read(world, pilot.ActiveShipId, ShipHealth.DefenseFrom(ship), now).Remaining.Destroyed)
        {
            throw new InvalidDataException("A destroyed ship cannot operate an analyzer.");
        }
        var board = HackingRules.Create(
            access.Container.LootSeed ^ access.Container.Failures,
            Math.Clamp(access.Difficulty, 0, 5),
            module.Coherence,
            module.Strength,
            module.Slots,
            training: access.Training
        );
        double capacitor = ShipResources.SpendCapacitor(world, pilot.ActiveShipId, ship, module.CapacitorNeed, now);
        long ready = checked(now + (long)Math.Ceiling(module.DurationMs * TimeSpan.TicksPerMillisecond));
        HackingContact contact = new(pilotId, pilot.ActiveShipId, access.SystemId, targetId, kind, module, now, ready, board, capacitor);
        world.Add(
            new SavedHackingAttempt
            {
                PilotId = pilotId,
                ContainerId = targetId,
                ContactJson = JsonSerializer.Serialize(contact),
            }
        );
        world.Add(new ActiveFittedModule { ModuleId = moduleId, ShipId = pilot.ActiveShipId });
        cooldown ??= world.Add(new ModuleCooldown { ModuleId = moduleId }).Entity;
        cooldown.ReadyAt = ready;
        cooldown.Kind = ModuleCooldownKind.Cycle;
        if (access.Site is { } site)
        {
            CombatAnomalyStore.HackSignal(world, catalog, site.Id, SleeperWaveTrigger.HackStarted, now);
            Invalidate(world, access.SystemId);
        }
        return contact;
    }

    public HackingTurn Act(long pilotId, HackingAction action, long now)
    {
        return LiveWorld.Execute(database.Path, () => ActOwned(pilotId, action, now), nameof(Act));
    }

    private HackingTurn ActOwned(long pilotId, HackingAction action, long now)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            using WorldActionScope transaction = new(database, select: world => HackingParticipants(world, pilotId));
            var world = transaction.World;
            using CatalogDbContext catalog = new(database.CatalogPath);
            var result = Act(world, catalog, pilotId, action, now);
            transaction.Commit();
            return result;
        }
    }

    internal HackingTurn Act(WorldAction world, CatalogDbContext catalog, long pilotId, HackingAction action, long now)
    {
        var attempt = world.Set<SavedHackingAttempt>().Find(pilotId) ?? throw new InvalidDataException("No hacking attempt is active.");
        var contact = Contact(attempt);
        var pilot = Pilot(world, pilotId);
        var access = Access(world, catalog, pilot, contact.ContainerId, contact.Module.Range, now);
        var item = world.Set<OwnedItem>().Find(contact.Module.Id);
        if (
            pilot.ActiveShipId != contact.ShipId
            || item is not { Online: true }
            || item.OwnerId != pilotId
            || item.LocationId != contact.ShipId
            || !InventoryDefinitions.IsFittedSlot(item.FlagId)
            || world.Set<ActiveFittedModule>().Find(item.Id) is null
        )
        {
            throw new InvalidDataException("The original ship and online analyzer are required to continue hacking.");
        }
        var next = HackingRules.Step(contact.Board, action);
        if (next.Outcome == HackingOutcome.Running)
        {
            attempt.ContactJson = JsonSerializer.Serialize(contact with { Board = next });
        }
        else
        {
            if (next.Outcome == HackingOutcome.Won)
            {
                access.Container.Hacked = true;
                access.Container.OwnerId = pilotId;
                ProjectContributions.Record(
                    world,
                    catalog,
                    new(
                        ProjectContributionKind.HackContainer,
                        pilotId,
                        1,
                        TypeId: access.Object.TypeId,
                        SolarSystemId: access.SystemId,
                        TargetId: access.Container.Id,
                        // Build 3662168 eve_public.character.hacking.Analyzer data=1, relic=2.
                        VariantId: access.Kind == ExplorationKind.Relic ? 2 : 1
                    ),
                    now
                );
                if (access.Site is { } site)
                {
                    var profile = Definition(catalog, site);
                    var definition = profile.Containers[access.Container.Index];
                    if (definition.Control == ExplorationControl.None)
                    {
                        GrantLoot(world, catalog, access.Container, profile, pilotId);
                    }
                    else
                    {
                        CompleteRareControl(site, access.Container, definition, now);
                    }
                    if (site.SovereigntySlot == MilitiaOperationSlot && site.ResponseAt is null)
                    {
                        site.ResponseAt = now + OperationResponse.Ticks;
                        site.ExpiresAt = Math.Min(site.ExpiresAt, now + OperationCollapse.Ticks);
                    }
                    CombatAnomalyStore.HackSignal(world, catalog, site.Id, SleeperWaveTrigger.HackResolved, now);
                }
                else if (access.Incursion is { } incursion)
                {
                    CombatAnomalyStore.CompleteIncursionArrayHack(world, catalog, incursion, now);
                }
                else
                {
                    PilotMissionStore.CompleteEpicHack(world, catalog, access.Container, now);
                }
            }
            else if (access.Site is { } failedSite)
            {
                FailHack(world, catalog, failedSite, access.Container, now);
            }
            else
            {
                access.Container.Failures++;
            }
            ReleaseModule(world, attempt);
            world.Remove(attempt);
            if (access.Site is { } completedSite)
            {
                CompleteIfEmpty(world, completedSite, now);
            }
        }
        return new(contact, contact.Board, next, action);
    }

    public void Cancel(long pilotId, long now)
    {
        LiveWorld.Execute(database.Path, () => CancelOwned(pilotId, now), nameof(Cancel));
    }

    private void CancelOwned(long pilotId, long now)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            using WorldActionScope transaction = new(database, select: world => HackingParticipants(world, pilotId));
            using CatalogDbContext catalog = new(database.CatalogPath);
            Cancel(transaction.World, catalog, pilotId, now);
            transaction.Commit();
        }
    }

    internal HackingContact? Pending(WorldAction world, long pilotId) =>
        world.Set<SavedHackingAttempt>().Find(pilotId) is { } attempt ? Contact(attempt) : null;

    internal static bool OrdinarySite(WorldAction world, long siteId, int system, long now) =>
        world.Set<SavedExplorationSite>().Find(siteId)
            is { ReplaceAt: null, SovereigntySlot: >= 0, Kind: (int)ExplorationKind.Data or (int)ExplorationKind.Relic } site
        && site.SystemId == system
        && site.ExpiresAt > now
        && !WormholeRules.IsWormholeSystem(system);

    internal static StaticSpaceObject[] AvailableContainers(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long siteId,
        int system,
        long now
    )
    {
        if (!OrdinarySite(world, siteId, system, now))
        {
            return [];
        }
        var site = world.Set<SavedExplorationSite>().Find(siteId)!;
        var profile = Definition(catalog, site);
        return world
            .Filter<SavedHackingContainer>(container => container.SiteId == siteId)
            .Where(container => !container.Destroyed && !container.Empty && (!container.Hacked || container.OwnerId == pilotId))
            .AsEnumerable()
            .Where(container =>
                !world
                    .Filter<SavedHackingAttempt>(attempt => attempt.ContainerId == container.Id)
                    .Any(attempt => attempt.PilotId != pilotId)
            )
            .Select(container => Object(catalog, site, container, profile: profile))
            .ToArray();
    }

    internal void Cancel(WorldAction world, CatalogDbContext catalog, long pilotId, long now)
    {
        if (world.Set<SavedHackingAttempt>().Find(pilotId) is not { } attempt)
        {
            return;
        }
        ReleaseModule(world, attempt);
        world.Remove(attempt);
        if (world.Set<SavedHackingContainer>().Find(attempt.ContainerId) is { Hacked: false, Destroyed: false } container)
        {
            if (MissionContainerRules.IsContainer(container.Id) || IncursionObjectIds.IsArray(container.Id))
            {
                container.Failures++;
            }
            else
            {
                var site = world.Set<SavedExplorationSite>().Find(container.SiteId)!;
                FailHack(world, catalog, site, container, now);
                CompleteIfEmpty(world, site, now);
            }
        }
    }

    public ExplorationContainerInventory Read(long pilotId, long containerId, long now)
    {
        return LiveWorld.Execute(database.Path, () => ReadOwned(pilotId, containerId, now), nameof(Read));
    }

    private ExplorationContainerInventory ReadOwned(long pilotId, long containerId, long now)
    {
        if (!HackingRules.IsContainer(containerId))
        {
            throw new InvalidDataException("This is not an exploration inventory container.");
        }
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            using CatalogDbContext catalog = new(database.CatalogPath);
            return WorldActionScope.Inspect(
                database,
                world =>
                {
                    var access = Access(world, catalog, Pilot(world, pilotId), containerId, HackingRules.LootRange, now);
                    if (!access.Container.Hacked || access.Container.OwnerId != pilotId)
                    {
                        throw new InvalidDataException("Hack this container successfully before retrieving its contents.");
                    }
                    var body = access.Object;
                    return new ExplorationContainerInventory(
                        new(
                            body.Id,
                            body.TypeId,
                            pilotId,
                            access.SystemId,
                            (int)InventoryFlag.AutoFit,
                            1,
                            body.GroupId,
                            body.CategoryId,
                            PilotInventoryStore.Volume(catalog, body.TypeId),
                            true
                        ),
                        PilotInventoryStore.List(world, catalog, pilotId, containerId)
                    );
                }
            );
        }
    }

    public IReadOnlyList<InventoryChange> Take(long pilotId, long shipId, InventoryMoveRequest request, long now)
    {
        return LiveWorld.Execute(database.Path, () => TakeOwned(pilotId, shipId, request, now), nameof(Take));
    }

    private IReadOnlyList<InventoryChange> TakeOwned(long pilotId, long shipId, InventoryMoveRequest request, long now)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
            var world = transaction.World;
            using CatalogDbContext catalog = new(database.CatalogPath);
            var result = Take(world, catalog, pilotId, shipId, request, now);
            transaction.Commit();
            return result;
        }
    }

    internal IReadOnlyList<InventoryChange> Take(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long shipId,
        InventoryMoveRequest request,
        long now
    )
    {
        if (!HackingRules.IsContainer(request.SourceId))
        {
            throw new InvalidDataException("This is not an exploration inventory container.");
        }
        var pilot = Pilot(world, pilotId);
        var access = Access(world, catalog, pilot, request.SourceId, HackingRules.LootRange, now);
        if (!access.Container.Hacked || access.Container.OwnerId != pilotId)
        {
            throw new InvalidDataException("Only the successful hacker may retrieve this container's contents.");
        }
        var changes = SpaceLootTransfer.Take(
            world,
            catalog,
            pilot,
            shipId,
            request.SourceId,
            request.ItemIds,
            request.Quantity,
            (InventoryFlag)request.FlagId
        );
        world.SaveChanges();
        access.Container.Empty = !world.Filter<OwnedItem>(i => i.LocationId == request.SourceId && i.Quantity > 0).Any();
        if (access.Site is { } site)
        {
            CompleteIfEmpty(world, site, now);
        }
        return changes;
    }
}
