using Eden.Gameplay.Agents;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;

namespace Eden.World.Agents;

internal static class WarpathLandmarkCatalog
{
    // Build 3662168: Saisio's Abagawa Stargate and the statue in the mounted memorial room.
    private const long MonumentDungeon = 8538;
    private const string MonumentRoom = "27079";
    private const string MonumentObject = "1066639";
    private const int Abagawa = 30_000_147;
    private const long AbagawaGate = 50_002_751;

    private sealed record Landmark(StaticSpaceObject? Contact);

    private static readonly CatalogDefinition<Landmark> s_landmark = new("warpath-saisio-landmark", (catalog, _) => new(Load(catalog)));

    internal static StaticSpaceObject? Read(CatalogDbContext catalog) => catalog.GlobalDefinition(s_landmark).Contact;

    internal static StaticSpaceObject? Read(CatalogProvider catalog) => catalog.GlobalDefinition(s_landmark).Contact;

    private static StaticSpaceObject? Load(CatalogDbContext catalog)
    {
        var model = catalog
            .Read(CatalogData.Client.Dungeons, MonumentDungeon)
            ?.Rooms?.GetValueOrDefault(MonumentRoom)
            ?.Objects?.GetValueOrDefault(MonumentObject);
        if (
            model is not { TypeID: WarpathLandmark.TypeId, Position: { X: double x, Y: double y, Z: double z } }
            || catalog.FittingType(WarpathLandmark.TypeId)
                is not { CategoryId: (int)InventoryCategory.Celestial, Radius: double and > 0 and var radius } type
        )
        {
            return null;
        }
        var offset = new SpacePosition(x, y, z);
        var gate = SystemObjects
            .Geometry(catalog, WarpathLandmark.SystemId)
            .SingleOrDefault(contact => contact.Id == AbagawaGate && contact.DestinationSystemId == Abagawa);
        if (gate is null || !double.IsFinite(offset.Length) || !double.IsFinite(radius) || radius > float.MaxValue)
        {
            return null;
        }
        // Eden anchors the mounted room-local offset at the published system gate.
        return new(WarpathLandmark.ObjectId, type.Id, type.GroupId, type.CategoryId, 1, gate.Position + offset, (float)radius)
        {
            Name = type.Name,
            Solid = false,
        };
    }
}
