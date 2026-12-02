using System.Collections.Concurrent;
using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Exploration;

[Injectable(InjectionType.Singleton)]
internal sealed partial class ProvingGroundsStore(
    WorldDatabase database,
    SqliteWorld lookup,
    TimeProvider clock,
    ICooperativeFleets fleets,
    IPilotCombatPresence presence,
    PilotLossSettlement losses,
    IPilotDamageEvents damageEvents,
    IProvingArrivalEvents arrivals,
    ITravelFilamentSpace travel
) : IProvingGrounds
{
    private sealed record QueueEntry(long PilotId, long ShipId, long ItemId, ProvingEvent Event, int Origin, long[] Members);

    private sealed record Member(
        long PilotId,
        long ShipId,
        int Team,
        int Origin,
        double ReturnX,
        double ReturnY,
        double ReturnZ,
        long OutsideSince = 0,
        long LastBoundaryDamage = 0
    );

    private readonly Lock _queueLock = new();
    private readonly Dictionary<long, QueueEntry> _queued = [];
    private readonly ConcurrentDictionary<long, ProvingRejection> _rejections = new();

    private LiveWorld Live =>
        LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Proving Grounds require the resident world.");
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public IReadOnlyList<ProvingEvent> Events()
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return ProvingCatalog.Events(catalog, Now);
    }

    public void Join(long pilotId, long shipId, long itemId, int typeId)
    {
        long now = Now;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var current =
            ProvingCatalog.Events(catalog, now).FirstOrDefault(e => e.Format.FilamentType == typeId && e.IsOpen(now))
            ?? throw new ProvingRejection(ProvingError.Closed);
        Live.Economy.Inspect(world =>
        {
            var owner = world.Pilots.Find(pilotId);
            if (owner?.ActiveShipId != shipId || owner.ActiveShip.Position is null)
            {
                throw new ProvingRejection(ProvingError.Docked, pilotId);
            }
            int origin = CrimewatchPersistence.System(catalog, owner.ActiveShip);
            var members = Group(pilotId, current.Format.TeamSize);
            var entry = new QueueEntry(pilotId, shipId, itemId, current, origin, members);
            Validate(world, catalog, entry, now);
            lock (_queueLock)
            {
                if (_queued.Values.Any(candidate => candidate.Members.Intersect(members).Any()) || _rejections.ContainsKey(pilotId))
                {
                    throw new ProvingRejection(ProvingError.AlreadyQueued);
                }
                _queued.Add(pilotId, entry);
            }
            return true;
        });
    }

    public void Leave(long pilotId, long itemId, int typeId)
    {
        lock (_queueLock)
        {
            if (_queued.TryGetValue(pilotId, out var entry) && entry.ItemId == itemId && entry.Event.Format.FilamentType == typeId)
            {
                _queued.Remove(pilotId);
            }
        }
    }

    public ProvingRejection? TakeRejection(long pilotId) => _rejections.TryRemove(pilotId, out var error) ? error : null;

    public ProvingArena? Read(int systemId, long pilotId) =>
        !ProvingRules.IsArenaSystem(systemId)
            ? null
            : Live.Economy.Inspect(world =>
            {
                var match = FindMatch(world, systemId);
                return match is not null && Members(match).Any(member => member.PilotId == pilotId) ? Arena(match) : null;
            });

    public IReadOnlyList<StaticSpaceObject> Objects(int systemId) =>
        !ProvingRules.IsArenaSystem(systemId)
            ? []
            : Live.Economy.Inspect<IReadOnlyList<StaticSpaceObject>>(world =>
            {
                var match = FindMatch(world, systemId);
                if (match is null || match.Winner is < 0 || match.ReturnedBy <= Now || match.Winner is null && match.Deadline <= Now)
                {
                    return [];
                }
                var gate = database.Catalog.Items[ProvingRules.ExitGateType];
                var boundary = database.Catalog.Items[ProvingRules.BoundaryType];
                return
                [
                    new(
                        ProvingRules.Gate(match.Id),
                        gate.Id,
                        gate.GroupId,
                        gate.CategoryId,
                        1,
                        ProvingRules.ExitPosition,
                        (float)(gate.Radius ?? 0)
                    )
                    {
                        Abyssal = new(match.Id, 0, AbyssalMode.Cruiser, match.Winner is >= 0, false),
                        Solid = false,
                    },
                    new(
                        ProvingRules.Gate(match.Id) + 1,
                        boundary.Id,
                        boundary.GroupId,
                        boundary.CategoryId,
                        1,
                        ProvingRules.ExitPosition,
                        (float)ProvingRules.BoundaryRadius
                    )
                    {
                        Abyssal = new(match.Id, 0, AbyssalMode.Cruiser, false, false, true),
                        Solid = false,
                    },
                ];
            });

    public IReadOnlyList<ProvingStanding> Standings(int matchType, int schedule) =>
        Live.Economy.Inspect(world =>
            Rank(world.Filter<SavedProvingMatch>(match => match.ScheduleId == schedule && match.MatchType == matchType))
        );

    private static ProvingStanding[] Rank(IEnumerable<SavedProvingMatch> matches) =>
        matches
            .Where(match => match.Winner.HasValue)
            .SelectMany(match => Members(match).Select(member => (member.PilotId, member.Team, match.Winner!.Value)))
            .GroupBy(result => result.PilotId)
            .Select(pilot => new ProvingStanding(
                pilot.Key,
                0,
                pilot.Count(result => result.Team == result.Value),
                pilot.Count(result => result.Value >= 0 && result.Team != result.Value),
                pilot.Count(result => result.Value < 0)
            ))
            .OrderByDescending(rank => rank.Wins)
            .ThenBy(rank => rank.Losses)
            .ThenBy(rank => rank.PilotId)
            .Select((rank, index) => rank with { Rank = index + 1 })
            .ToArray();

    private static Member[] Members(SavedProvingMatch match) => JsonSerializer.Deserialize<Member[]>(match.Participants)!;

    internal static bool InStalemate(WorldAction world, int system, long now) =>
        ProvingRules.IsArenaSystem(system)
        && FindMatch(world, system) is { Winner: null } match
        && now >= match.Deadline - ProvingRules.MatchDuration + ProvingRules.StalemateAt
        && now < match.Deadline;

    private static SavedProvingMatch? FindMatch(WorldAction world, int system) =>
        world.Filter<SavedProvingMatch>(match => match.SystemId == system && match.Active).SingleOrDefault();

    private static ProvingArena Arena(SavedProvingMatch match) => new(match.Id, match.SystemId, match.Deadline, match.Winner.HasValue);
}
