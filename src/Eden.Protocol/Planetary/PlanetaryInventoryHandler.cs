using System.Globalization;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.Loot;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Planetary;

[Injectable]
internal sealed class PlanetaryInventoryHandler(
    IPilotPlanetaryIndustry industry,
    IPlanetaryCustomsOffices? customs = null,
    ISovereigntyResources? sovereignty = null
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
        if ((service, method) == ("planetOrbitalRegistryBroker", "RevertOrbitalsToInterBus"))
        {
            return RevertOrbitals(context, args, keywords);
        }
        if (service == "planetOrbitalRegistryBroker" || service.StartsWith("@planetorbit:", StringComparison.Ordinal))
        {
            return Registry(context.Pilot.PilotId, method, args, keywords);
        }
        if (
            (service == "posMgr" && method is "AnchorOrbital" or "UnanchorOrbital" or "OnlineOrbital")
            || (service == "ship" && method is "Scoop" or "ScoopToFleetHangar" or "ScoopToInfrastructureHold")
            || (service, method) == ("beyonce", "CmdTransferCorpAssetOwnership")
        )
        {
            if (customs is null || args.FirstOrDefault() is not long id || !PlanetaryRules.IsOffice(id))
            {
                return PilotCallResult.Unsupported;
            }
            return Manage(context, method, id, args, keywords);
        }
        if (
            !service.StartsWith(WreckWireDefinitions.BindingPrefix, StringComparison.Ordinal)
            || !long.TryParse(
                service.AsSpan(WreckWireDefinitions.BindingPrefix.Length),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out long officeId
            )
            || !(PlanetaryRules.IsOffice(officeId) || sovereignty?.IsSkyhook(officeId) == true)
            || method is not ("Add" or "MultiAdd" or "ImportExportWithPlanet")
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (!context.Flight.CanTarget)
        {
            return new PilotCallResult.Failure("Approach the customs office outside warp before transferring cargo.");
        }
        try
        {
            context.Flight.Checkpoint();
            if (!context.Flight.CanTarget)
            {
                throw new InvalidDataException("Wait for the system transition before transferring cargo.");
            }
            if (method == "ImportExportWithPlanet")
            {
                if (args is not [long pinId, var imports, var exports, var clientRate] || keywords is { Count: > 0 })
                {
                    throw new InvalidDataException("Choose a launchpad and its import/export quantities.");
                }
                var change = industry.ImportExport(
                    context.Pilot.PilotId,
                    officeId,
                    pinId,
                    PlanetaryRequestWire.Cargo(imports),
                    PlanetaryRequestWire.Commodities(exports),
                    clientRate is null ? null : PlanetaryRequestWire.Number(clientRate)
                );
                // Rebuild the native colony before inventory callbacks rebuild the
                // customs panes, so they cannot restore the pre-transfer launchpad.
                context.Notifications.Add(new PlanetaryStateChanged(change.Colony.PlanetId, CommandCentersChanged: false));
                PlanetaryIndustryHandler.Notify(context, change);
                return PilotCallResult.None;
            }
            if (args.Length != 2 || args[1] is not long source || keywords?.Keys.Any(k => k is not ("qty" or "flag")) == true)
            {
                throw new InvalidDataException("Choose ship cargo for this customs office.");
            }
            var ids = method == "Add" ? new[] { PlanetaryRequestWire.Integer(args[0]) } : PlanetaryRequestWire.Path(args[0]);
            int flag = keywords?.GetValueOrDefault("flag") is { } wireFlag
                ? PlanetaryRequestWire.Int32(wireFlag)
                : (int)InventoryFlag.Hangar;
            int? quantity = keywords?.GetValueOrDefault("qty") is { } qty ? PlanetaryRequestWire.Int32(qty) : null;
            foreach (var change in industry.MoveOrbitCargo(context.Pilot.PilotId, officeId, true, new(ids, source, flag, quantity)))
            {
                InventoryChangesWire.NotifyItemChange(context, change);
            }
            return PilotCallResult.None;
        }
        catch (PlanetaryTaxChangedException)
        {
            return new PilotCallResult.NamedFailure("TaxChanged", BlueEmpty.Dictionary);
        }
        catch (CargoCapacityException error)
        {
            return new PilotCallResult.NamedFailure("NotEnoughCargoSpace", new CargoSpaceErrorValues(error.Available, error.Required));
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException or ArgumentException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult RevertOrbitals(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        if ((context.Roles & (long)PilotRole.Programmer) == 0 || customs is null)
        {
            return new PilotCallResult.Failure("Orbital reversion requires programmer access.");
        }
        try
        {
            if (args is not [var offices] || keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Supply the customs office IDs grouped by solar system.");
            }
            customs.RevertClosedCorporationOffices(PlanetaryRequestWire.OrbitalsBySystem(offices));
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult Registry(long pilot, string method, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (method is "GetSettingsInfo" or "UpdateSettings" && args.FirstOrDefault() is long id && sovereignty?.IsSkyhook(id) == true)
        {
            return SkyhookSettings(pilot, method, args, keywords);
        }
        if (method is not ("GetTaxRate" or "GetSettingsInfo" or "UpdateSettings") || (method != "GetTaxRate" && customs is null))
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Unexpected customs office options.");
        }
        try
        {
            switch (method, args)
            {
                case ("GetTaxRate", [long office]):
                    return industry.CustomsTaxQuote(pilot, office) is double rate ? rate : PilotCallResult.None;
                case ("GetSettingsInfo", [long office]):
                    return new PlanetaryOfficeSettingsReply(customs!.ReadSettings(pilot, office));
                case (
                    "UpdateSettings",
                    [long office, long hour, var wireRates, var standing, bool allowAlliance, bool allowStandings, null]
                ):
                    var rates = PlanetaryRequestWire.Fields(wireRates);
                    customs!.Configure(
                        pilot,
                        office,
                        new(checked((int)hour), ReadRates(rates), PlanetaryRequestWire.Number(standing), allowAlliance, allowStandings)
                    );
                    return PilotCallResult.None;
                default:
                    return new PilotCallResult.Failure("Choose a planetary customs office and valid settings.");
            }
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult SkyhookSettings(long pilot, string method, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Unexpected Skyhook settings.");
        }
        try
        {
            switch (method, args)
            {
                case ("GetSettingsInfo", [long id]):
                    var settings = sovereignty!.SkyhookSettings(pilot, id);
                    return new PlanetaryOfficeSettingsReply(settings.Orbital, settings.AccessGroupId);
                case (
                    "UpdateSettings",
                    [long id, long hour, var wireRates, var standing, bool allowAlliance, bool allowStandings, var accessGroup]
                ):
                    var rates = ReadRates(PlanetaryRequestWire.Fields(wireRates));
                    long? group = accessGroup is null ? null : BlueRead.PositiveInteger(accessGroup);
                    sovereignty!.ConfigureSkyhook(
                        pilot,
                        id,
                        new(new(checked((int)hour), rates, PlanetaryRequestWire.Number(standing), allowAlliance, allowStandings), group)
                    );
                    return PilotCallResult.None;
                default:
                    return new PilotCallResult.Failure("Choose a Skyhook and valid settings.");
            }
        }
        catch (Exception error) when (error is InvalidDataException or UnauthorizedAccessException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult Manage(
        PilotCallContext context,
        string method,
        long office,
        object?[] args,
        Dictionary<string, object?>? keywords
    )
    {
        if (keywords is { Count: > 0 } || !context.Flight.CanTarget)
        {
            return new PilotCallResult.Failure("Approach the orbital in your active ship outside warp.");
        }
        try
        {
            context.Flight.Checkpoint();
            if (!context.Flight.CanTarget)
            {
                throw new InvalidDataException("Wait for the system transition before managing the orbital.");
            }
            long pilot = context.Pilot.PilotId;
            if (method == "CmdTransferCorpAssetOwnership" && args is [long _, long oldOwner, long newOwner])
            {
                customs!.Transfer(pilot, office, checked((int)oldOwner), checked((int)newOwner));
            }
            else if (args.Length == 1 && method is "Scoop" or "ScoopToFleetHangar" or "ScoopToInfrastructureHold")
            {
                var hold = method switch
                {
                    "ScoopToFleetHangar" => InventoryFlag.FleetHangar,
                    "ScoopToInfrastructureHold" => InventoryFlag.InfrastructureHold,
                    _ => InventoryFlag.Cargo,
                };
                var change = customs!.ScoopGantry(pilot, office, hold);
                InventoryChangesWire.NotifyItemChange(context, change, beforeFlight: true);
            }
            else if (args.Length == 1 && method is "AnchorOrbital" or "UnanchorOrbital" or "OnlineOrbital")
            {
                var action = method switch
                {
                    "AnchorOrbital" => PlanetaryGantryAction.Anchor,
                    "UnanchorOrbital" => PlanetaryGantryAction.Unanchor,
                    _ => PlanetaryGantryAction.Online,
                };
                foreach (var change in customs!.ManageGantry(pilot, office, action))
                {
                    InventoryChangesWire.NotifyItemChange(context, change, beforeFlight: true);
                }
            }
            else
            {
                throw new InvalidDataException("Choose one orbital and valid owners.");
            }
            context.Flight.RefreshWrecks();
            return PilotCallResult.None;
        }
        catch (CargoCapacityException error)
        {
            return new PilotCallResult.NamedFailure("NotEnoughCargoSpace", new CargoSpaceErrorValues(error.Available, error.Required));
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static PlanetaryOfficeRates ReadRates(Dictionary<string, object?> fields) =>
        new(
            PlanetaryRequestWire.Number(fields.GetValueOrDefault("corporation")),
            PlanetaryRequestWire.Number(fields.GetValueOrDefault("alliance")),
            PlanetaryRequestWire.Number(fields.GetValueOrDefault("standingHorrible")),
            PlanetaryRequestWire.Number(fields.GetValueOrDefault("standingBad")),
            PlanetaryRequestWire.Number(fields.GetValueOrDefault("standingNeutral")),
            PlanetaryRequestWire.Number(fields.GetValueOrDefault("standingGood")),
            PlanetaryRequestWire.Number(fields.GetValueOrDefault("standingHigh"))
        );
}

internal sealed record PlanetaryOfficeSettingsReply(PlanetaryOfficeSettings Settings, long? AccessGroupId = null) : BlueModel
{
    public override object ToBlue() =>
        new object?[]
        {
            Settings.ReinforceHour,
            PlanetaryWire.KeyVal(
                new()
                {
                    ["corporation"] = Settings.TaxRates.Corporation,
                    ["alliance"] = Settings.TaxRates.Alliance,
                    ["standingHorrible"] = Settings.TaxRates.StandingHorrible,
                    ["standingBad"] = Settings.TaxRates.StandingBad,
                    ["standingNeutral"] = Settings.TaxRates.StandingNeutral,
                    ["standingGood"] = Settings.TaxRates.StandingGood,
                    ["standingHigh"] = Settings.TaxRates.StandingHigh,
                }
            ),
            Settings.MinimumStanding,
            Settings.AllowAlliance,
            Settings.AllowStandings,
            AccessGroupId,
        };
}
