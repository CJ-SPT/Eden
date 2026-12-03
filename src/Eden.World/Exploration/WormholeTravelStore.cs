using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Eden.Data.World.Characters;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Exploration;

[Injectable(InjectionType.Singleton)]
internal sealed class WormholeTravelStore(WorldDatabase database, SqliteWorld ships, TimeProvider clock) : IWormholeTravel
{
    private const double Placement = 28 * CombatAnomalyRules.PlacementOffset;
    private const long PolarizationTicks = WormholeRules.PolarizationSeconds * TimeSpan.TicksPerSecond;
    private const int FirstTargetCode = 17_000_000;
    private const int TargetCodeCount = 576_000;

    private sealed record SignatureView(long Catalog, long Revision, long From, long Until, IReadOnlyList<CombatAnomaly> Sites);

    private readonly ConditionalWeakTable<LiveWorld, ConcurrentDictionary<int, SignatureView>> _views = new();

    private LiveWorld Owner =>
        LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Wormhole operations require the resident world.");

    private sealed record Connection(
        SavedWormholeConnection Saved,
        StaticSpaceObject Entrance,
        StaticSpaceObject Exit,
        int Destination,
        int TargetClass,
        double MaximumShipMass,
        double ShipMass
    );

    public IReadOnlyList<CombatAnomaly> Signatures(int systemId)
    {
        var live = LiveWorld.Find(database.Path);
        long now = Now;
        if (
            live is not null
            && _views.TryGetValue(live, out var cached)
            && cached.TryGetValue(systemId, out var view)
            && view.Catalog == database.Catalog.Identity.Generation
            && view.Revision == live.WormholeRevision
            && now >= view.From
            && now < view.Until
            && live.Economy.IsLoaded
            && !(
                live.HasPersistenceOwnership
                && (live.Economy.HasActiveAction || live.HasOpenSqlTransaction || live.HasUnpublishedSqlChanges)
            )
        )
        {
            return view.Sites;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var authority = WormholeCatalog.Read(catalog);
        if (!authority.Systems.ContainsKey(systemId) || authority.Types.Count == 0)
        {
            return Array.Empty<CombatAnomaly>();
        }
        live ??= Owner;
        using var action = live.Economy.Begin(TransactionParticipants.None);
        var world = action;
        now = Now;
        foreach (var slot in authority.Slots.GetValueOrDefault(systemId) ?? [])
        {
            if (world.Set<SavedWormholeConnection>().Find(slot.Id) is null)
            {
                world.Add(Create(world, authority, slot, 0, now));
            }
        }
        var rows = world
            .Filter<SavedWormholeConnection>(c => c.SourceSystem == systemId)
            .Concat(world.Filter<SavedWormholeConnection>(c => c.DestinationSystem == systemId))
            .DistinctBy(c => c.Id)
            .ToArray();
        List<CombatAnomaly> signatures = [];
        long until = long.MaxValue;
        foreach (var saved in rows)
        {
            Advance(saved, now);
            var slot = authority.Slots.GetValueOrDefault(saved.SourceSystem)?.SingleOrDefault(s => s.Id == saved.Id);
            bool obsoleteDormant = saved.ActivatedAt == 0 && slot?.Type != saved.TypeId;
            if (obsoleteDormant || saved.ReplaceAt != 0 && saved.ReplaceAt <= now)
            {
                world.Remove(saved);
                if (slot is not null)
                {
                    // Preserve the slot while assigning a new identity to each replacement.
                    var next = Create(world, authority, slot, saved.Generation + 1, now, saved.DestinationSystem);
                    world.Add(next);
                    Observe(next);
                }
            }
            else
            {
                Observe(saved);
            }
        }
        action.Commit();
        var views = _views.GetOrCreateValue(live);
        IReadOnlyList<CombatAnomaly> current = signatures.OrderBy(s => s.Id).ToArray();
        if (views.TryGetValue(systemId, out var previous) && Same(previous.Sites, current))
        {
            current = previous.Sites;
        }
        views[systemId] = new(catalog.Definitions.Identity.Generation, live.WormholeRevision, now, until, current);
        return current;

        void Observe(SavedWormholeConnection saved)
        {
            if (saved.SourceSystem != systemId && saved.DestinationSystem != systemId)
            {
                return;
            }
            until = Math.Min(until, NextChange(saved, authority, now));
            bool reverse = saved.SourceSystem != systemId;
            if (saved.ReplaceAt != 0 || reverse && !saved.ExitVisible)
            {
                return;
            }
            var body = Body(catalog, authority, saved, reverse, now);
            var warpIn = body.Wormhole!.WarpIn;
            var dungeon = warpIn is null ? null : WormholeCatalog.Routes.Unidentified[body.TypeId];
            signatures.Add(
                new(
                    body.Id,
                    ScannerTargetIds.FromSequence(FirstTargetCode + (body.Id - WormholeRules.FirstEndpointId) % TargetCodeCount),
                    systemId,
                    dungeon?.Id ?? 0,
                    dungeon?.NameId ?? 0,
                    dungeon?.Difficulty ?? 1,
                    warpIn ?? body.Position,
                    true,
                    [body],
                    dungeon?.FactionId ?? 0,
                    IsSignature: true,
                    Wormhole: true
                )
                {
                    ArchetypeId = dungeon?.ArchetypeId,
                }
            );
        }
    }

    private static bool IsUnidentified(WormholeAuthority authority, SavedWormholeConnection saved) =>
        WormholeRules.IsKnownSpaceClass(authority.Systems[saved.SourceSystem].Class)
        && WormholeRules.IsDrifterClass(authority.Systems[saved.DestinationSystem].Class);

    private static long NextChange(SavedWormholeConnection row, WormholeAuthority authority, long now)
    {
        if (row.ReplaceAt != 0)
        {
            return row.ReplaceAt;
        }
        long deadline = WormholeRules.NextAgeChange(row.ExpiresAt, now);
        if (row.ActivatedAt != 0 && !row.ExitVisible)
        {
            deadline = Math.Min(deadline, RevealAt(row));
        }
        // Regenerating mass can cross a visual size band before the next clock deadline.
        if (
            row.RemainingMass < row.TotalMass
            && authority.Types.TryGetValue(row.TypeId, out var type)
            && type.Regeneration > 0
            && WormholeRules.Size(
                WormholeRules.Regenerate(row.RemainingMass, row.TotalMass, type.Regeneration, row.MassUpdatedAt, now),
                row.TotalMass
            ) < 1
        )
        {
            return now;
        }
        return deadline;
    }

    private static long RevealAt(SavedWormholeConnection saved) =>
        Math.Max(saved.ActivatedAt + TimeSpan.TicksPerMinute * 5, saved.ExpiresAt - 15 * TimeSpan.TicksPerHour);

    private static bool Same(IReadOnlyList<CombatAnomaly> first, IReadOnlyList<CombatAnomaly> second) =>
        first.Count == second.Count
        && first.Zip(second).All(pair => pair.First.Id == pair.Second.Id && pair.First.Objects.Single() == pair.Second.Objects.Single());

    private static SavedWormholeConnection Create(
        WorldAction world,
        WormholeAuthority authority,
        WormholeSlot slot,
        int generation,
        long now,
        int previousDestination = 0
    )
    {
        var type = authority.Types[slot.Type];
        var candidates = authority.Classes[type.TargetClass];
        var used = world
            .Filter<SavedWormholeConnection>(c => c.SourceSystem == slot.Source)
            .Where(c => c.ReplaceAt == 0)
            .Select(c => c.DestinationSystem)
            .ToHashSet();
        used.Add(previousDestination);
        uint seed = NpcSpawnRules.Seed(slot.Source, (int)(slot.Id % 10), generation);
        int destination =
            generation == 0 && slot.InitialDestination != slot.Source && candidates.Any(s => s.Id == slot.InitialDestination)
                ? slot.InitialDestination
                : Destination(candidates, slot.Source, used, seed);
        // Never reuse the six permanent reservoir endpoints from worlds predating version 171.
        long sequence = world.Next("WorldWormholeEndpoint", minimum: 3);
        long endpoint = checked(WormholeRules.FirstEndpointId + 2 * (sequence - 1));
        if (!WormholeRules.IsEndpoint(endpoint + 1))
        {
            throw new InvalidDataException("Wormhole endpoint identities are exhausted.");
        }
        double total = type.TotalMass * (.9 + seed % 2001 / 10000d);
        return new()
        {
            Id = slot.Id,
            EndpointId = endpoint,
            SourceSystem = slot.Source,
            DestinationSystem = destination,
            TypeId = type.Id,
            Generation = generation,
            TotalMass = total,
            RemainingMass = total,
            MassUpdatedAt = now,
        };
    }

    private static int Destination(WormholeSystem[] candidates, int source, HashSet<int> used, uint seed)
    {
        int start = (int)(seed % candidates.Length);
        int fallback = 0;
        for (int offset = 0; offset < candidates.Length; offset++)
        {
            int id = candidates[(start + offset) % candidates.Length].Id;
            if (id == source)
            {
                continue;
            }
            if (!used.Contains(id))
            {
                return id;
            }
            fallback = id;
        }
        return fallback != 0 ? fallback : throw new InvalidDataException("No distinct destination is available for the wormhole slot.");
    }

    private static void Advance(SavedWormholeConnection saved, long now)
    {
        if (saved.ReplaceAt == 0 && saved.ExpiresAt != 0 && saved.ExpiresAt <= now)
        {
            saved.ReplaceAt = saved.ExpiresAt + WormholeRules.ReplacementSeconds * TimeSpan.TicksPerSecond;
        }
        // Deterministic passive reveal, bounded by the original activation deadline, survives restart.
        if (saved.ActivatedAt != 0 && now >= RevealAt(saved))
        {
            saved.ExitVisible = true;
        }
    }

    private static StaticSpaceObject Body(
        CatalogDbContext catalog,
        WormholeAuthority authority,
        SavedWormholeConnection saved,
        bool reverse,
        long now
    )
    {
        var source = authority.Systems[reverse ? saved.DestinationSystem : saved.SourceSystem];
        var target = authority.Systems[reverse ? saved.SourceSystem : saved.DestinationSystem];
        int typeId = reverse ? WormholeRules.ExitType : saved.TypeId;
        var type = catalog.FittingType(typeId)!;
        // Vary the location with each generation so an old coordinate bookmark is only an old location.
        double offset = Placement + (saved.EndpointId - WormholeRules.FirstEndpointId + 1) * CombatAnomalyRules.ArrivalRange;
        var position = source.Anchor + new SpacePosition(offset, -offset, offset);
        var warpOffset = IsUnidentified(authority, saved) ? WormholeCatalog.Routes.Unidentified[typeId].WarpOffset : null;
        var profile = authority.Types[saved.TypeId];
        double mass = WormholeRules.Regenerate(saved.RemainingMass, saved.TotalMass, profile.Regeneration, saved.MassUpdatedAt, now);
        return new(
            saved.EndpointId + (reverse ? 1 : 0),
            typeId,
            WormholeRules.Group,
            (int)InventoryCategory.Celestial,
            1,
            position,
            (float)(type.Radius ?? 0)
        )
        {
            IsGlobal = false,
            Solid = false,
            Wormhole = new(
                target.Id,
                target.Class,
                profile.JumpMass,
                WormholeRules.Age(saved.ExpiresAt, now),
                WormholeRules.Size(mass, saved.TotalMass),
                target.NebulaId,
                warpOffset is null ? null : position + new SpacePosition(warpOffset.X, warpOffset.Y, warpOffset.Z)
            ),
        };
    }

    internal static bool Exists(WorldAction world, int systemId, long entranceId, long now)
    {
        if (world is not EconomyTransaction)
        {
            return false;
        }
        long source = entranceId - (entranceId - WormholeRules.FirstEndpointId) % 2;
        var saved = world.Filter<SavedWormholeConnection>(c => c.EndpointId == source).SingleOrDefault();
        return saved is not null
            && saved.ReplaceAt == 0
            && (saved.ExpiresAt == 0 || saved.ExpiresAt > now)
            && (
                saved.SourceSystem == systemId && entranceId == source
                || saved.DestinationSystem == systemId && entranceId == source + 1 && saved.ExitVisible
            );
    }

    public void Activate(int systemId, long entranceId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        using var action = Owner.Economy.Begin(TransactionParticipants.None);
        if (!Exists(action, systemId, entranceId, Now))
        {
            throw new InvalidDataException("This wormhole is no longer available.");
        }
        var saved = action.Filter<SavedWormholeConnection>(c => c.EndpointId == entranceId).SingleOrDefault();
        if (saved is not null)
        {
            Activate(saved, WormholeCatalog.Read(catalog).Types[saved.TypeId], Now);
        }
        action.Commit();
    }

    private static void Activate(SavedWormholeConnection saved, WormholeType type, long now)
    {
        if (saved.ActivatedAt == 0)
        {
            saved.ActivatedAt = now;
            saved.ExpiresAt = checked(now + (long)(type.LifetimeMinutes * TimeSpan.TicksPerMinute));
        }
    }

    public WormholeJump Prepare(long pilotId, long shipId, long entranceId)
    {
        using var action = Owner.Economy.Begin(new(pilots: [pilotId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var connection = Validate(action, catalog, pilotId, shipId, entranceId, Now);
        var result = new WormholeJump(connection.Exit, SystemObjects.FindSystem(catalog, connection.Destination), connection.TargetClass);
        action.Commit();
        return result;
    }

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public DockedPilot Transfer(long pilotId, long shipId, long entranceId, long exitId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        using var selection = Owner.EnterPersistence("wormhole transfer participants", TransactionParticipants.None);
        long sourceId = entranceId - (entranceId - WormholeRules.FirstEndpointId) % 2;
        int destination = Owner.Economy.Inspect(world =>
        {
            var saved = world.Filter<SavedWormholeConnection>(c => c.EndpointId == sourceId).SingleOrDefault();
            return saved is null ? 0
                : entranceId == sourceId ? saved.DestinationSystem
                : saved.SourceSystem;
        });
        using var transaction = Owner.Economy.Begin(new(systems: destination == 0 ? [] : [destination], pilots: [pilotId]));
        var world = transaction;
        long now = Now;
        var connection = Validate(world, catalog, pilotId, shipId, entranceId, now);
        if (connection.Exit.Id != exitId)
        {
            throw new InvalidDataException("The requested wormhole exit does not match its entrance.");
        }
        var pilot = world.Filter<Pilot>(p => p.Id == pilotId).Single();
        double shipRadius = catalog.RequireItem(pilot.ActiveShip.TypeId).Radius ?? 0;
        var arrival = GateTravelRules.Arrival(shipId, connection.Exit.Position, connection.Exit.Radius, shipRadius);
        int sourceSystem = CrimewatchPersistence.System(catalog, pilot.ActiveShip);
        if (connection.Destination != sourceSystem)
        {
            PilotProbeScanningStore.RecoverForTravel(world, catalog, pilotId, shipId, sourceSystem, now);
        }
        var saved =
            world.Set<SavedWormholeJump>().Find(pilotId, entranceId)
            ?? world.Add(new SavedWormholeJump { PilotId = pilotId, EntranceId = entranceId }).Entity;
        saved.JumpedAt = now;
        var profile = WormholeCatalog.Read(catalog).Types[connection.Saved.TypeId];
        Activate(connection.Saved, profile, now);
        connection.Saved.ExitVisible = true;
        connection.Saved.RemainingMass = Math.Max(
            0,
            WormholeRules.Regenerate(
                connection.Saved.RemainingMass,
                connection.Saved.TotalMass,
                profile.Regeneration,
                connection.Saved.MassUpdatedAt,
                now
            ) - connection.ShipMass
        );
        connection.Saved.MassUpdatedAt = now;
        if (connection.Saved.RemainingMass == 0)
        {
            connection.Saved.ReplaceAt = now + WormholeRules.ReplacementSeconds * TimeSpan.TicksPerSecond;
        }
        SqliteWorld.SetPosition(world, catalog, shipId, arrival, connection.Destination, now);
        Eden.World.Propulsion.GateCloakPersistence.Start(world, shipId, now);
        var result = ships.FindPilot(world, pilot.AccountId, pilotId)!;
        transaction.Commit();
        LiveWorld.Find(database.Path)?.Heat.ClearSelection(pilotId, shipId);
        return result;
    }

    public WormholePolarization? Polarization(long pilotId, int systemId, long entranceId)
    {
        return Owner.Economy.Inspect(world =>
            Exists(world, systemId, entranceId, Now) ? ReadPolarization(world, pilotId, entranceId, Now) : null
        );
    }

    private static WormholePolarization? ReadPolarization(WorldAction world, long pilotId, long entranceId, long now) =>
        world.Set<SavedWormholeJump>().Find(pilotId, entranceId) is { } jump && jump.JumpedAt + PolarizationTicks > now
            ? new(jump.JumpedAt + PolarizationTicks, WormholeRules.PolarizationSeconds)
            : null;

    private static Connection Validate(WorldAction world, CatalogDbContext catalog, long pilotId, long shipId, long entranceId, long now)
    {
        Eden.World.Flight.PilotCapitalTravelStore.RequireMobile(world, catalog, pilotId, shipId, now);
        Eden.World.Combat.LanceDisruption.RequireTravel(world, shipId, now);
        var authority = WormholeCatalog.Read(catalog);
        long sourceId = entranceId - (entranceId - WormholeRules.FirstEndpointId) % 2;
        var saved = world.Filter<SavedWormholeConnection>(c => c.EndpointId == sourceId).SingleOrDefault();
        var pilot = world.Filter<Pilot>(p => p.Id == pilotId).Single();
        var position = pilot.ActiveShip.Position;
        var type = catalog.RequireItem(pilot.ActiveShip.TypeId);
        if (
            pilot.ActiveShipId != shipId
            || position is null
            || saved is null
            || !Exists(world, CrimewatchPersistence.System(catalog, pilot.ActiveShip), entranceId, now)
        )
        {
            throw new InvalidDataException("Approach a wormhole with the active ship before jumping.");
        }
        bool reverse = entranceId != saved.EndpointId;
        var body = Body(catalog, authority, saved, reverse, now);
        var exit = Body(catalog, authority, saved, !reverse, now);
        if (
            new SpacePosition(position.X, position.Y, position.Z).DistanceTo(body.Position)
            > body.Radius + (type.Radius ?? 0) + WormholeRules.ActivationRange
        )
        {
            throw new InvalidDataException("Approach the wormhole before jumping.");
        }
        var attributes = PilotFittingStore.ShipAttributes(world, catalog, pilot);
        double mass = attributes.GetValueOrDefault(DogmaAttributeId.Mass);
        if (!double.IsFinite(mass) || mass <= 0 || mass > authority.Types[saved.TypeId].JumpMass)
        {
            throw new InvalidDataException("The active ship exceeds the wormhole's jump mass limit.");
        }
        if (ReadPolarization(world, pilotId, entranceId, now) is not null)
        {
            throw new InvalidDataException("The ship's wormhole polarization has not expired.");
        }
        if (PilotHealthStore.Read(world, shipId, ShipHealth.DefenseFrom(attributes), now).Remaining.Destroyed)
        {
            throw new InvalidDataException("A destroyed ship cannot enter a wormhole.");
        }
        CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.Jump, now, body.Wormhole!.DestinationSystem);
        return new(saved, body, exit, body.Wormhole.DestinationSystem, body.Wormhole.DestinationClass, body.Wormhole.MaximumShipMass, mass);
    }
}
