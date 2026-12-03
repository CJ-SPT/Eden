using System.Globalization;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Structures;

[Injectable]
internal sealed class StarbaseTowerHandler(
    IStarbaseTowers towers,
    IStructureContacts contacts,
    StarbaseFuelBayMonitor fuelMonitor,
    IStarbaseShields shields,
    IStarbaseSentries sentries,
    IStarbaseSilos silos,
    IStarbaseAssemblies assemblies
) : ISelectedPilotCallHandler
{
    // Build 3662168 dogma/const.pyj. The menu invokes this two-argument effect for POS unanchoring.
    internal const long UnanchorEffect = 1023;
    internal const long OnlineEffect = 901;
    private const string FuelInventoryPrefix = "@starbase-fuel:";
    private const string SiloInventoryPrefix = "@starbase-silo:";
    private const string AssemblyInventoryPrefix = "@starbase-assembly:";

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service == "ship" && method == "SetShipPassword")
        {
            return SetShipPassword(context, args, keywords);
        }
        if (service == "invbroker" && method == "GetInventoryFromId" && args is [long tower, ..] && tower > 0 && towers.OwnsId(tower))
        {
            return FuelInventory(context, tower, "Bind", args, keywords);
        }
        if (service == "invbroker" && method == "GetInventoryFromId" && args is [long silo, ..] && silo > 0 && silos.OwnsSilo(silo))
        {
            return SiloInventory(context, silo, "Bind", args, keywords);
        }
        if (
            service == "invbroker"
            && method == "GetInventoryFromId"
            && args is [long array, ..]
            && array > 0
            && assemblies.OwnsAssembly(array)
        )
        {
            return AssemblyInventory(context, array, "Bind", args, keywords);
        }
        if (
            service.StartsWith(AssemblyInventoryPrefix, StringComparison.Ordinal)
            && long.TryParse(service.AsSpan(AssemblyInventoryPrefix.Length), out long boundArray)
        )
        {
            return AssemblyInventory(context, boundArray, method, args, keywords);
        }
        if (
            service.StartsWith(SiloInventoryPrefix, StringComparison.Ordinal)
            && long.TryParse(service.AsSpan(SiloInventoryPrefix.Length), out long boundSilo)
        )
        {
            return SiloInventory(context, boundSilo, method, args, keywords);
        }
        if (
            service.StartsWith(FuelInventoryPrefix, StringComparison.Ordinal)
            && long.TryParse(service.AsSpan(FuelInventoryPrefix.Length), out long boundTower)
        )
        {
            return FuelInventory(context, boundTower, method, args, keywords);
        }
        if (
            service != "posMgr"
            || method
                is not (
                    "GetControlTowers"
                    or "GetMoonForTower"
                    or "AnchorStructure"
                    or "GetConsumptionFactor"
                    or "GetTowerNotificationSettings"
                    or "SetTowerNotifications"
                    or "SetTowerPassword"
                    or "GetStarbasePermissions"
                    or "SetStarbasePermissions"
                    or "GetTowerSentrySettings"
                    or "SetTowerSentrySettings"
                    or "GetSiloCapacityByItemID"
                )
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (!towers.Enabled)
        {
            return new PilotCallResult.Failure("Legacy control tower operations are disabled on this host.");
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Unexpected control tower options.");
        }
        try
        {
            var pilot = context.Pilot;
            switch (method, args)
            {
                case ("GetControlTowers", []):
                    return new BlueList<StarbaseTowerLocationReply>(
                        towers.ReadCorporation(pilot.PilotId).Select(tower => new StarbaseTowerLocationReply(tower)).ToArray()
                    );
                case ("GetMoonForTower", [long id]) when id > 0:
                    Ready(context);
                    return new StarbaseTowerMoonReply(towers.ReadMoon(pilot.PilotId, pilot.ShipId, id));
                case ("GetConsumptionFactor", [long id]) when id > 0:
                    Ready(context);
                    return towers.ConsumptionFactor(pilot.PilotId, pilot.ShipId, id);
                case ("GetSiloCapacityByItemID", [long id]) when id > 0:
                    Ready(context);
                    return silos.SiloCapacity(pilot.PilotId, pilot.ShipId, id);
                case ("GetTowerNotificationSettings", [long id]) when id > 0:
                    Ready(context);
                    return new StarbaseFuelAdvisoriesReply(towers.FuelAdvisories(pilot.PilotId, pilot.ShipId, id));
                case ("SetTowerNotifications", [long id, bool or 0L or 1L, bool or 0L or 1L]) when id > 0:
                    Ready(context);
                    towers.SetFuelAdvisories(pilot.PilotId, pilot.ShipId, id, new(args[1] is true or 1L, args[2] is true or 1L));
                    Refresh(context);
                    return PilotCallResult.None;
                case ("SetTowerPassword", [long id, string or byte[]]) when id > 0:
                    return ConfigureShield(context, id, new(BlueRead.Text(args[1]), null, null));
                case ("SetTowerPassword", [long id, false or string or byte[], bool or 0L or 1L, bool or 0L or 1L]) when id > 0:
                    return ConfigureShield(
                        context,
                        id,
                        new(args[1] is false ? null : BlueRead.Text(args[1]), args[2] is true or 1L, args[3] is true or 1L)
                    );
                case ("GetStarbasePermissions", [long id]) when id > 0:
                    Ready(context);
                    return new StarbasePermissionsReply(id, towers.Permissions(pilot.PilotId, pilot.ShipId, id));
                case ("SetStarbasePermissions", [long id, var deploy, var usage]) when id > 0:
                    var permissions = StarbasePermissionsReply.Read(id, deploy, usage);
                    Ready(context);
                    towers.SetPermissions(pilot.PilotId, pilot.ShipId, id, permissions);
                    return PilotCallResult.None;
                case ("GetTowerSentrySettings", [long id]) when id > 0:
                    Ready(context);
                    return new StarbaseSentrySettingsReply(sentries.Read(pilot.PilotId, pilot.ShipId, id));
                case ("SetTowerSentrySettings", [long id, var standing, var security, bool or 0L or 1L, bool or 0L or 1L, bool or 0L or 1L])
                    when id > 0:
                    var settings = new StarbaseSentrySettings(
                        standing is null ? null : BlueRead.Number(standing),
                        security is null ? null : BlueRead.Number(security),
                        args[3] is true or 1L,
                        args[4] is true or 1L,
                        args[5] is true or 1L
                    );
                    Ready(context);
                    sentries.Configure(pilot.PilotId, pilot.ShipId, id, settings);
                    return PilotCallResult.None;
                case ("AnchorStructure", [long id, object?[] and [var x, var y, var z]]) when id > 0:
                    Ready(context);
                    towers.SetAnchoring(
                        pilot.PilotId,
                        pilot.ShipId,
                        id,
                        true,
                        new(BlueRead.Number(x), BlueRead.Number(y), BlueRead.Number(z))
                    );
                    Refresh(context);
                    return PilotCallResult.None;
                default:
                    return new PilotCallResult.Failure("Invalid control tower request.");
            }
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult ConfigureShield(PilotCallContext context, long id, StarbaseShieldConfiguration configuration)
    {
        Ready(context);
        shields.Configure(context.Pilot.PilotId, context.Pilot.ShipId, id, configuration);
        Refresh(context);
        return PilotCallResult.None;
    }

    private PilotCallResult SetShipPassword(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (!shields.Enabled || args is not [string or byte[]] || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Choose a starbase force field password while piloting an active ship in space.");
        }
        try
        {
            Ready(context);
            shields.SetShipPassword(context.Pilot.PilotId, context.Pilot.ShipId, BlueRead.Text(args[0]));
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal PilotCallResult? TryLaunch(PilotCallContext context, long item, long corporation)
    {
        var pilot = context.Pilot;
        var launch = towers.TryLaunch(pilot.PilotId, pilot.ShipId, item, corporation, context.Flight.Heading);
        if (launch is null)
        {
            return null;
        }
        InventoryChangesWire.NotifyItemChange(context, launch.Cargo, beforeFlight: true);
        SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.Launching);
        Refresh(context);
        return new BlueMap<long, BlueList<long>>(new Dictionary<long, BlueList<long>> { [item] = new([launch.TowerId]) });
    }

    internal bool OwnsId(long id) => towers.OwnsId(id, includeAttached: true);

    internal PilotCallResult SetOnline(PilotCallContext context, long id, bool online)
    {
        try
        {
            Ready(context);
            towers.SetOnline(context.Pilot.PilotId, context.Pilot.ShipId, id, online);
            Refresh(context);
            return online ? (PilotCallResult)1 : PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal PilotCallResult MoveStock(PilotCallContext context, long container, long destination, InventoryMoveRequest request)
    {
        try
        {
            Ready(context);
            var pilot = context.Pilot;
            var changes =
                assemblies.OwnsAssembly(container) ? assemblies.MoveAssembly(pilot.PilotId, pilot.ShipId, container, destination, request)
                : silos.OwnsSilo(container) ? silos.MoveSilo(pilot.PilotId, pilot.ShipId, container, destination, request)
                : towers.MoveFuel(pilot.PilotId, pilot.ShipId, container, destination, request);
            foreach (var change in changes)
            {
                InventoryChangesWire.NotifyItemChange(context, change);
            }
            fuelMonitor.ApplyLocalChanges(container, changes);
            Refresh(context);
            return PilotCallResult.None;
        }
        catch (CargoCapacityException error)
        {
            return new PilotCallResult.NamedFailure("NotEnoughCargoSpace", new CargoSpaceErrorValues(error.Available, error.Required));
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult FuelInventory(
        PilotCallContext context,
        long tower,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords
    )
    {
        try
        {
            if (method is "Add" or "MultiAdd")
            {
                return InventoryHandler.ReadMoveRequest(method, args, keywords, (int)InventoryFlag.None) is { } request
                    ? MoveStock(context, tower, tower, request)
                    : new PilotCallResult.Failure("Choose fuel stacks from your active ship's cargo.");
            }
            if (method is not ("Bind" or "List" or "GetSelfInvItem" or "GetCapacity"))
            {
                return PilotCallResult.Unsupported;
            }
            Ready(context);
            if (method == "Bind")
            {
                return args.Length is 1 or 2 && keywords is not { Count: > 0 }
                    ? fuelMonitor.Bind(context, tower, FuelInventoryPrefix + tower.ToString(CultureInfo.InvariantCulture))
                    : new PilotCallResult.Failure("Choose a control tower inventory.");
            }
            var bay = towers.FuelBay(context.Pilot.PilotId, context.Pilot.ShipId, tower);
            if (method == "GetSelfInvItem" && args is [] && keywords is not { Count: > 0 })
            {
                return InventoryRow.From(bay.Tower);
            }
            object? flag = args.Length == 1 ? args[0] : keywords?.GetValueOrDefault("flag");
            if (
                args.Length > 1
                || keywords?.Keys.Any(key => key != "flag") == true
                || flag is not (null or (long)InventoryFlag.None or (long)InventoryFlag.StarbaseStrontiumBay)
            )
            {
                return new PilotCallResult.Failure("Choose the tower's fuel or strontium bay.");
            }
            if (method == "List")
            {
                return new BlueList<InventoryRow>(
                    bay.Contents.Where(item => flag is null || Equals(flag, (long)item.FlagId)).Select(InventoryRow.From).ToArray()
                );
            }
            int bayFlag = flag is (long)InventoryFlag.StarbaseStrontiumBay
                ? (int)InventoryFlag.StarbaseStrontiumBay
                : (int)InventoryFlag.None;
            return method == "GetCapacity"
                ? new CargoContainerCapacity(
                    bayFlag == (int)InventoryFlag.None ? bay.Capacity : bay.StrontiumCapacity,
                    bay.Contents.Where(item => item.FlagId == bayFlag).Sum(item => item.Volume * item.Quantity)
                )
                : new PilotCallResult.Failure("Invalid control tower inventory request.");
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult SiloInventory(
        PilotCallContext context,
        long silo,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords
    )
    {
        try
        {
            if (method is "Add" or "MultiAdd")
            {
                return InventoryHandler.ReadMoveRequest(method, args, keywords, (int)InventoryFlag.None) is { } request
                    ? MoveStock(context, silo, silo, request)
                    : new PilotCallResult.Failure("Choose material stacks from your active ship's cargo.");
            }
            if (method is not ("Bind" or "List" or "GetSelfInvItem" or "GetCapacity"))
            {
                return PilotCallResult.Unsupported;
            }
            Ready(context);
            if (method == "Bind")
            {
                return args is [long] or [long, bool or 0L or 1L] && keywords is not { Count: > 0 }
                    ? fuelMonitor.Bind(context, silo, SiloInventoryPrefix + silo.ToString(CultureInfo.InvariantCulture), silo: true)
                    : new PilotCallResult.Failure("Choose a deployed silo.");
            }
            var bay = silos.SiloBay(context.Pilot.PilotId, context.Pilot.ShipId, silo);
            if (method == "GetSelfInvItem" && args is [] && keywords is not { Count: > 0 })
            {
                return InventoryRow.From(bay.Silo);
            }
            if (
                args.Length > 1
                || keywords?.Keys.Any(key => key != "flag") == true
                || (args.Length == 1 ? args[0] : keywords?.GetValueOrDefault("flag")) is not (null or (long)InventoryFlag.None)
            )
            {
                return new PilotCallResult.Failure("Choose the standard silo storage flag.");
            }
            return method switch
            {
                "List" => new BlueList<InventoryRow>(bay.Contents.Select(InventoryRow.From).ToArray()),
                "GetCapacity" => new CargoContainerCapacity(bay.Capacity, bay.Contents.Sum(item => item.Volume * item.Quantity)),
                _ => new PilotCallResult.Failure("Invalid silo inventory request."),
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult AssemblyInventory(
        PilotCallContext context,
        long id,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords
    )
    {
        const int flag = CorporationStorageRules.FirstFlag;
        try
        {
            if (method is "Add" or "MultiAdd")
            {
                return InventoryHandler.ReadMoveRequest(method, args, keywords, flag) is { } request
                    ? MoveStock(context, id, id, request)
                    : new PilotCallResult.Failure("Choose corporate production stock from your active ship's cargo.");
            }
            if (method is not ("Bind" or "List" or "GetSelfInvItem" or "GetCapacity"))
            {
                return PilotCallResult.Unsupported;
            }
            Ready(context);
            var pilot = context.Pilot;
            var bay = assemblies.AssemblyBay(pilot.PilotId, pilot.ShipId, id);
            if (method == "Bind")
            {
                return args is [long] or [long, bool or 0L or 1L] && keywords is not { Count: > 0 }
                    ? context.Reference(AssemblyInventoryPrefix + id.ToString(CultureInfo.InvariantCulture), PilotBindingLifetime.Location)
                    : new PilotCallResult.Failure("Choose a deployed assembly array.");
            }
            if (method == "GetSelfInvItem" && args is [] && keywords is not { Count: > 0 })
            {
                return InventoryRow.From(bay.Facility);
            }
            if (
                args.Length > 1
                || keywords?.Keys.Any(key => key != "flag") == true
                || (args.Length == 1 ? args[0] : keywords?.GetValueOrDefault("flag")) is not (null or (long)flag)
            )
            {
                return new PilotCallResult.Failure("Choose the first corporation hangar division.");
            }
            return method switch
            {
                "List" => new BlueList<InventoryRow>(bay.Contents.Select(InventoryRow.From).ToArray()),
                "GetCapacity" => new CargoContainerCapacity(bay.Capacity, bay.Contents.Sum(item => item.Volume * item.Quantity)),
                _ => new PilotCallResult.Failure("Invalid assembly inventory request."),
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal PilotCallResult Release(PilotCallContext context, long id)
    {
        try
        {
            Ready(context);
            towers.SetAnchoring(context.Pilot.PilotId, context.Pilot.ShipId, id, false);
            Refresh(context);
            return 1;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal PilotCallResult Scoop(PilotCallContext context, long id)
    {
        try
        {
            Ready(context);
            var changes = towers.Scoop(context.Pilot.PilotId, context.Pilot.ShipId, id);
            foreach (var change in changes)
            {
                InventoryChangesWire.NotifyItemChange(context, change, beforeFlight: true);
            }
            SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.CargoScooped);
            Refresh(context);
            return PilotCallResult.None;
        }
        catch (CargoCapacityException error)
        {
            return new PilotCallResult.NamedFailure("NotEnoughCargoSpace", new CargoSpaceErrorValues(error.Available, error.Required));
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private void Refresh(PilotCallContext context) => context.Flight.RefreshStructures(contacts.Contacts(context.Pilot.SystemId));

    internal static void Ready(PilotCallContext context)
    {
        var flight = context.Flight;
        flight.Checkpoint();
        if (context.ControlledStructureId is not null || !flight.CanTarget || flight.PreparingWarp)
        {
            throw new InvalidDataException("Approach the control tower in your active ship outside warp.");
        }
    }
}

internal sealed record StarbaseTowerLocationReply(StarbaseTowerLocation Tower) : BlueModel
{
    public override object ToBlue() => new object?[] { Tower.TypeId, Tower.TowerId, Tower.SystemId };
}

internal sealed record StarbaseTowerMoonReply(int Moon) : BlueModel
{
    // Legacy moon abundance is independent of the refinery ore tables installed by build 3662168.
    public override object ToBlue() => new object?[] { Moon, null };
}

internal sealed record StarbaseFuelAdvisoriesReply(StarbaseFuelAdvisories Settings) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["showInCalendar"] = Settings.ShowInCalendar,
                ["sendFuelNotifications"] = Settings.SendFuelNotifications,
            }
        );
}

internal sealed record StarbaseSentrySettingsReply(StarbaseSentryConfiguration Configuration) : BlueModel
{
    public override object ToBlue() =>
        new BlueNewObject(
            BlueNewObject.RowClass,
            new object?[]
            {
                new BlueList<string>(["standing", "status", "statusDrop", "war", "standingOwnerID"]),
                new List<object?>
                {
                    Configuration.Settings.StandingBelow,
                    Configuration.Settings.SecurityBelow,
                    Configuration.Settings.AttackStatusDrop,
                    Configuration.Settings.AttackWarTargets,
                    Configuration.StandingOwnerId,
                },
            }
        );
}
