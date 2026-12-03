using Eden.Data.World.Industry;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Economy;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.World.Corporations;
using Eden.World.Economy;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Industry;

internal sealed partial class PilotIndustryStore
{
    private static decimal FacilityTax(WorldAction world, IndustryStation station, long pilot, StructureService service) =>
        station.Assembly is { } array ? AssemblyTax(array)
        : station.StructureServices is null ? EconomicRules.NpcFacilityTax
        : UpwellIndustryFees.Rate(world, PilotStructureStore.Require(world, station.Id), pilot, service)
            ?? throw new InvalidDataException("Your access lists do not allow this industry activity at the facility.");

    private static long? PayCharge(
        WorldAction world,
        long pilot,
        IndustryStation station,
        IndustryJob job,
        ManufacturingCharge charge,
        IndustryCorporationAccount? account,
        int? supplyCorporation,
        long now
    )
    {
        if (charge.TotalCents == 0)
        {
            return null;
        }
        var kind = job.Activity switch
        {
            IndustryActivity.Manufacturing => WalletEntryType.Manufacturing,
            IndustryActivity.Reaction => WalletEntryType.Reaction,
            _ => EntryType(job.Activity),
        };
        int? payerCorporation = account?.CorporationId ?? supplyCorporation;
        int walletKey = account?.Key ?? CorporationWalletRules.MasterKey;
        long balance = payerCorporation is int corporation
            ? CorporationWalletStore.Pay(world, corporation, station.OwnerId, job.Id, kind, -charge.TotalCents, now, walletKey)
            : EconomicStore.Pay(world, pilot, station.OwnerId, job.Id, kind, charge.TotalCents, now);
        if (station.StructureServices is not null)
        {
            long? credited = EconomicStore.PayFacilityTax(
                world,
                station.OwnerId,
                payerCorporation ?? pilot,
                job.Id,
                WalletEntryType.IndustryFacilityTax,
                charge.TaxCents,
                now
            );
            if (payerCorporation == station.OwnerId && walletKey == CorporationWalletRules.MasterKey && credited.HasValue)
            {
                balance = credited.Value;
            }
        }
        return supplyCorporation.HasValue ? null : balance;
    }
}
