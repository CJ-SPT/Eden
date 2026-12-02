using Eden.Data.World.AccessGroups;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Structures;

[Injectable]
internal sealed class UpwellMarketFees(WorldDatabase database) : IUpwellMarketFees
{
    public IReadOnlyList<UpwellMarketFee> Read(long pilotId, long profileId) =>
        WorldActionScope.Inspect(
            database,
            world =>
                Fees(world, StructureProfileFees.ManagedProfile(world, pilotId, profileId))
                    .Select(row => new UpwellMarketFee(row.GroupId, row.BasisPoints))
                    .ToArray()
        );

    public decimal? Quote(long pilotId, long structureId) =>
        Quotes(pilotId, [structureId]).TryGetValue(structureId, out decimal rate) ? rate : null;

    public IReadOnlyDictionary<long, decimal> Quotes(long pilotId, IReadOnlyList<long> structureIds)
    {
        if (structureIds.Count == 0)
        {
            return new Dictionary<long, decimal>();
        }
        using var catalog = new CatalogDbContext(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
                structureIds
                    .Distinct()
                    .Select(id =>
                        (
                            Id: id,
                            Rate: world.Set<SavedStructure>().Find(id) is { } structure
                                ? AvailableRate(world, catalog, structure, pilotId)
                                : null
                        )
                    )
                    .Where(row => row.Rate.HasValue)
                    .ToDictionary(row => row.Id, row => row.Rate!.Value)
        );
    }

    internal static decimal? AvailableRate(WorldAction world, CatalogDbContext catalog, SavedStructure structure, long pilotId)
    {
        if (
            !StructureRules.Operational(structure.State)
            || StructureCatalog.Read(catalog, structure.TypeId) is not { } profile
            || !StructureRules.CanDock(profile, structure.State, FleetDefinitions.CapsuleGroup)
            || !PilotStructureStore.ServiceAccess(world, catalog, structure, pilotId)
            || !world
                .Filter<SavedStructureService>(module => module.StructureId == structure.Id && module.Online)
                .AsEnumerable()
                .Any(module =>
                    world.Set<OwnedItem>().Find(module.ItemId) is { } item
                    && StructureCatalog.Service(catalog, item.TypeId).Services.Contains(StructureService.Market)
                )
        )
        {
            return null;
        }
        if (StructureAccessProfileStore.ForStructure(world, structure) != structure.CorporationId)
        {
            return Fraction(StructureAccessProfileStore.Price(world, structure, pilotId, StructureSetting.MarketTax));
        }
        var fees = Fees(world, structure.CorporationId);
        if (fees.Length == 0)
        {
            // Default broker rate matches the local EVE.js structure market reference.
            return 0.01m;
        }
        long? scaled = StructureProfileFees.Cost(world, pilotId, fees.Select(fee => (fee.GroupId, fee.BasisPoints)));
        return Fraction(scaled);
    }

    private static decimal? Fraction(long? scaled) =>
        scaled / (decimal)(MarketDefinitions.CentsPerIsk * IUpwellMarketFees.BasisPointsPerPercent * 100);

    internal static void Save(WorldAction world, int corporation, IReadOnlyList<UpwellMarketFee> fees)
    {
        if (
            fees.Any(fee => fee.GroupId < 0 || fee.BasisPoints is < 0 or > IUpwellMarketFees.MaximumBasisPoints)
            || fees.DistinctBy(fee => fee.GroupId).Count() != fees.Count
        )
        {
            throw new InvalidDataException("Choose one market broker rate per access list.");
        }
        var saved = Fees(world, corporation).ToDictionary(row => row.GroupId);
        foreach (var fee in fees)
        {
            if (fee.GroupId != 0 && world.Set<SavedAccessGroup>().Find(fee.GroupId) is null)
            {
                throw new InvalidDataException("Unknown market fee access list.");
            }
            if (saved.Remove(fee.GroupId, out var row))
            {
                row.BasisPoints = fee.BasisPoints;
            }
            else
            {
                world.Add(
                    new SavedStructureMarketFee
                    {
                        CorporationId = corporation,
                        GroupId = fee.GroupId,
                        BasisPoints = fee.BasisPoints,
                    }
                );
            }
        }
        world.RemoveRange(saved.Values);
    }

    private static SavedStructureMarketFee[] Fees(WorldAction world, int corporation) =>
        world.Filter<SavedStructureMarketFee>(row => row.CorporationId == corporation).OrderBy(row => row.GroupId).ToArray();
}
