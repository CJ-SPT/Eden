using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Corporations;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Structures;

[Injectable]
internal sealed class StructureHandler(
    IPilotStructures structures,
    IPlayerCorporations corporations,
    IStructureReinforcementDefaults reinforcementDefaults,
    TimeProvider clock,
    IStructureContacts contacts,
    ISystemObjects systemObjects,
    ICorporationWars wars,
    IUpwellCloneFees cloneFees,
    IUpwellOfficeFees officeFees,
    IUpwellMarketFees marketFees,
    IUpwellIndustryFees industryFees,
    ICapitalNavigation? capitalNavigation = null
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
        if (service == "corpRegistry" && method is "GetStructureReinforceDefault" or "SetStructureReinforceDefault")
        {
            return ReinforcementDefault(context.Pilot.PilotId, method, args, keywords);
        }
        if (service == "structureHangarViewMgr" && method == "GetMyHangarViewState")
        {
            return
                args.Length == 0
                && keywords is not { Count: > 0 }
                && context.Pilot.InStructure
                && structures.Read(context.Pilot.PilotId, context.Pilot.DockedLocationId) is { } hangar
                ? new StructureHangarReply(hangar)
                : PilotCallResult.None;
        }
        if (service == "structureProfiles" && method == "GetProfiles" && args.Length == 0 && keywords is not { Count: > 0 })
        {
            var identity = corporations.Identity(context.Pilot.PilotId);
            return
                (
                    identity.Roles
                    & (long)(
                        Eden.Gameplay.Corporations.CorporationRole.StationManager | Eden.Gameplay.Corporations.CorporationRole.Director
                    )
                ) != 0
                ? new BlueList<StructureAccessProfileReply>([new(identity.Id)])
                : new BlueList<StructureAccessProfileReply>([]);
        }
        if (service == "structureProfiles" && method is "GetProfileSettings" or "SaveProfileSettings")
        {
            return FeeProfile(context, method, args, keywords);
        }
        if (
            service == "ship"
            && method == "Scoop"
            && args is [long recovered]
            && recovered >= StructureRules.FirstStructureId
            && structures.Read(context.Pilot.PilotId, recovered) is not null
        )
        {
            try
            {
                Notify(context, structures.Recover(context.Pilot.PilotId, recovered));
                SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.CargoScooped);
                return PilotCallResult.None;
            }
            catch (InvalidDataException error)
            {
                return new PilotCallResult.Failure(error.Message);
            }
        }
        if (service is not ("structureDirectory" or "structureDeployment" or "structureSettings"))
        {
            return PilotCallResult.Unsupported;
        }
        // The station directory retains NPC CharacterHasService and the market directory retains its character read.
        if (
            service == "structureSettings" && method == "CharacterHasService"
            || service == "structureDirectory" && method == "GetMyCharacterStructures"
        )
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Unexpected structure arguments.");
            }
            long pilot = context.Pilot.PilotId;
            if (service == "structureDirectory" && method is "GetMyAccessibleOnlineCynoBeaconStructures" or "GetSolarSystemsWithBeacons")
            {
                if (args.Length != 0)
                {
                    return new PilotCallResult.Failure("Cynosural beacon directory calls do not accept arguments.");
                }
                return method == "GetMyAccessibleOnlineCynoBeaconStructures"
                    ? new BlueList<StructureCynoBeaconRow>(
                        capitalNavigation?.AccessibleBeacons(pilot).Select(beacon => new StructureCynoBeaconRow(beacon)).ToArray() ?? []
                    )
                    : new BlueList<int>(
                        capitalNavigation?.AccessibleBeacons(null).Select(beacon => beacon.SystemId).Distinct().Order().ToArray() ?? []
                    );
            }
            if (service == "structureDirectory" && method == "GetStructureMapData")
            {
                if (args is not [long systemId] || systemId is <= 0 or > int.MaxValue)
                {
                    return new PilotCallResult.Failure("Choose a valid solar system for structure map data.");
                }
                var mapped = structures.List(pilot, (int)systemId).Where(s => s.State != StructureState.Unanchored).ToArray();
                // Native map rows attach deployed structures to the system's sun (celestial group 6).
                const int sunGroupId = 6;
                int? sun =
                    mapped.Length == 0
                        ? null
                        : checked((int?)systemObjects.Load((int)systemId).FirstOrDefault(body => body.GroupId == sunGroupId)?.Id);
                return new StructureMapReply(clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(), mapped, sun);
            }
            if (service == "structureDirectory" && method == "GetMyDockableStructures")
            {
                int system = args switch
                {
                    [] => context.Pilot.SystemId,
                    [long requested] when requested is > 0 and <= int.MaxValue => (int)requested,
                    _ => throw new InvalidDataException("Choose a valid solar system for dockable structures."),
                };
                return new BlueList<long>(
                    structures
                        .List(pilot, system)
                        .Where(s => structures.HasService(pilot, s.Id, StructureService.Docking))
                        .Select(s => s.Id)
                        .ToArray()
                );
            }
            if (service == "structureDirectory" && method == "CheckMyDockingAccessToStructures")
            {
                if (args is not [List<object?> requested] || requested.Any(id => id is not long value || value <= 0))
                {
                    throw new InvalidDataException("Supply a list of positive structure IDs.");
                }
                return new BlueList<long>(
                    requested.Cast<long>().Distinct().Where(id => structures.HasService(pilot, id, StructureService.Docking)).ToArray()
                );
            }
            if (service == "structureDeployment")
            {
                StructureResult result = (method, args) switch
                {
                    ("Anchor", _) => structures.Deploy(pilot, Deployment(context, args)),
                    ("Unanchor", [long id]) => structures.Unanchor(pilot, id),
                    ("CancelUnanchor", [long id]) => structures.Unanchor(pilot, id, true),
                    ("RenameStructure", [long id, string or byte[]]) => structures.Rename(pilot, id, BlueMarshal.Text(args[1])),
                    _ => throw new InvalidDataException("Invalid structure deployment request."),
                };
                Notify(context, result);
                if (method == "Anchor")
                {
                    SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.Launching);
                }
                if (context.Pilot.Position is not null)
                {
                    context.Flight.RefreshStructures(contacts.Contacts(context.Pilot.SystemId));
                }
                return PilotCallResult.None;
            }
            if (service == "structureSettings")
            {
                if (method == "CharacterHasSetting")
                {
                    if (args is not [long structureId, long setting] || structureId <= 0 || setting is < 0 or > int.MaxValue)
                    {
                        throw new InvalidDataException("Choose a valid structure and access setting.");
                    }
                    if ((StructureSetting)setting == StructureSetting.CanControl)
                    {
                        return structures.CanControl(pilot, structureId);
                    }
                    return StructureSettingAccess.Service((StructureSetting)setting) is { } required
                        && structures.HasService(pilot, structureId, required);
                }
                if (args is [long id] && method == "CharacterGetServices")
                {
                    var s = structures.Read(pilot, id);
                    if (s is null || !structures.HasService(pilot, id, StructureService.Docking))
                    {
                        return new StructureServicesReply([]);
                    }
                    long? cloneFee = s.Services.Any(StructureServicesReply.IsCloneBayService) ? cloneFees.Quote(pilot, id) : null;
                    long? officeFee = s.Services.Contains(StructureService.Offices) ? officeFees.Quote(pilot, id) : null;
                    return new StructureServicesReply(s.Services, cloneFee, officeFee, marketFees.Quote(pilot, id));
                }
                if (args is [long settingStructure, long requested] && Enum.IsDefined(typeof(StructureService), checked((int)requested)))
                {
                    var requestedService = (StructureService)requested;
                    if (requestedService == StructureService.Market)
                    {
                        decimal? rate = marketFees.Quote(pilot, settingStructure);
                        return method switch
                        {
                            "CharacterGetService" => rate.HasValue ? (double)(rate.Value * 100) : PilotCallResult.None,
                            "CharacterCheckService" => rate.HasValue
                                ? PilotCallResult.None
                                : new PilotCallResult.Failure("The structure market is offline or access is denied."),
                            _ => PilotCallResult.Unsupported,
                        };
                    }
                    bool office = requestedService == StructureService.Offices;
                    bool priced = office || StructureServicesReply.IsCloneBayService(requestedService);
                    long? fee =
                        office ? officeFees.Quote(pilot, settingStructure)
                        : priced ? cloneFees.Quote(pilot, settingStructure)
                        : null;
                    bool allowed = priced ? fee.HasValue : structures.HasService(pilot, settingStructure, requestedService);
                    if (
                        method == "CharacterCheckService"
                        && office
                        && !allowed
                        && structures.Read(pilot, settingStructure) is { } structure
                    )
                    {
                        return new PilotCallResult.NamedFailure(
                            "StructureCorpOfficesDenied",
                            new CorporationOfficeAccessDeniedValues(structure.Name)
                        );
                    }
                    return method switch
                    {
                        "CharacterGetService" => allowed ? (double)(fee ?? 0) / MarketDefinitions.CentsPerIsk : PilotCallResult.None,
                        "CharacterCheckService" => allowed
                            ? PilotCallResult.None
                            : new PilotCallResult.Failure("This structure service is unavailable or access is denied."),
                        _ => PilotCallResult.Unsupported,
                    };
                }
                return PilotCallResult.Unsupported;
            }
            if (method == "GetStructureDescription" && args is [long descriptionId])
            {
                return structures.Read(pilot, descriptionId)?.Description ?? "";
            }
            if (method == "SetStructureDescription" && args is [long descriptionId2, string or byte[]])
            {
                Notify(context, structures.Describe(pilot, descriptionId2, BlueMarshal.Text(args[1])));
                return PilotCallResult.None;
            }
            IReadOnlyList<StructureSnapshot>? list = (method, args) switch
            {
                ("GetStructureInfo", [long id]) => structures.Read(pilot, id) is { } s ? [s] : [],
                ("GetMyCorporationStructures" or "GetCorporationStructures", []) => structures
                    .List(pilot)
                    .Where(s => s.CorporationId == context.Pilot.CorpId)
                    .ToArray(),
                ("GetStructuresInSystem" or "GetSolarsystemStructures", [long system]) when system is > 0 and <= int.MaxValue =>
                    structures.List(pilot, (int)system),
                ("GetStructures", [List<object?> ids]) when ids.All(i => i is long) => structures
                    .List(pilot)
                    .Where(s => ids.Contains(s.Id))
                    .ToArray(),
                _ => null,
            };
            if (list is null)
            {
                return PilotCallResult.Unsupported;
            }
            var warIds = wars.HeadquartersWars(list.Select(structure => structure.Id).ToArray());
            var fees = cloneFees.Quotes(
                pilot,
                list.Where(structure => structure.Services.Contains(StructureService.JumpClone)).Select(structure => structure.Id).ToArray()
            );
            var rents = officeFees.Quotes(
                pilot,
                list.Where(structure => structure.Services.Contains(StructureService.Offices)).Select(structure => structure.Id).ToArray()
            );
            var rates = marketFees.Quotes(pilot, list.Where(s => s.Services.Contains(StructureService.Market)).Select(s => s.Id).ToArray());
            var entries = list.Select(s => new StructureInfoReply(s, structures.HasService(pilot, s.Id, StructureService.Docking))
                {
                    CloneFeeCents = fees.TryGetValue(s.Id, out long fee) ? fee : null,
                    OfficeFeeCents = rents.TryGetValue(s.Id, out long rent) ? rent : null,
                    MarketRate = rates.TryGetValue(s.Id, out decimal rate) ? rate : null,
                    WarIds = warIds.GetValueOrDefault(s.Id) ?? [],
                })
                .ToArray();
            return method == "GetStructureInfo"
                ? entries.FirstOrDefault() is { } entry
                    ? entry
                    : PilotCallResult.None
                : new StructureDirectoryReply(entries);
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult FeeProfile(PilotCallContext context, string method, object?[] args, Dictionary<string, object?>? keywords)
    {
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Unexpected structure profile arguments.");
            }
            long pilot = context.Pilot.PilotId;
            switch (method, args)
            {
                case ("GetProfileSettings", [long profile]):
                    return new StructureFeeSettings(
                        officeFees.Read(pilot, profile),
                        cloneFees.Read(pilot, profile),
                        marketFees.Read(pilot, profile),
                        industryFees.Read(pilot, profile)
                    );
                case ("SaveProfileSettings", [long profile, List<object?> rows]):
                    List<UpwellOfficeFee> offices = [];
                    List<UpwellCloneFee> clones = [];
                    List<UpwellMarketFee> markets = [];
                    List<UpwellIndustryFee> industries = [];
                    foreach (var row in rows)
                    {
                        switch (BlueRead.Tuple(row, 3))
                        {
                            case [(long)StructureSetting.RentOffice, var isk, long group]:
                                offices.Add(new(group, FeeIsk(isk, IUpwellOfficeFees.MaximumIsk, "office rental")));
                                break;
                            case [(long)StructureSetting.CloneBayTax, var isk, long group]:
                                clones.Add(new(group, FeeIsk(isk, IUpwellCloneFees.MaximumIsk, "clone bay")));
                                break;
                            case [(long)StructureSetting.MarketTax, var percent, long group]:
                                double rate = BlueRead.Number(percent);
                                if (!double.IsFinite(rate) || rate is < 0 or > 11.5)
                                {
                                    throw new InvalidDataException("Choose a market broker rate between 0% and 11.5%.");
                                }
                                markets.Add(new(group, checked((long)Math.Round(rate * IUpwellMarketFees.BasisPointsPerPercent))));
                                break;
                            case [long setting, var percent, long group]
                                when setting is >= int.MinValue and <= int.MaxValue && Enum.IsDefined((UpwellIndustryFeeKind)setting):
                                var kind = (UpwellIndustryFeeKind)setting;
                                double industryRate = BlueRead.Number(percent);
                                if (
                                    !double.IsFinite(industryRate)
                                    || industryRate < 0
                                    || industryRate > UpwellIndustryFeeRules.MaximumPercent(kind)
                                )
                                {
                                    throw new InvalidDataException(
                                        "Choose an industry rate within the service's supported percentage range."
                                    );
                                }
                                industries.Add(
                                    new(kind, group, checked((long)Math.Round(industryRate * UpwellIndustryFeeRules.BasisPointsPerPercent)))
                                );
                                break;
                            default:
                                throw new InvalidDataException("Supply profile fees as (setting, fee, access group).");
                        }
                    }
                    if (
                        offices.Count == 0
                        && clones.Count != 0
                        && markets.Count == 0
                        && industries.Count == 0
                        && industryFees.Read(pilot, profile).Count == 0
                    )
                    {
                        cloneFees.Save(pilot, profile, clones);
                    }
                    else
                    {
                        officeFees.Save(
                            pilot,
                            profile,
                            offices.Count != 0 || rows.Count == 0 ? offices : null,
                            clones.Count != 0 || rows.Count == 0 ? clones : null,
                            markets.Count != 0 || rows.Count == 0 ? markets : null,
                            industries
                        );
                    }
                    context.Notifications.Add(new StructureProfileSettingsChanged(profile));
                    return PilotCallResult.None;
                default:
                    throw new InvalidDataException("Invalid structure profile request.");
            }
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static long FeeIsk(object? value, long maximum, string service)
    {
        double isk = BlueRead.Number(value);
        if (isk < 0 || isk > maximum || isk != Math.Truncate(isk))
        {
            throw new InvalidDataException($"Choose a whole-ISK {service} fee from 0 to {maximum:N0} ISK.");
        }
        return (long)isk;
    }

    private PilotCallResult ReinforcementDefault(long pilotId, string method, object?[] args, Dictionary<string, object?>? keywords)
    {
        try
        {
            if (keywords is not { Count: > 0 })
            {
                if (method == "GetStructureReinforceDefault" && args.Length == 0)
                {
                    return new StructureReinforceDefaultReply(reinforcementDefaults.ReadHour(pilotId));
                }
                if (method == "SetStructureReinforceDefault" && args is [long and >= 0 and <= 23 and var hour])
                {
                    reinforcementDefaults.SetHour(pilotId, (int)hour);
                    return PilotCallResult.None;
                }
            }
            throw new InvalidDataException("Invalid corporation structure reinforcement default request.");
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static StructureDeployment Deployment(PilotCallContext context, object?[] args)
    {
        if (
            args is not [long item, var x, var z, var yaw, var profile, string or byte[], string or byte[], var day, var hour, var extra]
            || context.Pilot.Position is not { } position
        )
        {
            throw new InvalidDataException("Deploy a packaged structure from your active ship in space.");
        }
        if (profile is not null && !Equals(profile, 0L) && !Equals(profile, (long)context.Pilot.CorpId))
        {
            throw new InvalidDataException("Choose your corporation's structure access profile.");
        }
        // Build 3662168 ConfirmDeployment sends an empty KeyVal for ordinary structures, including refineries.
        if (extra is BlueInstance { Name: "util.KeyVal" or "utillib.KeyVal" } configuration)
        {
            extra = configuration.State;
        }
        int? destination = extra switch
        {
            null or Dictionary<string, object?> { Count: 0 } or Dictionary<object, object?> { Count: 0 } => null,
            Dictionary<string, object?> { Count: 1 } fields
                when fields.GetValueOrDefault("destinationSolarsystemID") is long id && id is > 0 and <= int.MaxValue => (int)id,
            _ => throw new InvalidDataException("This deployment configuration is not supported."),
        };
        return new(
            item,
            StructureRules.DeploymentPosition(position, Number(x), Number(z)),
            Number(yaw),
            BlueMarshal.Text(args[5]),
            BlueMarshal.Text(args[6]),
            ReinforceWeekday: day is null ? 0
                : day is long d ? checked((int)d)
                : throw new InvalidDataException("Invalid reinforcement day."),
            ReinforceHour: hour is null ? StructureRules.DefaultReinforceHour
                : hour is long h ? checked((int)h)
                : throw new InvalidDataException("Invalid reinforcement hour."),
            DestinationSystemId: destination
        );
    }

    private static double Number(object? value) =>
        value switch
        {
            double number when double.IsFinite(number) => number,
            long number => number,
            _ => throw new InvalidDataException("Expected a finite structure coordinate."),
        };

    internal static void Notify(PilotCallContext context, StructureResult result)
    {
        foreach (var change in result.Changes)
        {
            InventoryChangesWire.NotifyItemChange(context, change);
        }
        context.Notifications.Add(new StructureServicesChanged(result.Structure.Id));
        if (result.Changes.Any(change => FacilityEquipment(change.Item) || FacilityEquipment(change.Previous)))
        {
            context.Notifications.Add(new StructureIndustryFacilityChanged(result.Structure.Id));
        }
        if (context.Pilot.InStructure && context.Pilot.DockedLocationId == result.Structure.Id)
        {
            context.Notifications.Add(new StructureHangarChanged(result.Structure));
        }

        bool FacilityEquipment(InventoryItem? item) =>
            item?.LocationId == result.Structure.Id
            && (
                InventoryDefinitions.IsRigSlot(item.FlagId)
                || item.FlagId >= StructureRules.FirstServiceSlot
                    && item.FlagId < StructureRules.FirstServiceSlot + StructureRules.MaximumServiceSlots
            );
    }
}

internal sealed record StructureFeeSettings(
    IReadOnlyList<UpwellOfficeFee> Offices,
    IReadOnlyList<UpwellCloneFee> Clones,
    IReadOnlyList<UpwellMarketFee> Markets,
    IReadOnlyList<UpwellIndustryFee> Industry
) : BlueModel
{
    public override object ToBlue()
    {
        Dictionary<long, object?> settings = [];
        if (Offices.Count != 0)
        {
            settings[(long)StructureSetting.RentOffice] = Offices
                .Select(fee => (object?)new StructureFeeRow(fee.GroupId, fee.Isk))
                .ToList();
        }
        if (Clones.Count != 0)
        {
            settings[(long)StructureSetting.CloneBayTax] = Clones
                .Select(fee => (object?)new StructureFeeRow(fee.GroupId, fee.Isk))
                .ToList();
        }
        if (Markets.Count != 0)
        {
            settings[(long)StructureSetting.MarketTax] = Markets
                .Select(fee =>
                    (object?)new StructureFeeRow(fee.GroupId, Percent: (double)fee.BasisPoints / IUpwellMarketFees.BasisPointsPerPercent)
                )
                .ToList();
        }
        foreach (var group in Industry.GroupBy(fee => fee.Kind))
        {
            settings[(long)group.Key] = group
                .Select(fee =>
                    (object?)
                        new StructureFeeRow(fee.GroupId, Percent: (double)fee.BasisPoints / UpwellIndustryFeeRules.BasisPointsPerPercent)
                )
                .ToList();
        }
        return settings;
    }
}

internal sealed record StructureFeeRow(long GroupId, long Isk = 0, double? Percent = null) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?> { ["groupID"] = GroupId, ["value"] = Percent is double percent ? (object)percent : Isk }
        );
}

internal sealed record StructureProfileSettingsChanged(long ProfileId) : PilotNotification("OnProfileSettingsChange")
{
    public override object?[] Arguments => [new BlueList<long>([ProfileId])];
}

internal sealed record StructureServicesChanged(long StructureId) : PilotNotification("OnStructureServiceChanged")
{
    public override object?[] Arguments => [StructureId];
}

internal sealed record StructureIndustryFacilityChanged(long StructureId) : PilotNotification("OnFacilitiesUpdated")
{
    public override object?[] Arguments => [new BlueList<long>([StructureId])];
}

internal sealed record StructureHangarChanged(StructureSnapshot Structure) : PilotNotification("OnHangarViewStateUpdated")
{
    public override object?[] Arguments => [Structure.Id, new StructureHangarReply(Structure)];
}
