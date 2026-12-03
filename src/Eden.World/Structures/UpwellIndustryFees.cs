using Eden.Data.World.AccessGroups;
using Eden.Data.World.Structures;
using Eden.Gameplay.Economy;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Structures;

[Injectable]
internal sealed class UpwellIndustryFees(WorldDatabase database) : IUpwellIndustryFees
{
    public IReadOnlyList<UpwellIndustryFee> Read(long pilotId, long profileId) =>
        WorldActionScope.Inspect(
            database,
            world =>
                Fees(world, StructureProfileFees.ManagedProfile(world, pilotId, profileId))
                    .Select(row => new UpwellIndustryFee(row.Kind, row.GroupId, row.BasisPoints))
                    .ToArray()
        );

    public IReadOnlyDictionary<StructureService, decimal> Quotes(
        long pilotId,
        long structureId,
        IReadOnlyList<StructureService> availableServices
    )
    {
        var applicable = availableServices.Where(service => UpwellIndustryFeeRules.Kind(service) is not null).ToArray();
        if (applicable.Length == 0)
        {
            return new Dictionary<StructureService, decimal>();
        }
        return WorldActionScope.Inspect(
            database,
            world =>
                world.Set<SavedStructure>().Find(structureId) is { } structure
                    ? applicable
                        .Select(service => (Service: service, Rate: Rate(world, structure, pilotId, service)))
                        .Where(quote => quote.Rate.HasValue)
                        .ToDictionary(quote => quote.Service, quote => quote.Rate!.Value)
                    : new Dictionary<StructureService, decimal>()
        );
    }

    internal static decimal? Rate(WorldAction world, SavedStructure structure, long pilotId, StructureService service)
    {
        if (UpwellIndustryFeeRules.Kind(service) is not { } kind)
        {
            return null;
        }
        if (StructureAccessProfileStore.ForStructure(world, structure) != structure.CorporationId)
        {
            return Fraction(StructureAccessProfileStore.Price(world, structure, pilotId, (StructureSetting)kind));
        }
        var rows = Fees(world, structure.CorporationId).Where(row => row.Kind == kind).ToArray();
        if (rows.Length == 0)
        {
            return kind == UpwellIndustryFeeKind.Reprocessing ? 0 : EconomicRules.NpcFacilityTax;
        }
        long? scaled = StructureProfileFees.Cost(world, pilotId, rows.Select(row => (row.GroupId, row.BasisPoints)));
        return Fraction(scaled);
    }

    private static decimal? Fraction(long? scaled) =>
        scaled / (decimal)(MarketDefinitions.CentsPerIsk * UpwellIndustryFeeRules.BasisPointsPerPercent * 100);

    internal static void Save(WorldAction world, int corporationId, IReadOnlyList<UpwellIndustryFee> fees)
    {
        if (
            fees.Any(fee =>
                !Enum.IsDefined(fee.Kind)
                || fee.GroupId < 0
                || fee.BasisPoints < 0
                || fee.BasisPoints > UpwellIndustryFeeRules.MaximumPercent(fee.Kind) * UpwellIndustryFeeRules.BasisPointsPerPercent
            )
            || fees.DistinctBy(fee => (fee.Kind, fee.GroupId)).Count() != fees.Count
        )
        {
            throw new InvalidDataException("Choose one valid rate per industry service and access list.");
        }
        var saved = Fees(world, corporationId).ToDictionary(row => (row.Kind, row.GroupId));
        foreach (var fee in fees)
        {
            if (fee.GroupId != 0 && world.Set<SavedAccessGroup>().Find(fee.GroupId) is null)
            {
                throw new InvalidDataException("Unknown industry fee access list.");
            }
            if (saved.Remove((fee.Kind, fee.GroupId), out var row))
            {
                row.BasisPoints = fee.BasisPoints;
            }
            else
            {
                world.Add(
                    new SavedStructureIndustryFee
                    {
                        CorporationId = corporationId,
                        GroupId = fee.GroupId,
                        Kind = fee.Kind,
                        BasisPoints = fee.BasisPoints,
                    }
                );
            }
        }
        world.RemoveRange(saved.Values);
    }

    private static SavedStructureIndustryFee[] Fees(WorldAction world, int corporationId) =>
        world
            .Filter<SavedStructureIndustryFee>(row => row.CorporationId == corporationId)
            .OrderBy(row => row.Kind)
            .ThenBy(row => row.GroupId)
            .ToArray();
}
