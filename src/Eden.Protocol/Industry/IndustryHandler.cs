using Eden.Gameplay.Corporations;
using Eden.Gameplay.Economy;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Corporations;
using Eden.Protocol.Docking;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;

namespace Eden.Protocol.Industry;

[Injectable(InjectionType.Scoped)]
internal sealed class IndustryHandler(
    IPilotIndustry industry,
    CargoContainerHandler? containers = null,
    CorporationWalletHandler? corporationWallet = null,
    IStarbaseAssemblies? assemblies = null
) : ISelectedPilotCallHandler
{
    private const int BlueprintResultLimit = 10_000;
    private static readonly string[] s_unusedAssemblyRates =
    [
        "taxAlliance",
        "taxStandingsHorrible",
        "taxStandingsBad",
        "taxStandingsNeutral",
        "taxStandingsGood",
        "taxStandingsHigh",
    ];
    private long _nextMonitor;
    private long _monitor;
    private long? _station;
    private long? _facilityRevision;
    private IReadOnlyDictionary<long, StarbaseAssemblyStatus> _observedAssemblies = new Dictionary<long, StarbaseAssemblyStatus>();
    private (long OwnerId, long Revision)? _corporationJobs;
    private IndustryStorage? _input;
    private IndustryActivity? _activity;
    private IReadOnlyDictionary<int, long> _available = new Dictionary<int, long>();
    public bool IsMonitoring => _station.HasValue || _facilityRevision.HasValue || _corporationJobs.HasValue;

    public void Reset()
    {
        _station = null;
        _facilityRevision = null;
        _observedAssemblies = new Dictionary<long, StarbaseAssemblyStatus>();
        _corporationJobs = null;
        _input = null;
        _activity = null;
        _monitor = 0;
        _available = new Dictionary<int, long>();
    }

    private IndustryFacilityReply Facility(IndustryFacility facility) =>
        new(facility, industry.ProductTypes(facility.Id), industry.ScienceProductCategories());

    private static BlueprintReply Blueprint(OwnedBlueprint blueprint) => new(blueprint);

    private static IndustryJobReply Job(IndustryJobDetails job) => new(job);

    public void Advance(PilotCallContext context)
    {
        if (!context.Selected)
        {
            return;
        }
        if (_facilityRevision is long previous && industry.FacilityRevision() is var revision && previous != revision)
        {
            _facilityRevision = revision;
            context.Notifications.Add(new IndustrySystemActivityUpdated());
            if (assemblies is not null)
            {
                var currentAssemblies = assemblies.AssemblyFacilities(context.Pilot.PilotId, context.Pilot.SystemId);
                foreach (long id in _observedAssemblies.Keys.Union(currentAssemblies.Keys))
                {
                    bool known = _observedAssemblies.TryGetValue(id, out var previousAssembly);
                    bool found = currentAssemblies.TryGetValue(id, out var assembly);
                    if (known != found || previousAssembly != assembly)
                    {
                        context.Notifications.Add(new StructureIndustryFacilityChanged(id));
                    }
                }
                _observedAssemblies = currentAssemblies;
            }
        }
        if (_corporationJobs is { } corporation)
        {
            if (context.Pilot.CorpId != corporation.OwnerId)
            {
                _corporationJobs = null;
            }
            else
            {
                var updates = industry.CorporationJobUpdates(context.Pilot.PilotId, corporation.OwnerId, corporation.Revision);
                _corporationJobs = (corporation.OwnerId, updates.Revision);
                foreach (var job in updates.Changes)
                {
                    context.Notifications.Add(new CorporationIndustryJobChanged(job));
                    InventoryChangesWire.NotifyBlueprintsUpdated(context, corporation.OwnerId);
                }
            }
        }
        if (_station is not long station)
        {
            return;
        }
        IReadOnlyDictionary<int, long> current;
        try
        {
            current = industry.Materials(context.Pilot.PilotId, station, Access(context, _input), _activity);
        }
        catch (Exception error) when (error is InvalidDataException or CargoContainerPasswordRequiredException)
        {
            _station = null;
            _available = new Dictionary<int, long>();
            context.Notifications.Add(new IndustryMaterialsChanged(_monitor, _available));
            return;
        }
        if (current.Count != _available.Count || current.Any(v => _available.GetValueOrDefault(v.Key) != v.Value))
        {
            _available = current;
            context.Notifications.Add(new IndustryMaterialsChanged(_monitor, current));
        }
    }

    private static Dictionary<string, object?> Values(object? value) =>
        value switch
        {
            Dictionary<string, object?> values => values,
            BlueInstance { Name: "utillib.KeyVal", State: Dictionary<string, object?> values } => values,
            BlueNewObject { Name: BlueNewObject.IndustryLocationClass, State: Dictionary<string, object?> values } => values,
            _ => throw new InvalidDataException("Invalid industry request data."),
        };

    private static long Number(Dictionary<string, object?> values, string key) =>
        values.GetValueOrDefault(key) is long number ? number : throw new InvalidDataException($"Missing industry {key}.");

    private static int Integer(Dictionary<string, object?> values, string key) => checked((int)Number(values, key));

    private static bool IsTrue(object? value) => value is true or 1L;

    private void ObserveOwner(long pilotId, long ownerId)
    {
        if (pilotId != ownerId && _corporationJobs?.OwnerId != ownerId)
        {
            _corporationJobs = (ownerId, industry.CorporationJobUpdates(pilotId, ownerId, null).Revision);
        }
    }

    private static IReadOnlyList<long> FacilityIds(object?[] args, Dictionary<string, object?>? keywords)
    {
        if (args is not [var selection] || keywords is { Count: > 0 })
        {
            throw new InvalidDataException("Choose one collection of industry facility IDs.");
        }
        IEnumerable<object?> values = selection switch
        {
            List<object?> list => list,
            object?[] tuple => tuple,
            HashSet<long> set => set.Cast<object?>(),
            _ => throw new InvalidDataException("Invalid industry facility ID collection."),
        };
        return values
            .Select(value =>
                value is long id && id > 0 ? id : throw new InvalidDataException("Industry facility IDs must be positive integers.")
            )
            .Distinct()
            .ToArray();
    }

    private IndustryStorage? Access(PilotCallContext context, IndustryStorage? location) =>
        location is null ? null : location with { Access = containers?.Access(context, location.Id) };

    private IndustryStorage CheckLocation(
        PilotCallContext context,
        Dictionary<string, object?> request,
        string key,
        IndustryActivity? activity
    )
    {
        var location = Values(request.GetValueOrDefault(key));
        long station = Number(request, "facilityID");
        long id = Number(location, "itemID");
        int flag = Integer(location, "flagID");
        long owner = Number(location, "ownerID");
        if (
            owner != context.Pilot.PilotId && owner != context.Pilot.CorpId
            || !industry.Locations(context.Pilot.PilotId, station, activity, owner).Any(entry => entry.Id == id && entry.FlagId == flag)
        )
        {
            throw new InvalidDataException("Choose an industry storage location belonging to the job owner.");
        }
        return Access(context, new(id, flag, OwnerId: owner))!;
    }

    private IndustryMonitorReply Connect(PilotCallContext context, object? request)
    {
        var values = Values(request);
        IndustryActivity? activity = values.ContainsKey("activityID") ? (IndustryActivity)Integer(values, "activityID") : null;
        var input = CheckLocation(context, values, "inputLocation", activity);
        long station = Number(values, "facilityID");
        var available = industry.Materials(context.Pilot.PilotId, station, input, activity);
        _monitor = checked(++_nextMonitor);
        _station = station;
        _available = available;
        _input = input;
        _activity = activity;
        return new IndustryMonitorReply(_monitor, _available);
    }

    private long Install(PilotCallContext context, object? request)
    {
        var values = Values(request);
        var activity = (IndustryActivity)Integer(values, "activityID");
        long station = Number(values, "facilityID");
        if (assemblies?.OwnsAssembly(station) == true)
        {
            StarbaseTowerHandler.Ready(context);
        }
        var input = CheckLocation(context, values, "inputLocation", activity);
        var output = CheckLocation(context, values, "outputLocation", activity);
        var blueprint = industry.Blueprint(context.Pilot.PilotId, Number(values, "blueprintID"));
        // AttachSessionToJob sends the pilot's corporation for both personal and corporation jobs.
        // The blueprint owner identifies the job owner.
        var corporation = values.GetValueOrDefault("corporationID");
        long owner = blueprint.Item.OwnerId;
        if (
            Number(values, "characterID") != context.Pilot.PilotId
            || !IndustryDefinitions.Activities.Contains(activity)
            || corporation is not null && !Equals(corporation, (long)context.Pilot.CorpId)
            || values.GetValueOrDefault("account") is not object?[] { Length: 2 } account
            || !Equals(account[0], owner)
            || account[1] is not long key
            || input.OwnerId != owner
            || output.OwnerId != owner
            || (
                owner == context.Pilot.PilotId
                    ? key != (long)WalletAccountKey.Cash
                    : owner != context.Pilot.CorpId || key is < CorporationWalletRules.MasterKey or > CorporationWalletRules.LastKey
            )
        )
        {
            throw new InvalidDataException("Use the blueprint owner's account and storage with the current installation quote.");
        }
        var materials = values.GetValueOrDefault("materials") switch
        {
            Dictionary<string, object?> { Count: 0 } => new Dictionary<int, int>(),
            Dictionary<long, object?> items when items.Values.All(v => v is long) => items.ToDictionary(
                i => checked((int)i.Key),
                i => checked((int)(long)i.Value!)
            ),
            _ => throw new InvalidDataException("Missing industry material quote."),
        };
        double seconds = values.GetValueOrDefault("time") switch
        {
            long n => n,
            double n => n,
            _ => throw new InvalidDataException("Missing industry time quote."),
        };
        // Build 3662168 Job._get_time rounds very short previews to zero.
        // Normalize that wire quote to the server's one-second minimum;
        // authoritative rules still verify the actual calculated duration.
        if (seconds == 0)
        {
            seconds = IndustryDefinitions.MinimumJobSeconds;
        }
        // Job.dump leaves productTypeID as None for a single-output recipe.
        // The server resolves that product from the owned blueprint's catalog.
        int? product = values.TryGetValue("productTypeID", out var selectedProduct)
            ? selectedProduct switch
            {
                null => null,
                long type => checked((int)type),
                _ => throw new InvalidDataException("Invalid industry product selection."),
            }
            : throw new InvalidDataException("Missing industry product selection.");
        // Job.dump includes licensedRuns for every activity; its getter defaults to one.
        // Only copying uses this field. Other typed requests use zero for no copy output.
        int licensedRuns =
            activity == IndustryActivity.Copying && values.GetValueOrDefault("licensedRuns") is not null
                ? Integer(values, "licensedRuns")
                : 0;
        var result = industry.Install(
            context.Pilot.PilotId,
            new(
                Number(values, "blueprintID"),
                Integer(values, "blueprintTypeID"),
                station,
                Integer(values, "runs"),
                product,
                seconds,
                materials,
                new ManufacturingCharge(QuotedCents(values, "cost"), QuotedCents(values, "tax"), 0),
                activity,
                licensedRuns,
                input,
                output,
                containers?.Access(context, blueprint.Item.LocationId),
                owner == context.Pilot.PilotId ? null : new((int)owner, (int)key)
            )
        );
        Notify(context, result);
        return result.Job.Id;
    }

    private void Notify(PilotCallContext context, IndustryResult result)
    {
        if (result.BalanceCents is long balance)
        {
            if (result.CorporationAccount is { } account)
            {
                if (corporationWallet is not null)
                {
                    corporationWallet.Notify(context, account.CorporationId, account.Key, balance);
                }
                else
                {
                    context.Notifications.Add(new CorporationBalanceChanged(account.CorporationId, account.Key, balance));
                }
            }
            else
            {
                context.Notifications.Add(new AccountBalanceChanged(context.Pilot.PilotId, balance / 100d));
            }
        }
        foreach (var change in result.Changes)
        {
            InventoryChangesWire.NotifyItemChange(context, change);
        }
        var job = result.Job;
        context.Notifications.Add(new IndustryJobChanged(job));
        InventoryChangesWire.NotifyBlueprintsUpdated(context, job.OwnerId);
    }

    private static IReadOnlyList<IndustryDelivery> DeliveryBatch(object? value)
    {
        // Build 3662168 IndustryService.CompleteJobs sends one list of (jobID, solarSystemID) tuples.
        if (value is not List<object?> rows || rows.Count > IndustryDefinitions.MaximumDeliveryBatch)
        {
            throw new InvalidDataException("Deliver a list of job and solar-system pairs.");
        }
        var deliveries = rows.Select(row =>
                row is object?[] { Length: 2 } pair
                && pair[0] is long job
                && job > 0
                && pair[1] is long system
                && system is > 0 and <= int.MaxValue
                    ? new IndustryDelivery(job, (int)system)
                    : throw new InvalidDataException("Each delivery needs a job ID and its solar-system ID.")
            )
            .ToArray();
        IndustryDeliveryRules.Validate(deliveries);
        return deliveries;
    }

    private static long QuotedCents(Dictionary<string, object?> values, string name)
    {
        double isk = values.GetValueOrDefault(name) switch
        {
            long number => number,
            double number => number,
            _ => throw new InvalidDataException("Missing industry price quote."),
        };
        if (!double.IsFinite(isk) || isk < 0 || isk != Math.Truncate(isk))
        {
            throw new InvalidDataException("Invalid industry price quote.");
        }
        return checked((long)((decimal)isk * 100));
    }

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        // The native Industry button checks both factory and laboratory access
        // before opening its shared window; each install verifies its activity service.
        bool standing =
            service == "corpStationMgr"
            && method == "DoStandingCheckForStationService"
            && args is [(long)StationService.Manufacturing or (long)StationService.Laboratory];
        if (!standing && service is not ("industryManager" or "blueprintManager" or "facilityManager" or "industryMonitor"))
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            long pilotId = context.Pilot.PilotId;
            if (service == "facilityManager" && method is "GetFacilities" or "GetFacilitiesByID" or "GetFacility")
            {
                if (_facilityRevision is null && assemblies is not null)
                {
                    _observedAssemblies = assemblies.AssemblyFacilities(pilotId, context.Pilot.SystemId);
                }
                _facilityRevision ??= industry.FacilityRevision();
            }
            if (standing)
            {
                industry.CheckAccess(pilotId, context.Pilot.DockedLocationId);
                return PilotCallResult.None;
            }
            switch (service, method)
            {
                case ("blueprintManager", "GetLimits") when args.Length == 0:
                    return new BlueprintLimits(BlueprintResultLimit);
                case ("blueprintManager", "GetBlueprintData") when args is [long item]:
                    return Blueprint(industry.Blueprint(pilotId, item));
                case ("blueprintManager", "GetBlueprintDataByOwner")
                    when args is [long owner, null or long] && (owner == pilotId || owner == context.Pilot.CorpId):
                    ObserveOwner(pilotId, owner);
                    var blueprints = industry.Blueprints(pilotId, args[1] is long facility ? facility : null, owner);
                    return new BlueprintOwnerReply(blueprints, BlueprintResultLimit);
                case ("facilityManager", "GetFacilities") when args.Length == 0:
                    var categories = industry.ScienceProductCategories();
                    return new BlueList<IndustryFacilityReply>(
                        industry
                            .Facilities(pilotId)
                            .Select(f => new IndustryFacilityReply(f, industry.ProductTypes(f.Id), categories))
                            .ToArray()
                    );
                case ("facilityManager", "GetFacility") when args is [long station]:
                    return Facility(industry.Facility(pilotId, station));
                case ("facilityManager", "GetFacilityTaxes"):
                    // Build 3662168's FacilityService passes the selected character's corporation.
                    if (args is not [long and > 0 and var facilityId, long corporation] || corporation != context.Pilot.CorpId)
                    {
                        throw new InvalidDataException("Choose a facility and the selected pilot's corporation.");
                    }
                    if (keywords is { Count: > 0 })
                    {
                        throw new InvalidDataException("Facility taxes do not accept keyword arguments.");
                    }
                    var priced =
                        industry.FacilitiesById(pilotId, [facilityId]).SingleOrDefault()
                        ?? throw new InvalidDataException("This industry facility is unavailable.");
                    return new IndustryFacilityTaxReply(priced.Tax);
                case ("facilityManager", "SetFacilityTaxes"):
                    return SetAssemblyTax(context, args, keywords);
                case ("facilityManager", "GetFacilitiesByID"):
                    var selectedFacilities = industry.FacilitiesById(pilotId, FacilityIds(args, keywords));
                    var selectedCategories = industry.ScienceProductCategories();
                    return new BlueList<IndustryFacilityReply>(
                        selectedFacilities
                            .Select(f => new IndustryFacilityReply(f, industry.ProductTypes(f.Id), selectedCategories))
                            .ToArray()
                    );
                case ("facilityManager", "GetFacilityLocations")
                    when args is [long station, long owner] && (owner == pilotId || owner == context.Pilot.CorpId):
                    return new BlueList<IndustryInventoryLocationReply>(
                        industry
                            .Locations(pilotId, station, ownerId: owner)
                            .Select(location => new IndustryInventoryLocationReply(location))
                            .ToArray()
                    );
                case ("facilityManager", "GetMaxActivityModifiers") when args.Length == 0:
                    return new BlueMap<IndustryActivity, double>(industry.MaximumCostIndices());
                case ("industryManager", "GetJobsByOwner")
                    when args is [long owner, var completed] && (owner == pilotId || owner == context.Pilot.CorpId):
                    ObserveOwner(pilotId, owner);
                    return new BlueList<IndustryJobReply>(industry.Jobs(pilotId, IsTrue(completed), owner).Select(Job).ToArray());
                case ("industryManager", "GetJob") when args is [long job]:
                    return Job(industry.Job(pilotId, job));
                case ("industryManager", "GetJobCounts") when args is [long owner] && owner == pilotId:
                    return new BlueMap<IndustryActivity, int>(industry.JobCounts(pilotId));
                case ("industryManager", "InstallJob") when args is [var request]:
                    return Install(context, request);
                case ("industryManager", "CompleteManyJobs"):
                    if (keywords is { Count: > 0 })
                    {
                        throw new InvalidDataException("Bulk delivery does not accept keyword arguments.");
                    }
                    if (args.Length != 1)
                    {
                        throw new InvalidDataException("Deliver one list of job and solar-system pairs.");
                    }
                    var batchResults = industry.DeliverMany(pilotId, DeliveryBatch(args[0]));
                    foreach (var completion in batchResults)
                    {
                        Notify(context, completion);
                    }
                    return PilotCallResult.None;
                case ("industryManager", "CompleteJob" or "CancelJob") when args is [long job, long system]:
                    var result =
                        method == "CompleteJob"
                            ? industry.Deliver(pilotId, job, checked((int)system))
                            : industry.Cancel(pilotId, job, checked((int)system));
                    Notify(context, result);
                    return PilotCallResult.None;
                case ("industryMonitor", "ConnectJob") when args is [var request]:
                    return Connect(context, request);
                case ("industryMonitor", "DisconnectJob") when args is [null or long]:
                    // Build 3662168 disconnects by the preview's monitor ID. An older
                    // preview can finish closing after its replacement has connected.
                    if (args[0] is null || Equals(args[0], _monitor))
                    {
                        _station = null;
                    }
                    return PilotCallResult.None;
                default:
                    return PilotCallResult.Unsupported;
            }
        }
        catch (CargoContainerPasswordRequiredException error)
        {
            return CargoContainerHandler.PasswordRequired(error);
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
            return new PilotCallResult.Failure("The industry job exceeds the supported quantity or time limit.");
        }
    }

    private PilotCallResult SetAssemblyTax(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (
            assemblies is null
            || args is not [long id, long corporation, Dictionary<string, object?> rates]
            || id <= 0
            || corporation != context.Pilot.CorpId
            || keywords is { Count: > 0 }
            || rates.Count != s_unusedAssemblyRates.Length + 1
            || s_unusedAssemblyRates.Any(key => !rates.TryGetValue(key, out var value) || value is not null)
        )
        {
            throw new InvalidDataException("Supply the corporation tax for an owned ammunition assembly array.");
        }
        double rate = rates.GetValueOrDefault("taxCorporation") switch
        {
            double fraction => fraction,
            long whole => whole,
            _ => double.NaN,
        };
        double scaled = rate * StarbaseAssemblyRules.TaxScale;
        if (!double.IsFinite(scaled) || scaled < 0 || scaled > StarbaseAssemblyRules.MaximumTax)
        {
            throw new InvalidDataException("Choose a valid corporation tax rate.");
        }
        StarbaseTowerHandler.Ready(context);
        assemblies.SetAssemblyTax(context.Pilot.PilotId, context.Pilot.ShipId, id, context.Pilot.CorpId, checked((int)Math.Round(scaled)));
        return PilotCallResult.None;
    }
}
