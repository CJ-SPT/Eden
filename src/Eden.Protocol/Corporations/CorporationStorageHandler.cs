using System.Globalization;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Corporations;

[Injectable]
internal sealed class CorporationStorageHandler(ICorporationStorage storage, CargoContainerHandler containers) : ISelectedPilotCallHandler
{
    internal const string InventoryPrefix = "@corporationOffice:";
    internal const string ManagerPrefix = "@officeManager:";
    internal const int OfficeTypeId = CorporationStorageRules.OfficeTypeId;
    internal const int OfficeGroupId = 16;
    internal const int OfficeCategoryId = 1;
    internal const int OfficeFolderFlag = 2;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        bool inventory = service.StartsWith(InventoryPrefix, StringComparison.Ordinal);
        bool boundManager = service.StartsWith(ManagerPrefix, StringComparison.Ordinal);
        bool bindOffice =
            service == "invbroker"
            && method == "GetInventoryFromId"
            && args is [long id, ..]
            && id is >= CorporationStorageRules.FirstOfficeId and <= CorporationStorageRules.LastOfficeId;
        if (service != "officeManager" && !boundManager && !inventory && !bindOffice)
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            long actor = context.Pilot.PilotId;
            if (bindOffice)
            {
                if (
                    args.Length is < 1 or > 2
                    || args.Length == 2 && args[1] is not (null or bool or 0L or 1L)
                    || keywords is { Count: > 0 }
                )
                {
                    throw new InvalidDataException("Invalid office inventory binding.");
                }
                var office = storage.Office(actor, (long)args[0]!);
                return context.Reference($"{InventoryPrefix}{office.Id}", PilotBindingLifetime.Location);
            }
            if (inventory)
            {
                if (
                    !long.TryParse(
                        service.AsSpan(InventoryPrefix.Length),
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out long officeId
                    )
                )
                {
                    throw new InvalidDataException("Invalid corporation office reference.");
                }
                var office = storage.Office(actor, officeId);
                if (method == "EnterPassword")
                {
                    return containers.EnterTransferPassword(context, service, args, keywords) ?? PilotCallResult.Unsupported;
                }
                if (method is "Add" or "MultiAdd")
                {
                    return Move(context, officeId, method, args, keywords);
                }
                if (
                    method == "ListByFlags"
                    && args.Length == 0
                    && keywords is { Count: 1 }
                    && keywords.GetValueOrDefault("flags") is List<object?> flags
                    && flags.All(f =>
                        f is long value && value is >= int.MinValue and <= int.MaxValue && CorporationStorageRules.IsHangarFlag((int)value)
                    )
                )
                {
                    var items = flags.Cast<long>().Distinct().SelectMany(flag => storage.List(actor, officeId, (int)flag));
                    return new BlueList<InventoryRow>(items.Select(InventoryRow.From).ToArray());
                }
                if (
                    method is "List" or "StackAll"
                    && args.Length == 0
                    && keywords is { Count: 1 }
                    && keywords.TryGetValue("flag", out var flagValue)
                )
                {
                    args = [flagValue];
                    keywords = null;
                }
                // invCacheContainer.List always forwards flag=None for an unfiltered read.
                if (method == "List" && args is [null])
                {
                    args = [];
                }
                if (keywords is { Count: > 0 } || args.Length > 1 || args.Length == 1 && args[0] is not long)
                {
                    throw new InvalidDataException("Invalid corporation inventory arguments.");
                }
                int? selectedFlag = args is [long flag] && flag is >= int.MinValue and <= int.MaxValue ? (int)flag : null;
                if (args.Length == 1 && selectedFlag is null)
                {
                    throw new InvalidDataException("Invalid corporation hangar division.");
                }
                switch (method)
                {
                    case "List":
                        return new BlueList<InventoryRow>(storage.List(actor, officeId, selectedFlag).Select(InventoryRow.From).ToArray());
                    case "GetSelfInvItem" when args.Length == 0:
                        return new InventoryRow(
                            office.Id,
                            OfficeTypeId,
                            office.CorporationId,
                            office.StationId,
                            OfficeFolderFlag,
                            -1,
                            OfficeGroupId,
                            OfficeCategoryId
                        );
                    case "StackAll" when selectedFlag.HasValue:
                        NotifyItems(context, storage.Stack(actor, officeId, selectedFlag.Value));
                        return PilotCallResult.None;
                    default:
                        throw new InvalidDataException("Unsupported corporation inventory request.");
                }
            }
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Unexpected office arguments.");
            }
            long? managerLocation = null;
            if (boundManager)
            {
                if (
                    !long.TryParse(service.AsSpan(ManagerPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out long location)
                )
                {
                    throw new InvalidDataException("Invalid office service reference.");
                }
                if (method is not ("UnrentOffice" or "TrashImpoundedOffice") && !IsLocalOfficeLocation(context, location))
                {
                    throw new InvalidDataException("Only an office cancellation or impounded asset disposal can use a remote location.");
                }
                managerLocation = location;
            }
            int localNpcStation = context.Pilot.Position is null ? context.Pilot.StationId : 0;
            switch (method, args)
            {
                case ("GetMyCorporationsOffices", []):
                    return new BlueList<CorporationOfficeReply>(
                        storage.Offices(actor).Select(office => new CorporationOfficeReply(office)).ToArray()
                    );
                case ("GetCorporationsWithOffices", []):
                    return new BlueList<int>(storage.Tenants(actor));
                case ("GetEmptyOfficeCount", []):
                    return storage.EmptyOffices(actor) is int empty ? empty : PilotCallResult.None;
                case ("GetPriceQuote", [long corporation]) when corporation == context.Pilot.CorpId:
                    long quote = storage.Quote(actor);
                    if (context.Pilot.InStructure)
                    {
                        return quote / MarketDefinitions.CentsPerIsk;
                    }
                    return quote / (double)MarketDefinitions.CentsPerIsk;
                case ("RentOffice", [var price]) when price is long or double:
                    var rented = storage.Rent(actor, ReadOfficeQuote(price));
                    context.Notifications.Add(new CorporationOfficeRentalChanged(rented.CorporationId, rented.Id));
                    return PilotCallResult.None;
                case ("UnrentOffice", []):
                    var removed = storage.Unrent(actor, managerLocation);
                    context.Notifications.Add(new CorporationOfficeRentalChanged(removed.CorporationId, removed.Id));
                    return PilotCallResult.None;
                case ("PrimeOfficeItem", []):
                    var local = storage.Offices(actor).FirstOrDefault(o => IsLocalOfficeLocation(context, o.StationId));
                    if (local is not null)
                    {
                        storage.Office(actor, local.Id);
                    }
                    return PilotCallResult.None;
                case ("HasCorpImpoundedItems", []):
                    return localNpcStation > 0 && storage.HasImpoundedItems(actor, localNpcStation);
                case ("GetImpoundReleasePrice", []):
                    return localNpcStation > 0
                        ? storage.GetImpoundReleasePrice(actor, localNpcStation) / (double)MarketDefinitions.CentsPerIsk
                        : 0d;
                case ("GetItemsFromImpound", [var price]) when localNpcStation > 0 && price is long or double:
                    var released = storage.ReleaseImpoundedItems(actor, localNpcStation, ReadOfficeQuote(price));
                    context.Notifications.Add(new CorporationOfficeRentalChanged(released.CorporationId, released.Id));
                    return PilotCallResult.None;
                case ("TrashImpoundedOffice", []) when managerLocation.HasValue || localNpcStation > 0:
                    var trashed = storage.TrashImpoundedOffice(actor, managerLocation ?? localNpcStation);
                    context.Notifications.Add(new CorporationOfficeRentalChanged(trashed.CorporationId, trashed.Id));
                    return PilotCallResult.None;
                default:
                    throw new InvalidDataException("Invalid office request.");
            }
        }
        catch (CargoCapacityException error)
        {
            return new PilotCallResult.NamedFailure("NotEnoughCargoSpace", new CargoSpaceErrorValues(error.Available, error.Required));
        }
        catch (StructureOfficeAccessException error)
        {
            return new PilotCallResult.NamedFailure(
                "StructureCorpOfficesDenied",
                new CorporationOfficeAccessDeniedValues(error.StructureName)
            );
        }
        catch (CargoContainerPasswordRequiredException error)
        {
            return containers.TransferPasswordRequired(context, service, error);
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
        catch (OverflowException)
        {
            return new PilotCallResult.Failure("The requested amount exceeds the supported limit.");
        }
    }

    internal static bool IsLocalOfficeLocation(PilotCallContext context, long location) =>
        context.Pilot.Position is null && context.Pilot.DockedLocationId == location;

    private static long ReadOfficeQuote(object price)
    {
        decimal value = price switch
        {
            long integer when integer >= 0 => integer,
            double number when double.IsFinite(number) && number >= 0 => (decimal)number,
            _ => throw new InvalidDataException("Invalid office quote."),
        };
        return checked((long)decimal.Round(value * MarketDefinitions.CentsPerIsk));
    }

    private PilotCallResult Move(
        PilotCallContext context,
        long destination,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords
    )
    {
        if (
            args is not [var idsValue, long source]
            || keywords?.Keys.Any(k => k is not ("flag" or "qty")) == true
            || keywords?.GetValueOrDefault("flag") is not long flag
            || flag is < int.MinValue or > int.MaxValue
            || !CorporationStorageRules.IsHangarFlag((int)flag)
        )
        {
            throw new InvalidDataException("Choose an office destination division and local source items.");
        }
        long[] ids = (method, idsValue) switch
        {
            ("Add", long id) => [id],
            ("MultiAdd", List<object?> list) when list.All(i => i is long) => list.Cast<long>().ToArray(),
            _ => throw new InvalidDataException("Invalid corporation transfer items."),
        };
        object? quantityValue = keywords?.GetValueOrDefault("qty");
        int? quantity = quantityValue switch
        {
            null => null,
            long q when q is > 0 and <= int.MaxValue => (int)q,
            _ => throw new InvalidDataException("Choose a positive transfer quantity."),
        };
        var request = new InventoryMoveRequest(ids, source, (int)flag, quantity);
        if (containers.Handles(source))
        {
            return containers.MoveFrom(context, destination, request);
        }
        NotifyItems(context, storage.Move(context.Pilot.PilotId, destination, request));
        return PilotCallResult.None;
    }

    internal static void NotifyItems(PilotCallContext context, IReadOnlyList<InventoryChange> changes)
    {
        foreach (var change in changes)
        {
            InventoryChangesWire.NotifyItemChange(context, change);
        }
    }
}

internal sealed record CorporationOfficeReply(CorporationOffice Office) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?>
            {
                ["officeID"] = Office.Id,
                ["corporationID"] = Office.CorporationId,
                ["stationID"] = Office.StationId,
                ["stationTypeID"] = Office.TypeId,
                ["solarsystemID"] = Office.SystemId,
                ["officeFolderID"] = Office.Id,
            }
        );
}

internal sealed record CorporationOfficeAccessDeniedValues(string StructureName) : BlueModel
{
    public override object ToBlue() => new Dictionary<string, object?> { ["structureName"] = new BlueUnicode(StructureName) };
}

internal sealed record CorporationOfficeRentalChanged(int CorporationId, long OfficeId) : PilotNotification("OnOfficeRentalChange")
{
    public override object?[] Arguments => [CorporationId, OfficeId];
}
