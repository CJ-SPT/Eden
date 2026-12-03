using System.Collections.Concurrent;
using System.Collections.Immutable;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Data.World.Mining;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Flight;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Exploration;

[Injectable(InjectionType.Singleton)]
internal sealed partial class ResourceWarsStore(WorldDatabase database, ResourceWarsOptions options, TimeProvider clock)
    : IResourceWarsExpeditions
{
    private const double AstronomicalUnit = 149_597_870_700;
    private const string Sequence = "ResourceWarsExpedition";
    private static readonly NpcProfileCatalog s_npcs = new();
    private static readonly CatalogDefinition<Geometry?> s_geometry = new("resource-wars-expedition", LoadGeometry);
    private readonly ConcurrentDictionary<long, ChatAccess> _chat = [];
    private SiteView? _site;
    private long _nextAt;

    private readonly record struct ChatAccess(long ConnectionId, int SystemId, long InstanceId, long EndsAt);

    private sealed record Geometry(StaticSpaceObject Gate, StaticSpaceObject Hauler, SpacePosition Pocket, float RockRadius);

    private sealed record SiteView(long EndsAt, CombatAnomaly Contact, ResourceWarsRun Run);

    private bool _checkedConfiguration;

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    private Geometry? Layout(int systemId) =>
        options.SystemId > 0 && options.SystemId == systemId ? database.Catalog.Definition(s_geometry, systemId) : null;

    public CombatAnomaly? Site(int systemId) =>
        options.SystemId == systemId && Volatile.Read(ref _site) is { } current && Now < current.EndsAt ? current.Contact : null;

    public void Advance()
    {
        long now = Now;
        int system = options.SystemId;
        if (now < Volatile.Read(ref _nextAt) || LiveWorld.Find(database.Path) is not { } live)
        {
            return;
        }
        var layout = Layout(system);
        if (!Volatile.Read(ref _checkedConfiguration))
        {
            RetireUnconfigured(live, layout is null ? null : system, now);
            Volatile.Write(ref _checkedConfiguration, true);
        }
        if (layout is null)
        {
            return;
        }
        using var world = live.Economy.Begin(new(systems: [system]));
        var row = world.Set<SavedResourceWarsExpedition>().Find(system);
        if (row is null || row.Run.FinishedAt is long finished && finished + ResourceWarsRules.ReplacementDelay <= now)
        {
            var next = new ResourceWarsRun(
                ResourceWarsRules.Instance(world.Next(Sequence)),
                null,
                null,
                0,
                ImmutableDictionary<long, ResourceWarsParticipant>.Empty,
                0,
                0
            );
            row ??= world.Add(new SavedResourceWarsExpedition { SystemId = system }).Entity;
            row.Run = next;
        }
        else if (row.Run is { FinishedAt: null, StartedAt: long started } && started + ResourceWarsRules.Duration <= now)
        {
            Close(world, row, started + ResourceWarsRules.Duration);
        }
        long nextAt =
            row.Run.FinishedAt is long closed ? closed + ResourceWarsRules.ReplacementDelay
            : row.Run.StartedAt is long active ? active + ResourceWarsRules.Duration
            : long.MaxValue;
        world.Commit();
        Volatile.Write(ref _nextAt, nextAt);
        PublishSite(system, layout, row.Run);
    }

    public ResourceWarsArrival Gate(ResourceWarsPilot pilot, long gateId)
    {
        var view = Volatile.Read(ref _site);
        if (
            view is not { Contact: var site }
            || pilot.SystemId != site.SystemId
            || Now >= view.EndsAt
            || gateId != ResourceWarsRules.GateId(site.Id)
            || LiveWorld.Find(database.Path) is not { } live
            || CurrentPosition(live, pilot) is not { } position
            || position.DistanceTo(site.Objects[0].Position) > ResourceWarsRules.AccessRange + site.Objects[0].Radius + pilot.Radius
        )
        {
            throw new InvalidDataException("Approach the active expedition acceleration gate in an uncloaked ship.");
        }
        if (view.Run.Participants.Count >= ResourceWarsRules.Participants && !view.Run.Participants.ContainsKey(pilot.PilotId))
        {
            throw new InvalidDataException("This expedition has reached its participant limit.");
        }
        return new(site.Id, site.Position + ResourceWarsRules.PocketOffset);
    }

    public ResourceWarsRun? Observe(ResourceWarsPilot pilot, long? arriving, long? observed)
    {
        if (options.SystemId == 0)
        {
            return null;
        }
        if (
            Layout(pilot.SystemId) is not { } layout
            || LiveWorld.Find(database.Path) is not { } live
            || observed is null && arriving is null && pilot.Position?.DistanceTo(layout.Pocket) is not <= ResourceWarsRules.PocketRange
        )
        {
            RevokeChat(pilot);
            return null;
        }
        long now = Now;
        using var world = live.Economy.Begin(new(systems: [pilot.SystemId], pilots: [pilot.PilotId], ships: [pilot.ShipId]));
        var row = world.Set<SavedResourceWarsExpedition>().Find(pilot.SystemId);
        if (row is null || world.Pilots.Find(pilot.PilotId)?.ActiveShipId != pilot.ShipId)
        {
            RevokeChat(pilot);
            return null;
        }
        var run = row.Run;
        if (run.FinishedAt is null && run.StartedAt is long started && started + ResourceWarsRules.Duration <= now)
        {
            Close(world, row, started + ResourceWarsRules.Duration);
            world.Commit();
            return observed == run.Id ? row.Run : null;
        }
        if (run.FinishedAt.HasValue)
        {
            RevokeChat(pilot);
            return observed == run.Id ? run : null;
        }
        if (CurrentPosition(live, pilot) is not { } position || position.DistanceTo(layout.Pocket) > ResourceWarsRules.PocketRange)
        {
            RevokeChat(pilot);
            return null;
        }
        var member = run.Participants.GetValueOrDefault(pilot.PilotId);
        if (member?.ShipId != pilot.ShipId)
        {
            if (
                arriving != run.Id
                || position.DistanceTo(layout.Pocket) > ResourceWarsRules.LandingRange
                || member is null && run.Participants.Count >= ResourceWarsRules.Participants
            )
            {
                return null;
            }
            if (run.StartedAt is null)
            {
                run = run with { PirateId = Spawn(world, row, layout, now) };
            }
            member = member is null ? new(pilot.ShipId) : member with { ShipId = pilot.ShipId, Mined = 0 };
            row.Run = run = run with { StartedAt = run.StartedAt ?? now, Participants = run.Participants.SetItem(pilot.PilotId, member) };
            world.Commit();
            Volatile.Write(ref _nextAt, run.StartedAt.Value + ResourceWarsRules.Duration);
            PublishSite(pilot.SystemId, layout, run);
        }
        else if (PirateDestroyed(world, run.PirateId))
        {
            run = run with { PirateDestroyed = true };
        }
        _chat[pilot.PilotId] = new(pilot.ConnectionId, pilot.SystemId, run.Id, run.StartedAt!.Value + ResourceWarsRules.Duration);
        return run;
    }

    private void RevokeChat(ResourceWarsPilot pilot)
    {
        if (_chat.TryGetValue(pilot.PilotId, out var access) && access.ConnectionId == pilot.ConnectionId)
        {
            _chat.TryRemove(new KeyValuePair<long, ChatAccess>(pilot.PilotId, access));
        }
    }

    public bool CanChat(long pilotId, long connectionId, int systemId, long instanceId) =>
        options.SystemId == systemId
        && _chat.TryGetValue(pilotId, out var access)
        && access.ConnectionId == connectionId
        && access.SystemId == systemId
        && access.InstanceId == instanceId
        && Now < access.EndsAt;

    private static SpacePosition? CurrentPosition(LiveWorld live, ResourceWarsPilot pilot) =>
        pilot.Available
        && live.CombatPresence?.FindOnline(pilot.SystemId, pilot.ShipId) is { } presence
        && presence.ConnectionId == pilot.ConnectionId
            ? presence.Position
            : null;

    internal static SavedResourceWarsExpedition? RequireMiningAccess(
        WorldAction world,
        long pilotId,
        long asteroidId,
        int systemId,
        long now
    )
    {
        if (!ResourceWarsRules.IsAsteroid(asteroidId))
        {
            return null;
        }
        var row = world.Set<SavedResourceWarsExpedition>().Find(systemId);
        if (
            world is not EconomyTransaction
            || row?.Run is not { StartedAt: not null } run
            || ResourceWarsRules.InstanceOf(asteroidId) != run.Id
            || !Open(run, now)
            || !run.Participants.TryGetValue(pilotId, out var member)
            || world.Pilots.Find(pilotId)?.ActiveShipId != member.ShipId
        )
        {
            throw new InvalidDataException("Enter the active expedition through its acceleration gate to mine this ore.");
        }
        return row;
    }

    internal static void RecordMining(SavedResourceWarsExpedition row, long pilotId, int quantity)
    {
        var run = row.Run;
        var member = run.Participants[pilotId];
        row.Run = run with { Participants = run.Participants.SetItem(pilotId, member with { Mined = checked(member.Mined + quantity) }) };
    }

    private static bool Open(ResourceWarsRun run, long now) =>
        run.FinishedAt is null && (run.StartedAt is null || now < run.StartedAt.Value + ResourceWarsRules.Duration);

    private static bool PirateDestroyed(WorldAction world, long npcId) => world.Set<WorldNpc>().Find(npcId)?.DestroyedAt is not null;

    private void PublishSite(int systemId, Geometry layout, ResourceWarsRun run) =>
        Volatile.Write(
            ref _site,
            run.FinishedAt is null
                ? new(
                    run.StartedAt is long started ? started + ResourceWarsRules.Duration : long.MaxValue,
                    Contact(systemId, layout, run),
                    run
                )
                : null
        );

    private void RetireUnconfigured(LiveWorld live, int? configured, long now)
    {
        var retired = live.Economy.Inspect(world =>
            world
                .Filter<SavedResourceWarsExpedition>(row => row.SystemId != configured && row.Run.FinishedAt == null)
                .Select(row => row.SystemId)
                .ToArray()
        );
        if (retired.Length == 0)
        {
            return;
        }
        using var world = live.Economy.Begin(new(systems: retired));
        foreach (int system in retired)
        {
            if (world.Set<SavedResourceWarsExpedition>().Find(system) is { Run.FinishedAt: null } row)
            {
                Close(world, row, Math.Max(now, row.Run.StartedAt.GetValueOrDefault()));
            }
        }
        world.Commit();
    }

    private static CombatAnomaly Contact(int systemId, Geometry layout, ResourceWarsRun run)
    {
        var gate = layout.Gate with { Id = ResourceWarsRules.GateId(run.Id) };
        var hauler = layout.Hauler with { Id = ResourceWarsRules.HaulerId(run.Id) };
        return new(
            run.Id,
            ScannerTargetIds.ResourceWars,
            systemId,
            0,
            ResourceWarsRules.NameId,
            1,
            gate.Position,
            run.StartedAt.HasValue,
            run.StartedAt.HasValue ? [gate, hauler] : [gate],
            ResourceWarsRules.FactionId
        )
        {
            ArchetypeId = ResourceWarsRules.ArchetypeId,
        };
    }

    private static Geometry? LoadGeometry(CatalogDbContext catalog, int systemId)
    {
        var politics = catalog.Definitions.SystemPolitics.GetValueOrDefault(systemId);
        if (
            politics is not { Security: >= 0.5, FactionId: ResourceWarsRules.FactionId }
            || catalog.FittingType(ResourceWarsRules.GateType) is not { Radius: > 0 } gate
            || catalog.FittingType(ResourceWarsRules.HaulerType) is not { Radius: > 0 } hauler
            || catalog.FittingType(ResourceWarsRules.OreType) is not { Radius: > 0 } rock
            || catalog.FittingType(ResourceWarsRules.PirateType) is null
            || catalog.Definitions.Find(CatalogData.Client.Spacecomponentsbytype, ResourceWarsRules.HaulerType)?.ContainsKey("cargoBay")
                != true
        )
        {
            return null;
        }
        double edge = SystemObjects.Geometry(catalog, systemId).Select(point => point.Position.X + point.Radius).DefaultIfEmpty(0).Max();
        SpacePosition gatePosition = new(Math.Max(0, edge) + 2 * AstronomicalUnit, 3_671_000_000, 51_420_000_000);
        var pocket = gatePosition + ResourceWarsRules.PocketOffset;
        return new(
            new StaticSpaceObject(
                0,
                gate.Id,
                gate.GroupId,
                gate.CategoryId,
                ResourceWarsRules.IssuerId,
                gatePosition,
                (float)gate.Radius!.Value
            ).PointAccelerationGate(ResourceWarsRules.PocketOffset.Unit),
            new(
                0,
                hauler.Id,
                hauler.GroupId,
                hauler.CategoryId,
                ResourceWarsRules.IssuerId,
                pocket + ResourceWarsRules.HaulerOffset,
                (float)hauler.Radius!.Value
            ),
            pocket,
            (float)rock.Radius!.Value
        );
    }

    private long Spawn(WorldAction world, SavedResourceWarsExpedition row, Geometry layout, long now)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var profile = s_npcs.Read(catalog, ResourceWarsRules.PirateType);
        var point = layout.Pocket + ResourceWarsRules.PirateOffset;
        var pirate = world
            .Add(
                new WorldNpc
                {
                    SystemId = row.SystemId,
                    TypeId = ResourceWarsRules.PirateType,
                    Role = NpcRole.Pirate,
                    AnchorKind = NpcAnchorKind.ResourceWars,
                    EncounterId = row.Run.Id,
                    CorporationId = NpcEncounterDefinitions.GuristasCorporation,
                    FactionId = 500010,
                    AcquisitionRange = 30_000,
                    X = point.X,
                    Y = point.Y,
                    Z = point.Z,
                    HomeX = point.X,
                    HomeY = point.Y,
                    HomeZ = point.Z,
                    ShieldCharge = profile.Attributes.GetValueOrDefault(DogmaAttributeId.ShieldCapacity),
                    UpdatedAt = now,
                    MotionAt = now,
                    ExpiresAt = now + ResourceWarsRules.Duration,
                }
            )
            .Entity;
        for (int index = 0; index < ResourceWarsRules.RockCount; index++)
        {
            var rock = layout.Pocket + ResourceWarsRules.RockOffset(index);
            world.Add(
                new WorldAsteroid
                {
                    Id = ResourceWarsRules.AsteroidId(row.Run.Id, index),
                    SystemId = row.SystemId,
                    TypeId = ResourceWarsRules.OreType,
                    Quantity = ResourceWarsRules.InitialQuantity,
                    X = rock.X,
                    Y = rock.Y,
                    Z = rock.Z,
                    Radius = layout.RockRadius,
                }
            );
        }
        return pirate.Id;
    }

    private void Close(WorldAction world, SavedResourceWarsExpedition row, long now)
    {
        long instance = row.Run.Id;
        row.Run = row.Run with { FinishedAt = now, PirateDestroyed = PirateDestroyed(world, row.Run.PirateId) };
        if (world.Set<WorldNpc>().Find(row.Run.PirateId) is { } pirate)
        {
            pirate.RetiredAt = now;
        }
        for (int index = 0; index < ResourceWarsRules.RockCount; index++)
        {
            if (world.Set<WorldAsteroid>().Find(ResourceWarsRules.AsteroidId(instance, index)) is { } rock)
            {
                world.Remove(rock);
            }
        }
        world.AfterCommit(() =>
        {
            Volatile.Write(ref _site, null);
            foreach (long pilot in row.Run.Participants.Keys)
            {
                _chat.TryRemove(pilot, out _);
            }
            Volatile.Write(ref _nextAt, now + ResourceWarsRules.ReplacementDelay);
        });
    }
}
