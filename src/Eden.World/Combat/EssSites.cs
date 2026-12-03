using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Sovereignty;
using Eden.World.Catalog;
using Eden.World.Sovereignty;

namespace Eden.World.Combat;

internal static class EssSites
{
    private const long BankIdBase = 8_440_000_000_000_000;
    private const long BeaconIdBase = 8_450_000_000_000_000;
    private const double Au = 149_597_870_700;
    private const double BankPocketDistance = 314_580_300;
    private const int Dungeon = 8872;
    private const long GateObject = 1091848;
    private const long ArrivalObject = 1091849;
    private const long BankObject = 1091850;
    private static readonly SpacePosition GateDirection = new(0, 0, 1);
    private static readonly CatalogDefinition<EssSite?> Sites = new("ess-physical-site", Load);
    private static readonly CatalogDefinition<InventoryTypeList?> ShipLists = new(
        "ess-allowed-ships",
        (catalog, id) => catalog.Definitions.Find(CatalogData.Client.Typelist, (long)id) is null ? null : CatalogTypeLists.Read(catalog, id)
    );

    internal static EssSite? Read(CatalogProvider catalog, int systemId) => catalog.Definition(Sites, systemId);

    internal static bool Allows(CatalogProvider catalog, int list, int typeId) =>
        catalog.Definition(ShipLists, list) is { } types
        && catalog.Items.GetValueOrDefault(typeId) is { } type
        && types.Contains(typeId, type.GroupId, type.CategoryId);

    private static EssSite? Load(CatalogDbContext catalog, int systemId)
    {
        if (
            SovereigntyStore.System(catalog.Definitions, systemId) is not { } system
            || !SovereigntyRules.CanClaim(system)
            || catalog.Definitions.Definition(ShipLists, EssRules.GateShipList) is null
            || catalog.Definitions.Definition(ShipLists, EssRules.LinkShipList) is null
            || catalog.FittingType(EssRules.BankType) is not { } bankType
            || catalog.FittingType(EssRules.GateType) is not { } gateType
            || catalog.FittingType(EssRules.BeaconType) is not { } beaconType
        )
        {
            return null;
        }
        var dungeon = catalog.Definitions.Find(CatalogData.Client.Dungeons, (long)Dungeon);
        var objects = dungeon
            ?.Rooms?.Values.Where(room => room.Objects is not null)
            .SelectMany(room => room.Objects!.Values)
            .ToDictionary(item => item.ObjectID.GetValueOrDefault());
        if (
            dungeon?.Connections?.Any(connection =>
                connection.FromObjectID == GateObject && connection.AllowedShipsList == EssRules.GateShipList
            ) != true
            || objects?.GetValueOrDefault(GateObject)?.Position is not { X: double gateX, Y: double gateY, Z: double gateZ }
            || objects.GetValueOrDefault(ArrivalObject)?.Position is not { X: double arrivalX, Y: double arrivalY, Z: double arrivalZ }
            || objects.GetValueOrDefault(BankObject)?.Position is not { X: double bankX, Y: double bankY, Z: double bankZ }
        )
        {
            return null;
        }

        // The client ships the site object types and ship lists, not its per-system coordinates.
        // Place the beacon at least three AU beyond the static system geometry and the pocket off grid.
        double edge = SystemObjects.Geometry(catalog, systemId).Select(point => point.Position.X + point.Radius).DefaultIfEmpty(0).Max();
        SpacePosition entry = new(Math.Max(0, edge) + 3 * Au, 0, 0);
        var pocket = entry + GateDirection * BankPocketDistance;
        var bankPosition = pocket + new SpacePosition(bankX, bankY, bankZ);
        var beacon = new StaticSpaceObject(
            BeaconIdBase + systemId,
            EssRules.BeaconType,
            beaconType.GroupId,
            beaconType.CategoryId,
            1,
            entry,
            0
        )
        {
            Name = "Encounter Surveillance System",
            Solid = false,
        };
        var gate = new StaticSpaceObject(
            EssRules.GateIdBase + systemId,
            EssRules.GateType,
            gateType.GroupId,
            gateType.CategoryId,
            1,
            entry + new SpacePosition(gateX, gateY, gateZ),
            (float)(gateType.Radius ?? 0)
        )
        {
            Name = "Acceleration Gate",
            IsGlobal = false,
            AccelerationGateDirection = GateDirection,
            DungeonObjectId = GateObject,
        };
        var bank = new StaticSpaceObject(
            BankIdBase + systemId,
            EssRules.BankType,
            bankType.GroupId,
            bankType.CategoryId,
            1,
            bankPosition,
            (float)(bankType.Radius ?? 0)
        )
        {
            IsGlobal = false,
            Name = "Encounter Surveillance System",
        };
        return new(systemId, beacon, gate, bank, pocket + new SpacePosition(arrivalX, arrivalY, arrivalZ));
    }
}
