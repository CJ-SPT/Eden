using Eden.Data.World.AccessGroups;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Structures;

[Injectable]
internal sealed class UpwellOfficeFees(WorldDatabase database, TimeProvider clock) : IUpwellOfficeFees
{
    public IReadOnlyList<UpwellOfficeFee> Read(long pilotId, long profileId) =>
        WorldActionScope.Inspect(
            database,
            world =>
                Fees(world, StructureProfileFees.ManagedProfile(world, pilotId, profileId))
                    .Select(row => new UpwellOfficeFee(row.GroupId, row.Isk))
                    .ToArray()
        );

    public void Save(
        long pilotId,
        long profileId,
        IReadOnlyList<UpwellOfficeFee>? fees,
        IReadOnlyList<UpwellCloneFee>? cloneFees = null,
        IReadOnlyList<UpwellMarketFee>? marketFees = null,
        IReadOnlyList<UpwellIndustryFee>? industryFees = null
    )
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Structure office fees require the resident world.");
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        int corporation = StructureProfileFees.ManagedProfile(world, pilotId, profileId);
        if (fees is not null)
        {
            Save(world, corporation, fees);
        }
        if (cloneFees is not null)
        {
            StructureCloneFees.Save(world, corporation, cloneFees);
        }
        if (marketFees is not null)
        {
            UpwellMarketFees.Save(world, corporation, marketFees);
        }
        if (industryFees is not null)
        {
            UpwellIndustryFees.Save(world, corporation, industryFees);
        }
        world.Commit();
    }

    internal static void Save(WorldAction world, int corporation, IReadOnlyList<UpwellOfficeFee> fees)
    {
        if (
            fees.Any(fee => fee.GroupId < 0 || fee.Isk is < 0 or > IUpwellOfficeFees.MaximumIsk)
            || fees.DistinctBy(fee => fee.GroupId).Count() != fees.Count
        )
        {
            throw new InvalidDataException("Choose a valid office fee for each access list.");
        }
        var saved = Fees(world, corporation).ToDictionary(row => row.GroupId);
        foreach (var fee in fees)
        {
            if (fee.GroupId != 0 && world.Set<SavedAccessGroup>().Find(fee.GroupId) is null)
            {
                throw new InvalidDataException("Unknown office fee access list.");
            }
            if (saved.Remove(fee.GroupId, out var existing))
            {
                existing.Isk = fee.Isk;
            }
            else
            {
                world.Add(
                    new SavedStructureOfficeFee
                    {
                        CorporationId = corporation,
                        GroupId = fee.GroupId,
                        Isk = fee.Isk,
                    }
                );
            }
        }
        world.RemoveRange(saved.Values);
    }

    public long? Quote(long pilotId, long structureId) =>
        Quotes(pilotId, [structureId]).TryGetValue(structureId, out long fee) ? fee : null;

    public IReadOnlyDictionary<long, long> Quotes(long pilotId, IReadOnlyList<long> structureIds)
    {
        Dictionary<long, long> prices = [];
        if (structureIds.Count == 0)
        {
            return prices;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        WorldActionScope.Inspect(
            database,
            world =>
            {
                long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
                foreach (long id in structureIds.Distinct())
                {
                    if (
                        world.Set<SavedStructure>().Find(id) is { } structure
                        && (structure.UnanchorAt is null || structure.UnanchorAt > now)
                        && AvailableCost(world, catalog, structure, pilotId) is long price
                    )
                    {
                        prices.Add(id, price);
                    }
                }
            }
        );
        return prices;
    }

    internal static long? AvailableCost(WorldAction world, CatalogDbContext catalog, SavedStructure structure, long pilotId)
    {
        if (
            world is not EconomyTransaction
            || StructureCatalog.Read(catalog, structure.TypeId) is not { } profile
            || !StructureRules.CanDock(profile, structure.State, 0)
            || !PilotStructureStore.ServiceAccess(world, catalog, structure, pilotId)
        )
        {
            return null;
        }
        if (StructureAccessProfileStore.ForStructure(world, structure) != structure.CorporationId)
        {
            return StructureAccessProfileStore.Price(world, structure, pilotId, StructureSetting.RentOffice);
        }
        var fees = Fees(world, structure.CorporationId);
        // EVE.js officeManagerService uses zero when a structure has no configured office fee.
        return fees.Length == 0 ? 0 : StructureProfileFees.Cost(world, pilotId, fees.Select(row => (row.GroupId, row.Isk)));
    }

    private static SavedStructureOfficeFee[] Fees(WorldAction world, int corporation) =>
        world.Filter<SavedStructureOfficeFee>(row => row.CorporationId == corporation).OrderBy(row => row.GroupId).ToArray();
}
