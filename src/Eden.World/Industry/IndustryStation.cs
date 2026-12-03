using Eden.Data.Catalog;
using Eden.Data.World.Structures;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;

namespace Eden.World.Industry;

internal sealed record IndustryStation(
    long Id,
    int TypeId,
    int OwnerId,
    int SolarSystemId,
    int OperationId,
    IReadOnlyList<StructureService>? StructureServices = null,
    IReadOnlyList<StructureModule>? Equipment = null,
    SavedStarbaseAssembly? Assembly = null
)
{
    internal static IndustryStation From(CatalogStationDefinition station) =>
        new(station.Id, station.TypeId, station.OwnerId, station.SolarSystemId, station.OperationId);

    internal static IndustryStation From(StructureSnapshot structure) =>
        new(
            structure.Id,
            structure.Profile.TypeId,
            structure.CorporationId,
            structure.SystemId,
            0,
            structure.Services,
            structure.Equipment
        );

    internal static IndustryStation From(SavedStarbaseAssembly array) =>
        new(
            array.Id,
            StarbaseAssemblyRules.AmmunitionArray,
            array.CorporationId,
            array.SystemId,
            0,
            array.State == StarbasePositionState.Online ? [StructureService.Manufacturing, StructureService.BasicManufacturing] : [],
            Assembly: array
        );
}
