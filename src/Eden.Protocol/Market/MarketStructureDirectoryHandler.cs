using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;

namespace Eden.Protocol.Market;

[Injectable]
internal sealed class MarketStructureDirectoryHandler(
    IPilotStructures structures,
    IUpwellCloneFees cloneFees,
    IUpwellOfficeFees officeFees,
    IUpwellMarketFees marketFees,
    IUpwellIndustryFees industryFees
) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "structureDirectory" || method != "GetMyCharacterStructures")
        {
            return PilotCallResult.Unsupported;
        }
        if (args.Length != 0 || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("The character structure directory does not accept arguments.");
        }
        long pilot = context.Pilot.PilotId;
        var dockable = structures.List(pilot).Where(s => structures.HasService(pilot, s.Id, StructureService.Docking)).ToArray();
        var fees = cloneFees.Quotes(
            pilot,
            dockable.Where(s => s.Services.Contains(StructureService.JumpClone)).Select(s => s.Id).ToArray()
        );
        var rents = officeFees.Quotes(
            pilot,
            dockable.Where(s => s.Services.Contains(StructureService.Offices)).Select(s => s.Id).ToArray()
        );
        var rates = marketFees.Quotes(pilot, dockable.Where(s => s.Services.Contains(StructureService.Market)).Select(s => s.Id).ToArray());
        return new StructureDirectoryReply(
            dockable
                .Select(s =>
                {
                    var available = structures.AvailableServices(pilot, s.Id);
                    return new StructureInfoReply(s, true, NativeInstance: false)
                    {
                        AvailableServices = available,
                        IndustryRates = industryFees.Quotes(pilot, s.Id, available),
                        CloneFeeCents = fees.TryGetValue(s.Id, out long fee) ? fee : null,
                        OfficeFeeCents = rents.TryGetValue(s.Id, out long rent) ? rent : null,
                        MarketRate = rates.TryGetValue(s.Id, out decimal rate) ? rate : null,
                    };
                })
                .ToArray()
        );
    }
}
