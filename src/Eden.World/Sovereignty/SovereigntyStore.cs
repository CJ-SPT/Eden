using System.Collections.Immutable;
using Eden.Data.Catalog;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Sovereignty;

[Injectable(InjectionType.Singleton)]
internal sealed class SovereigntyStore(WorldDatabase database) : ISovereignty
{
    private static readonly CatalogDefinition<ImmutableDictionary<int, ImmutableArray<CatalogSystemDefinition>>> s_mapScopes = new(
        "sovereignty/map-scopes",
        (catalog, _) =>
        {
            var systems = catalog.Definitions.Systems.Values.OrderBy(row => row.Id).ToArray();
            return systems
                .Select(row => (LocationId: row.ConstellationId, System: row))
                .Concat(systems.Select(row => (LocationId: row.RegionId, System: row)))
                .GroupBy(entry => entry.LocationId)
                .ToImmutableDictionary(group => group.Key, group => group.Select(entry => entry.System).ToImmutableArray());
        },
        Estimate: groups => groups.Values.Sum(rows => 64 + 8L * rows.Length)
    );

    private LiveWorld Resident =>
        LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Sovereignty requires an active resident world.");

    public SovereigntyClaim? Read(int systemId) =>
        Resident.Economy.Inspect(world => world.Set<SavedSovereigntyClaim>().Find(systemId) is { } row ? Snapshot(row) : null);

    public IReadOnlyList<SovereigntyClaim> List(int allianceId) =>
        Resident.Economy.Inspect(world =>
            (IReadOnlyList<SovereigntyClaim>)
                world
                    .Filter<SavedSovereigntyClaim>(row => row.AllianceId == allianceId)
                    .OrderBy(row => row.SystemId)
                    .Select(Snapshot)
                    .ToImmutableArray()
        );

    public SovereigntySystem? System(int systemId) => System(database.Catalog, systemId);

    public IReadOnlyList<SovereigntyOwnershipChange> RecentOwnershipChanges() => Resident.Economy.RecentSovereigntyOwnershipChanges();

    internal static void RecordOwnershipChange(WorldAction world, int system, int? owner, int? oldOwner, long changedAt) =>
        world.Add(
            new SavedSovereigntyOwnershipChange
            {
                Id = world.Next(SovereigntyOwnershipHistorySchema.Table),
                SystemId = system,
                OwnerId = owner,
                OldOwnerId = oldOwner,
                ChangedAt = changedAt,
            }
        );

    public IReadOnlyList<SovereigntyMapSystem> CurrentMapData(int locationId)
    {
        var catalog = database.Catalog;
        ImmutableArray<CatalogSystemDefinition> systems = catalog.Systems.TryGetValue(locationId, out var system)
            ? [system]
            : catalog.GlobalDefinition(s_mapScopes).GetValueOrDefault(locationId, []);
        if (systems.IsEmpty)
        {
            return [];
        }
        return Resident.Economy.Inspect(world =>
        {
            var claims = world.Set<SavedSovereigntyClaim>();
            return systems
                .Select(row => new SovereigntyMapSystem(
                    row.Id,
                    row.ConstellationId,
                    row.RegionId,
                    claims.Find(row.Id) is { } claim ? Snapshot(claim) : null
                ))
                .ToArray();
        });
    }

    internal static SovereigntySystem? System(CatalogProvider catalog, int systemId)
    {
        var row = catalog.Find(CatalogData.Sde.MapSolarSystems, (long)systemId);
        if (
            row is null
            || row.RegionID is not > 0 or > int.MaxValue
            || row.ConstellationID is not > 0
            || row.SecurityStatus is not { } security
        )
        {
            return null;
        }
        var constellation = catalog.Find(CatalogData.Sde.MapConstellations, row.ConstellationID.Value);
        var region = catalog.Find(CatalogData.Sde.MapRegions, row.RegionID.Value);
        if (constellation is null || region is null || constellation.RegionID != row.RegionID)
        {
            return null;
        }
        bool allowed =
            row.DisallowedAnchorCategories?.Contains(SovereigntyRules.SovereigntyCategoryId) != true
            && row.DisallowedAnchorGroups?.Contains(SovereigntyRules.HubGroupId) != true;
        // NPC nullsec commonly inherits faction ownership. Serpentis Prime, for
        // example, has a faction on its constellation but neither system nor region.
        long? faction = row.FactionID ?? constellation.FactionID ?? region.FactionID;
        return new(systemId, checked((int)row.RegionID.Value), security, faction, allowed);
    }

    private static SovereigntyClaim Snapshot(SavedSovereigntyClaim row) =>
        new(row.SystemId, row.HubId, row.CorporationId, row.AllianceId, row.ClaimedAt);
}
