using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Docking;

[Injectable(InjectionType.Scoped)]
internal sealed class CargoContainerHandler(ICargoContainers containers, IDeployedCargoContainers? deployed = null)
    : ISelectedPilotCallHandler
{
    internal const string InventoryPrefix = "@cargoContainer:";
    private readonly ConditionalWeakTable<PilotCallContext, AccessCache> _access = new();

    private sealed class AccessCache
    {
        internal FlightSession? Flight { get; set; }
        internal Dictionary<long, CargoContainerAccess> Passwords { get; } = [];
        internal Dictionary<(string Service, CargoContainerPasswordType Type), long> TransferPasswordTargets { get; } = [];
    }

    private AccessCache Cache(PilotCallContext context)
    {
        var cache = _access.GetOrCreateValue(context);
        if (cache.Flight != context.ActiveFlight)
        {
            cache.Passwords.Clear();
            cache.TransferPasswordTargets.Clear();
            cache.Flight = context.ActiveFlight;
        }
        return cache;
    }

    internal CargoContainerAccess Access(PilotCallContext context, long item) => Cache(context).Passwords.GetValueOrDefault(item) ?? new();

    internal bool CanObserveContents(PilotCallContext context, long item) =>
        containers.CanObserveContents(context.Pilot.PilotId, item, Access(context, item));

    private void Authorize(PilotCallContext context, long item, CargoContainerPasswordType type, string password)
    {
        var previous = Access(context, item);
        Cache(context).Passwords[item] =
            type == CargoContainerPasswordType.General ? previous with { General = password } : previous with { Configuration = password };
    }

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service == "invbroker" && method is "ValidateItemCanBeOpened" or "ValidateItemListCanBeOpened")
        {
            return ValidateOpen(context, method, args, keywords);
        }
        bool manager = service == "invbroker" && method is "GetInventoryFromId" or "GetContainerContents";
        long id;
        if (manager)
        {
            if (args is not [long itemId, ..] || !containers.Handles(itemId))
            {
                return PilotCallResult.Unsupported;
            }
            id = itemId;
        }
        else if (
            !service.StartsWith(InventoryPrefix, StringComparison.Ordinal) || !long.TryParse(service.AsSpan(InventoryPrefix.Length), out id)
        )
        {
            return PilotCallResult.Unsupported;
        }
        bool qaLock = method is "QALockItem" or "QAUnlockItem";
        if (qaLock && (context.Roles & (long)(PilotRole.GameMasterLow | PilotRole.WorldMod)) == 0)
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (method == "EnterPassword" && EnterTransferPassword(context, service, args, keywords) is { } transfer)
            {
                return transfer;
            }
            bool inSpace = IsDeployed(id);
            if (inSpace)
            {
                CheckpointDeployedAccess(context);
            }
            long pilot = context.Pilot.PilotId;
            var access = Access(context, id);
            if (manager)
            {
                if (keywords is { Count: > 0 })
                {
                    throw new InvalidDataException("Unexpected container arguments.");
                }
                if (method == "GetContainerContents" && args is [long, long station])
                {
                    return Rows(containers.Preview(pilot, id, station, access).Items);
                }
                if (method == "GetInventoryFromId" && args.Length is 1 or 2)
                {
                    containers.Read(pilot, id, access, includeContents: false);
                    return context.Reference($"{InventoryPrefix}{id}", PilotBindingLifetime.Location);
                }
                throw new InvalidDataException("Invalid container request.");
            }
            if (method is "Add" or "MultiAdd")
            {
                return Move(context, id, MoveRequest(method, args, keywords), access, inSpace);
            }
            if (method == "StackAll")
            {
                if (
                    args.Length > 1
                    || args.Length == 1 && args[0] is not (null or long)
                    || keywords?.Keys.Any(key => key != "flag") == true
                    || args.Length == 1 && keywords?.ContainsKey("flag") == true
                )
                {
                    throw new InvalidDataException("Choose one container flag to stack.");
                }
                object? flag = args.Length == 1 ? args[0] : keywords?.GetValueOrDefault("flag");
                if (flag is not (null or long))
                {
                    throw new InvalidDataException("Invalid container stacking flag.");
                }
                return Notify(context, containers.StackAll(pilot, id, flag is long value ? checked((int)value) : null, access));
            }
            if (method == "MultiMerge" && args is [List<object?> rows, long source] && source == id && keywords is not { Count: > 0 })
            {
                var operations = rows.Select(row =>
                        BlueRead.Tuple(row, 3) is [long from, long target, long quantity] && quantity is > 0 and <= int.MaxValue
                            ? new InventoryStackMerge(from, target, (int)quantity)
                            : throw new InvalidDataException("Invalid container stack merge.")
                    )
                    .ToArray();
                return Notify(context, containers.Merge(pilot, id, operations, access));
            }
            if (method == "List" && args.Length <= 1)
            {
                object? flag = args.Length == 1 ? args[0] : keywords?.GetValueOrDefault("flag");
                if (flag is not (null or long))
                {
                    throw new InvalidDataException("Invalid container contents flag.");
                }
                return Rows(
                    containers
                        .Read(pilot, id, access, renewAnchoring: inSpace)
                        .Items.Where(item => flag is null || Equals(flag, (long)item.FlagId))
                );
            }
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Unexpected container arguments.");
            }
            if (method == "GetSelfInvItem" && args.Length == 0)
            {
                return InventoryRow.From(containers.Read(pilot, id, access, includeContents: false).Item);
            }
            if (method == "GetCapacity" && args.Length <= 1 && (args.Length == 0 || args[0] is null or long))
            {
                var contents = containers.Read(pilot, id, access);
                return new CargoContainerCapacity(contents.Capacity, contents.Items.Sum(item => item.Volume * item.Quantity));
            }
            if (method == "ALSCConfigGet" && args.Length == 0)
            {
                return (int)containers.Configuration(pilot, id, access);
            }
            if (method == "ALSCConfigSet" && args is [long configuration] && configuration is >= 0 and <= int.MaxValue)
            {
                containers.Configure(pilot, id, (CargoContainerConfiguration)configuration, access);
                return PilotCallResult.None;
            }
            if (method == "ALSCLogGet" && args is [null or long and > 0, null or long and > 0, bool or 0L or 1L])
            {
                var page = new CargoContainerAuditPage((long?)args[0], (long?)args[1], args[2] is true or 1L);
                return CargoContainerAuditRow.Rows(containers.AuditLog(pilot, id, page, access));
            }
            if (method is "ALSCLockItems" or "ALSCUnlockItems" && args is [List<object?> ids] && ids.All(item => item is long))
            {
                return Notify(context, containers.Lock(pilot, id, ids.Cast<long>().ToArray(), method == "ALSCLockItems", access));
            }
            if (qaLock)
            {
                if (args is not [long and > 0 and var item])
                {
                    throw new InvalidDataException("Choose one item in this cargo container.");
                }
                return Notify(context, containers.Lock(pilot, id, [item], method == "QALockItem", access));
            }
            if (
                args is [long passwordType, ..]
                && passwordType is (long)CargoContainerPasswordType.General or (long)CargoContainerPasswordType.Configuration
            )
            {
                var type = (CargoContainerPasswordType)passwordType;
                if (method == "HasExistingPasswordSet" && args.Length == 1)
                {
                    return containers.HasPassword(pilot, id, type);
                }
                if (method == "RetrievePassword" && args.Length == 1)
                {
                    string? password = containers.RetrievePassword(pilot, id, type);
                    // menuFunctions.RetrievePasswordALSC discards the return. Present the result through the native information dialog.
                    return new PilotCallResult.Failure(password is null ? "No password is set." : $"Container password: {password}", true);
                }
                if (method == "EnterPassword" && args is [long, string or byte[]])
                {
                    string password = BlueMarshal.Text(args[1]);
                    containers.EnterPassword(pilot, id, type, password);
                    Authorize(context, id, type, password);
                    return PilotCallResult.None;
                }
                if (method == "SetPassword" && args is [long, null or string or byte[], string or byte[]])
                {
                    string password = BlueMarshal.Text(args[2]);
                    containers.SetPassword(pilot, id, type, args[1] is null ? null : BlueMarshal.Text(args[1]), password);
                    Authorize(context, id, type, password);
                    return PilotCallResult.None;
                }
            }
            return new PilotCallResult.Failure("Invalid or unavailable container operation.");
        }
        catch (CargoContainerPasswordRequiredException error)
        {
            return method is "Add" or "MultiAdd" ? TransferPasswordRequired(context, service, error) : PasswordRequired(error);
        }
        catch (CargoCapacityException error)
        {
            return new PilotCallResult.NamedFailure("NotEnoughCargoSpace", new CargoSpaceErrorValues(error.Available, error.Required));
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
        catch (OverflowException)
        {
            return new PilotCallResult.Failure("The combined stack exceeds the supported quantity.");
        }
    }

    internal bool IsDeployed(long id) => deployed?.HandlesDeployed(id) == true;

    internal bool Handles(long id) => containers.Handles(id);

    internal PilotCallResult MoveFrom(PilotCallContext context, long destination, InventoryMoveRequest request) =>
        Notify(context, containers.Move(context.Pilot.PilotId, destination, request, Access(context, request.SourceId)));

    internal PilotCallResult TransferPasswordRequired(
        PilotCallContext context,
        string service,
        CargoContainerPasswordRequiredException error
    )
    {
        // Build 3662168 invCache retries Add through EnterPassword on the destination binding.
        Cache(context).TransferPasswordTargets[(service, error.Type)] = error.ItemId;
        return PasswordRequired(error);
    }

    internal PilotCallResult? EnterTransferPassword(
        PilotCallContext context,
        string service,
        object?[] args,
        Dictionary<string, object?>? keywords
    )
    {
        if (
            args is not [long typeValue, string or byte[]]
            || typeValue is not ((long)CargoContainerPasswordType.General or (long)CargoContainerPasswordType.Configuration)
            || keywords is { Count: > 0 }
        )
        {
            return null;
        }
        var type = (CargoContainerPasswordType)typeValue;
        var key = (service, type);
        var pending = Cache(context).TransferPasswordTargets;
        if (!pending.TryGetValue(key, out long item))
        {
            return null;
        }
        try
        {
            if (IsDeployed(item))
            {
                CheckpointDeployedAccess(context);
            }
            string password = BlueMarshal.Text(args[1]);
            containers.EnterPassword(context.Pilot.PilotId, item, type, password);
            Authorize(context, item, type, password);
            pending.Remove(key);
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal static void CheckpointDeployedAccess(PilotCallContext context)
    {
        var flight = context.Flight;
        flight.Checkpoint();
        if (context.ControlledStructureId is not null || !flight.CanTarget || flight.PreparingWarp)
        {
            throw new InvalidDataException("Use the deployed cargo container from your active ship in space outside warp.");
        }
    }

    private PilotCallResult Move(
        PilotCallContext context,
        long destination,
        InventoryMoveRequest request,
        CargoContainerAccess access,
        bool inSpace
    )
    {
        var changes = containers.Move(context.Pilot.PilotId, destination, request, access, Access(context, request.SourceId));
        if (inSpace && changes.Count > 0)
        {
            context.Flight.RefreshWrecks();
            SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.Jettison);
        }
        return Notify(context, changes);
    }

    internal static PilotCallResult PasswordRequired(CargoContainerPasswordRequiredException error) =>
        new PilotCallResult.NamedFailure(
            error.Type == CargoContainerPasswordType.General ? "SCGeneralPasswordRequired" : "SCConfigPasswordRequired",
            BlueEmpty.Dictionary
        );

    private PilotCallResult ValidateOpen(PilotCallContext context, string method, object?[] args, Dictionary<string, object?>? keywords)
    {
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Unexpected container validation arguments.");
            }
            var rows = (method, args) switch
            {
                ("ValidateItemCanBeOpened", [BluePackedRow row]) => new[] { row },
                ("ValidateItemListCanBeOpened", [List<object?> list]) when list.All(row => row is BluePackedRow) =>
                    list.Cast<BluePackedRow>().ToArray(),
                _ => throw new InvalidDataException("Choose inventory items to open."),
            };
            Span<byte> data = stackalloc byte[InventoryWire.PackedSize];
            foreach (var row in rows)
            {
                if (!InventoryWire.IsInventoryDescriptor(row.Descriptor))
                {
                    throw new InvalidDataException("Invalid container inventory row.");
                }
                row.Unpack(data);
                long id = BinaryPrimitives.ReadInt64LittleEndian(data);
                // Treat every client-supplied ownership, type and location field as untrusted.
                if (IsDeployed(id))
                {
                    CheckpointDeployedAccess(context);
                }
                containers.Read(context.Pilot.PilotId, id, Access(context, id), includeContents: false);
            }
            return true;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static PilotCallResult Notify(PilotCallContext context, IReadOnlyList<InventoryChange> changes)
    {
        foreach (var change in changes)
        {
            InventoryChangesWire.NotifyItemChange(context, change);
        }
        return PilotCallResult.None;
    }

    private static BlueList<InventoryRow> Rows(IEnumerable<InventoryItem> items) => new(items.Select(InventoryRow.From).ToArray());

    private static InventoryMoveRequest MoveRequest(string method, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (args is not [var selection, long source] || keywords?.Keys.Any(key => key is not ("flag" or "qty")) == true)
        {
            throw new InvalidDataException("Choose cargo and a source inventory.");
        }
        long[] ids = (method, selection) switch
        {
            ("Add", long id) => [id],
            ("MultiAdd", List<object?> list) when list.All(item => item is long) => list.Cast<long>().ToArray(),
            _ => throw new InvalidDataException("Invalid cargo selection."),
        };
        object? flag = keywords?.GetValueOrDefault("flag");
        object? quantity = keywords?.GetValueOrDefault("qty");
        if (
            flag is not (null or (long)InventoryFlag.None or (long)InventoryFlag.Locked or (long)InventoryFlag.Unlocked)
            || quantity is not (null or long and > 0 and <= int.MaxValue)
        )
        {
            throw new InvalidDataException("Invalid container flag or quantity.");
        }
        return new(ids, source, flag is long value ? (int)value : (int)InventoryFlag.None, quantity is long count ? (int)count : null);
    }
}

internal sealed record CargoContainerCapacity(double Capacity, double Used) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance("utillib.KeyVal", new Dictionary<string, object?> { ["capacity"] = Capacity, ["used"] = Used });
}

internal sealed record CargoContainerAuditRow(CargoContainerAuditEntry Entry) : BlueModel
{
    private static readonly string[] Columns =
    [
        "logID",
        "inventoryMgrLocationID",
        "locationID",
        "flagID",
        "actionID",
        "arg1",
        "arg2",
        "logDate",
        "actorID",
        "status",
    ];

    internal static CompatibilityRowset Rows(IReadOnlyList<CargoContainerAuditEntry> entries) =>
        new(Columns, entries.Select(entry => new CargoContainerAuditRow(entry)).ToArray());

    public override object ToBlue() =>
        new List<object?>
        {
            Entry.Id,
            Entry.DockableOrSystemId,
            Entry.LocationId,
            Entry.FlagId,
            (int)Entry.Action,
            Entry.Argument1,
            Entry.Argument2,
            Entry.Date,
            Entry.ActorId,
            Entry.Succeeded ? 1 : 0,
        };
}
