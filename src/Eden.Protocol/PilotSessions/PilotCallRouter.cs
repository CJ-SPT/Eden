using Eden.Gameplay.Alliances;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Insurance;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Repair;
using Eden.Gameplay.Skills;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Corporations;
using Eden.Protocol.Development;
using Eden.Protocol.Docking;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

internal interface IPilotCallHandler
{
    PilotCallResult Call(PilotCallContext context, string service, string method, object? arguments, Dictionary<string, object?>? keywords);
}

internal interface ISelectedPilotCallHandler
{
    PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    );
}

internal sealed class PilotCallContext(
    long accountId,
    AccountProfile account,
    IReadOnlyList<DockedPilot> roster,
    Func<DockedPilot, FlightSession> startFlight,
    long sessionId,
    SignedSettings signedSettings
) : IDisposable
{
    public long AccountId { get; } = accountId;
    internal long SessionId { get; } = sessionId;
    internal long? StartedTimestamp { get; init; }
    internal string LanguageId { get; set; } = SessionLanguage.DefaultId;
    internal bool ReportedRequestedDisconnect { get; set; }
    public long Roles { get; init; } = (long)PilotRole.Player;
    public AccountProfile Account { get; } = account;
    public IReadOnlyList<DockedPilot> Roster { get; set; } = roster;
    public FlightSession? ActiveFlight { get; private set; }
    internal int? PendingResculptGender { get; set; }
    internal int? PendingBloodlineId { get; set; }
    internal int? PendingGenderId { get; set; }
    private SafeLogoffCountdown? _safeLogoff;
    private (long PilotId, long ShipId, int SystemId, IReadOnlyDictionary<long, CombatProbeScanResult> Contacts)? _combatProbeContacts;
    internal SafeLogoffCountdown? SafeLogoff
    {
        get => _safeLogoff;
        set
        {
            if (_safeLogoff is { } previous && previous.TargetingWatch != value?.TargetingWatch)
            {
                previous.TargetingWatch.Dispose();
            }
            _safeLogoff = value;
        }
    }
    internal Eden.Gameplay.Structures.IStructureControlLease? StructureControl { get; private set; }
    internal long? ControlledStructureId => StructureControl?.StructureId;

    internal void TakeStructureControl(Eden.Gameplay.Structures.IStructureControlLease lease)
    {
        if (StructureControl != lease)
        {
            ReleaseStructureControl();
            StructureControl = lease;
        }
        Flight.SetStructureControl(lease.StructureId);
    }

    internal void ReleaseStructureControl()
    {
        StructureControl?.Dispose();
        StructureControl = null;
        ActiveFlight?.SetStructureControl(null);
    }

    public DockedPilot? DestroyedShip { get; private set; }
    internal ClientActivityObservation? ClientActivity { get; set; }
    internal DungeonEditorPosition? DungeonEditor { get; set; }
    public FlightSession Flight => ActiveFlight ?? throw new InvalidOperationException("Select a pilot before entering flight.");

    public void Select(DockedPilot pilot)
    {
        ReleaseStructureControl();
        DungeonEditor = null;
        ReleaseReference(DungeonEditorHandler.BoundService);
        _combatProbeContacts = null;
        ReportedSkillTypes.Clear();
        ObserveExpertSystems(null);
        PendingResculptGender = null;
        DestroyedShip = null;
        ClientActivity = null;
        ActiveFlight = startFlight(pilot);
    }

    public void ChangeShip(DockedPilot pilot)
    {
        ReleaseStructureControl();
        bool sameStation =
            ActiveFlight?.Pilot is { Position: null } previous
            && pilot.Position is null
            && previous.DockedLocationId == pilot.DockedLocationId;
        DestroyedShip = null;
        ActiveFlight?.Dispose();
        // The client binds the incoming ship's inventory before Board. Keep
        // station inventories usable through boarding, including that binding.
        if (!sameStation)
        {
            ReleaseLocationReferences();
        }
        ActiveFlight = startFlight(pilot);
        Roster = Roster.Select(p => p.PilotId == pilot.PilotId ? pilot : p).ToArray();
    }

    public void ReplaceDestroyedShip(
        DockedPilot pilot,
        IReadOnlyList<StaticSpaceObject>? destination = null,
        IReadOnlyList<InventoryItem>? items = null
    )
    {
        ReleaseStructureControl();
        DestroyedShip = Pilot;
        Flight.ReplaceDestroyedShip(pilot, destination, items);
        Roster = Roster.Select(p => p.PilotId == pilot.PilotId ? pilot : p).ToArray();
    }

    internal void ApplySpaceBoarding(SpaceBoardingResult result, IReadOnlyList<InventoryItem> replacementItems)
    {
        ReleaseStructureControl();
        DestroyedShip = result.Vacated is null ? Pilot : null;
        Flight.ApplySpaceBoarding(result, replacementItems);
        Roster = Roster.Select(p => p.PilotId == Pilot.PilotId ? Pilot : p).ToArray();
    }

    public void Dispose()
    {
        SafeLogoff = null;
        ReleaseStructureControl();
        ActiveFlight?.Dispose();
    }

    public void LogOff()
    {
        ReleaseStructureControl();
        ActiveFlight?.Dispose();
        ActiveFlight = null;
        PendingResculptGender = null;
        SafeLogoff = null;
        DestroyedShip = null;
        ClientActivity = null;
        NextSkillCompletion = null;
        _combatProbeContacts = null;
        ReportedSkillTypes.Clear();
        ObserveExpertSystems(null);
        DungeonEditor = null;
        _bindings.ReleasePilotReferences();
        NotificationsBeforeFlight.Clear();
        Notifications.Clear();
        _scheduledNotifications.Clear();
    }

    public DockedPilot Pilot => Flight.Pilot;
    public SignedSettings SignedSettings { get; } = signedSettings;
    public bool LocalizationQaWrap { get; set; }
    public bool AssetHoldingItemValidationEnabled { get; set; } = true;
    public bool AssetHoldingItemFailureEnabled { get; set; }
    public bool Selected => ActiveFlight is not null;
    public long? NextSkillCompletion { get; set; }
    internal ExpertSystemState? ExpertSystems { get; private set; }
    internal long? NextExpertSystemExpiry { get; private set; }

    internal void ObserveExpertSystems(ExpertSystemState? state)
    {
        ExpertSystems = state;
        NextExpertSystemExpiry = state?.Systems.Min(system => (long?)system.ExpiresAt);
    }

    internal HashSet<int> ReportedSkillTypes { get; } = [];
    public List<PilotNotification> Notifications { get; } = [];

    private readonly Queue<(DateTimeOffset Due, PilotNotification Notice)> _scheduledNotifications = new();

    internal void ScheduleNotification(DateTimeOffset due, PilotNotification notice) => _scheduledNotifications.Enqueue((due, notice));

    internal void AdvanceScheduledNotifications(DateTimeOffset now)
    {
        while (_scheduledNotifications.TryPeek(out var scheduled) && scheduled.Due <= now)
        {
            Notifications.Add(_scheduledNotifications.Dequeue().Notice);
        }
    }

    // Combat text resolves the target's slim item, including on a fatal hit.
    // Deliver it before Destiny removes that ball from the client's park.
    public List<PilotNotification> NotificationsBeforeFlight { get; } = [];

    private readonly PilotBindings _bindings = new(sessionId);

    public void ReleaseFleetReferences(long? keepFleet = null) => _bindings.ReleaseFleetReferences(keepFleet);

    public void ReleaseCorporationReferences() => _bindings.ReleaseCorporationReferences();

    public void ReleaseLocationReferences()
    {
        DestroyedShip = null;
        _combatProbeContacts = null;
        _bindings.ReleaseLocationReferences();
    }

    internal void ClearCombatProbeContacts() => _combatProbeContacts = null;

    internal void RecordCombatProbeContacts(int systemId, IReadOnlyList<CombatProbeScanResult> contacts) =>
        _combatProbeContacts = (Pilot.PilotId, Pilot.ShipId, systemId, contacts.ToDictionary(result => result.Contact.ItemId));

    internal IReadOnlyList<CombatProbeScanResult> CombatProbeResults() => CurrentCombatProbeContacts?.Values.ToArray() ?? [];

    internal SpacePosition? CombatProbePosition(long itemId) =>
        CurrentCombatProbeContacts?.GetValueOrDefault(itemId) is { Certainty: >= 1 } result ? result.Position : null;

    private IReadOnlyDictionary<long, CombatProbeScanResult>? CurrentCombatProbeContacts =>
        _combatProbeContacts is { } scan
        && ActiveFlight?.Pilot is { Position: not null } pilot
        && pilot.PilotId == scan.PilotId
        && pilot.ShipId == scan.ShipId
        && pilot.SystemId == scan.SystemId
            ? scan.Contacts
            : null;

    public string? ResolveReference(object? objectId) => _bindings.ResolveReference(objectId);

    public void ReleaseReference(string service) => _bindings.ReleaseReference(service);

    public BlueObjectReference Reference(string service, PilotBindingLifetime lifetime = PilotBindingLifetime.Pilot) =>
        _bindings.Reference(service, lifetime);
}

[Injectable(InjectionType.Scoped)]
internal sealed class PilotCallRouter(
    IEnumerable<IPilotCallHandler> accountHandlers,
    IEnumerable<ISelectedPilotCallHandler> selectedHandlers,
    IAlliances? alliances = null,
    ICorporationStorage? officeStorage = null,
    IAbyssalPlaytest? abyssalPlaytest = null
)
{
    // Build 3662168 eveMoniker.GetLocationBindParams uses inventory group IDs for its moniker tuple.
    private const int SolarSystemGroupId = 5;
    private const int StationGroupId = 15;

    public string ResolveService(PilotCallContext context, object?[] route, object? objectId)
    {
        return route switch
        {
            [1L, (long)PilotLogin.NodeId, null, _] when context.Selected => context.ResolveReference(objectId) ?? "unknown binding",
            [1L, (long)PilotLogin.NodeId, null, _]
                when context.ResolveReference(objectId) is { } accountBinding
                    && accountBinding.StartsWith(PopulationCapHandler.BindingPrefix, StringComparison.Ordinal) => accountBinding,
            [1L, _, null, _] => "unknown binding",
            [1L, _, var name, _] => NamedService(name),
            [8L, var name, _] => NamedService(name),
            _ => throw new InvalidDataException("Invalid service address."),
        };
    }

    private static string NamedService(object? value)
    {
        string name = BlueMarshal.Text(value);
        return name.StartsWith('@') ? "unknown binding" : name;
    }

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Action<string> report,
        Dictionary<string, object?>? keywords = null
    )
    {
        keywords = ServiceKeywords(keywords);
        if (
            context.Selected
            && context.Pilot.SystemId == AbyssalPlaytestRules.SystemId
            && abyssalPlaytest?.Occupied == true
            && (service, method) is not ("userSvc", "UserLogOffCharacter")
            && (
                !abyssalPlaytest.Owns(AbyssalPlaytestHandler.Pilot(context))
                || !AbyssalPlaytestHandler.AllowsCall(service, method, arguments as object?[] ?? [])
            )
        )
        {
            return new PilotCallResult.Failure("Use the Abyssal content tool or a return beacon to continue.");
        }
        if (
            context.Selected
            && context.Pilot.SystemId == DungeonPlaytestRules.SystemId
            && !DungeonEditorHandler.AllowsPlaytestCall(service, method, arguments as object?[] ?? [])
        )
        {
            return new PilotCallResult.Failure("Finish or reset the private navigation exercise before using that action.");
        }
        foreach (var handler in accountHandlers)
        {
            PilotCallResult result = handler.Call(context, service, method, arguments, keywords);
            if (result is not PilotCallResult.UnsupportedCall)
            {
                return result;
            }
        }
        object?[] args;
        if (arguments is object?[] array)
        {
            args = array;
        }
        else if (arguments is IList<object?> list)
        {
            args = list.ToArray();
        }
        else
        {
            return PilotCallResult.Unsupported;
        }
        return context.Selected
            ? CallSelected(context, service, method, args, report, keywords)
            : UnhandledClientRoutes.Reject(service, method, args, report);
    }

    private PilotCallResult CallSelected(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Action<string> report,
        Dictionary<string, object?>? keywords
    )
    {
        keywords = ServiceKeywords(keywords);
        if (
            context.ControlledStructureId.HasValue
            && (
                service == "ship" && method is "Undock" or "Board" or "LeaveShip"
                || service == "beyonce" && method.StartsWith("Cmd", StringComparison.Ordinal)
            )
        )
        {
            return new PilotCallResult.Failure("Release structure control before moving or boarding your ship.");
        }
        if (
            service
            is "jumpCloneSvc"
                or "invbroker"
                or "dogmaIM"
                or "i2"
                or "abyssal_content_manager"
                or "corpRegistry"
                or "allianceRegistry"
                or "crimewatch"
                or "warRegistry"
                or "warStatisticMgr"
                or "ship"
                or "insuranceSvc"
                or "beyonce"
                or "entity"
                or "corpStationMgr"
                or "officeManager"
                or "structure"
                or "reprocessingSvc"
                or "repairSvc"
                or "charMgr"
                or "agentMgr"
                or "planetMgr"
                or "planetOrbitalRegistryBroker"
                or "posMgr"
        )
        {
            if (
                service == "abyssal_content_manager"
                && method is "MachoResolveObject" or "MachoBindObject"
                && (
                    !AbyssalContentInspectionHandler.CanInspect(context)
                    || args.Length != (method == "MachoResolveObject" ? 1 : 2)
                    || !Equals(args[0], (long)context.Pilot.SystemId)
                    || keywords is { Count: > 0 }
                )
            )
            {
                return new PilotCallResult.Failure("Bind the Abyssal Content Tool in your current system as QA.");
            }
            if (service == "i2" && method is "MachoResolveObject" or "MachoBindObject")
            {
                if (!DeveloperItemInspector.CanInspect(context))
                {
                    return new PilotCallResult.Failure("Item inspection requires a game master or world moderator.");
                }
                bool inSystem = context.Pilot.Position is not null || context.Pilot.InStructure;
                if (
                    args.Length != (method == "MachoResolveObject" ? 1 : 2)
                    || args[0] is not object?[] bind
                    || bind is not [long location, long group]
                    || location != (inSystem ? context.Pilot.SystemId : context.Pilot.DockedLocationId)
                    || group != (inSystem ? SolarSystemGroupId : StationGroupId)
                    || keywords is { Count: > 0 }
                )
                {
                    return new PilotCallResult.Failure("Bind the item inspector at your current location.");
                }
            }
            if (
                service == "structure"
                && method is "MachoResolveObject" or "MachoBindObject"
                && (
                    args.Length != (method == "MachoResolveObject" ? 1 : 2)
                    || context.ControlledStructureId is not long controlled
                    || !Equals(args[0], controlled)
                    || keywords is { Count: > 0 }
                )
            )
            {
                return new PilotCallResult.Failure("Bind the structure you currently control.");
            }
            if (
                service is "planetMgr" or "planetOrbitalRegistryBroker"
                && method is "MachoResolveObject" or "MachoBindObject"
                && (
                    keywords is { Count: > 0 }
                    || args.Length != (method == "MachoResolveObject" ? 1 : 2)
                    || args[0] is not long planetaryId
                    || planetaryId is <= 0 or > int.MaxValue
                )
            )
            {
                return new PilotCallResult.Failure("Bind a valid planet or planetary orbital system.");
            }
            if (
                service == "agentMgr"
                && method is "MachoResolveObject" or "MachoBindObject"
                && (
                    keywords is { Count: > 0 }
                    || args.Length != (method == "MachoResolveObject" ? 1 : 2)
                    || args[0] is not long agentId
                    || !Eden.Gameplay.Agents.NpcCharacterIds.Contains(agentId)
                )
            )
            {
                return new PilotCallResult.Failure("Bind a known NPC agent by its character ID.");
            }
            if (
                service == "charMgr"
                && method is "MachoResolveObject" or "MachoBindObject"
                && (
                    keywords is { Count: > 0 }
                    || args.Length != (method == "MachoResolveObject" ? 1 : 2)
                    || args[0] is not object?[] { Length: 2 } globalBind
                    || !Equals(globalBind[0], context.Pilot.PilotId)
                    || !Equals(globalBind[1], GlobalInventoryHandler.ContainerId)
                )
            )
            {
                return PilotCallResult.Unsupported;
            }
            if (
                service == "corpRegistry"
                && method is "MachoResolveObject" or "MachoBindObject"
                && (
                    args.Length != (method == "MachoResolveObject" ? 1 : 2)
                    || !Equals(args[0], (long)context.Pilot.CorpId)
                    || keywords is { Count: > 0 }
                )
            )
            {
                return new PilotCallResult.Failure("Bind your current corporation registry.");
            }
            if (
                service == "allianceRegistry"
                && method is "MachoResolveObject" or "MachoBindObject"
                && (
                    keywords is { Count: > 0 }
                    || args.Length != (method == "MachoResolveObject" ? 1 : 2)
                    || alliances?.PilotAffiliation(context.Pilot.PilotId) is not int allianceId
                    // Build 3662168 eveMoniker.GetAllianceEx supplies (allianceID, isMaster).
                    || (
                        !Equals(args[0], (long)allianceId)
                        && (
                            args[0] is not object?[] allianceBind
                            || allianceBind is not [long requested, 1L or true]
                            || requested != allianceId
                        )
                    )
                )
            )
            {
                return new PilotCallResult.Failure("Bind your current alliance registry.");
            }
            if (
                service == "warRegistry"
                && method is "MachoResolveObject" or "MachoBindObject"
                && (
                    args.Length != (method == "MachoResolveObject" ? 1 : 2)
                    // Build 3662168 eveMoniker.GetWarEx supplies (ownerID, isMaster).
                    || args[0] is not object?[] { Length: 2 } warBind
                    || !Equals(warBind[0], (long)(context.Pilot.Identity.AllianceId ?? context.Pilot.CorpId))
                    || warBind[1] is not (1L or true)
                    || keywords is { Count: > 0 }
                )
            )
            {
                return new PilotCallResult.Failure("Bind your current war registry.");
            }
            if (
                service == "warStatisticMgr"
                && method is "MachoResolveObject" or "MachoBindObject"
                && (
                    keywords is { Count: > 0 }
                    || args.Length != (method == "MachoResolveObject" ? 1 : 2)
                    || args[0] is not long warId
                    || warId <= 0
                )
            )
            {
                return new PilotCallResult.Failure("Bind a war report by war ID.");
            }
            if (
                service == "officeManager"
                && method is "MachoResolveObject" or "MachoBindObject"
                && (
                    args.Length != (method == "MachoResolveObject" ? 1 : 2)
                    || args[0] is not long officeLocation
                    || officeLocation <= 0
                    || keywords is { Count: > 0 }
                    || !CanBindOfficeManager(context, officeLocation)
                )
            )
            {
                return new PilotCallResult.Failure(
                    "Bind the office service at your docked location or where your corporation has an office or impound."
                );
            }
            if (method == "MachoResolveObject")
            {
                return PilotLogin.NodeId;
            }
            if (method == "MachoBindObject" && args.Length == 2)
            {
                // Upwell monikers bind in the solar system, including while the real ship remains docked.
                bool systemLocation = context.Pilot.Position is not null || context.Pilot.InStructure;
                long bindLocation = systemLocation ? context.Pilot.SystemId : context.Pilot.DockedLocationId;
                long locationGroup = systemLocation ? SolarSystemGroupId : StationGroupId;
                if (
                    service == "insuranceSvc"
                    && (
                        context.Pilot.Position is not null
                        || args[0] is not object?[] insuranceBind
                        || insuranceBind is not [long insuranceStation, long insuranceLocation, (long)InsuranceRules.StationGroup]
                        || insuranceStation != context.Pilot.DockedLocationId
                        || insuranceLocation != insuranceStation
                    )
                )
                {
                    return PilotCallResult.Unsupported;
                }
                if (
                    service == "repairSvc"
                    && (
                        context.Pilot.Position is not null
                        || args[0] is not object?[] repairBind
                        || repairBind is not [long dockable, long repairLocation, long repairGroup]
                        || dockable != context.Pilot.DockedLocationId
                        // Build 3662168 RepairSvc.GetRemoteRepairMgr binds Upwell repair to the solar system.
                        || repairLocation != (context.Pilot.InStructure ? context.Pilot.SystemId : dockable)
                        || repairGroup != (context.Pilot.InStructure ? SolarSystemGroupId : RepairDefinitions.StationGroup)
                    )
                )
                {
                    return PilotCallResult.Unsupported;
                }
                if (
                    service is "corpStationMgr" or "reprocessingSvc"
                    && (context.Pilot.Position is not null || !Equals(args[0], context.Pilot.DockedLocationId))
                )
                {
                    return PilotCallResult.Unsupported;
                }
                if (
                    service is "invbroker" or "ship" or "jumpCloneSvc"
                    && (args[0] is not null || service == "jumpCloneSvc")
                    && (
                        args[0] is not object?[] bind
                        || bind is not [long location, long group]
                        || location != bindLocation
                        || group != locationGroup
                    )
                )
                {
                    return PilotCallResult.Unsupported;
                }
                if (
                    service is "beyonce" or "entity" or "posMgr"
                    && args[0] is long targetSystemId
                    && (context.Pilot.Position is not null || context.Pilot.InStructure)
                    && targetSystemId != context.Pilot.SystemId
                )
                {
                    return PilotCallResult.Unsupported;
                }
                PilotCallResult result = PilotCallResult.None;
                string boundService =
                    service == "charMgr" ? GlobalInventoryHandler.BoundService
                    : service == "i2" ? DeveloperItemInspector.BoundService
                    : service == "abyssal_content_manager" ? AbyssalContentInspectionHandler.BoundService
                    : service == "agentMgr" ? $"@agent:{args[0]}"
                    : service == "planetMgr" ? $"@planet:{args[0]}"
                    : service == "planetOrbitalRegistryBroker" ? $"@planetorbit:{args[0]}"
                    : service == "warStatisticMgr" ? $"{CorporationWarReportHandler.BoundPrefix}{args[0]}"
                    : service == "officeManager"
                    && args[0] is long officeStation
                    && (
                        context.Pilot.StationId != officeStation || !CorporationStorageHandler.IsLocalOfficeLocation(context, officeStation)
                    )
                        ? FormattableString.Invariant($"{CorporationStorageHandler.ManagerPrefix}{officeStation}")
                    : service;
                if (args[1] is object?[] { Length: >= 2 } first && first[1] is object?[] innerArgs)
                {
                    string innerMethod = BlueMarshal.Text(first[0]);
                    report($"Bound call {service}.{innerMethod}.");
                    result = CallSelected(
                        context,
                        boundService,
                        innerMethod,
                        innerArgs,
                        report,
                        first.ElementAtOrDefault(2) as Dictionary<string, object?>
                    );
                }
                else if (args[1] is long)
                {
                    // Direct object ID reference (e.g., CmdWarpToStuff(['item', 123L])),
                    // proceed to handlers with the original args array.
                    result = CallSelected(context, service, method, args, report, keywords);
                }
                else if (args[1] is not null)
                {
                    return PilotCallResult.Unsupported;
                }
                // A failed first call is an RPC failure, not a value to embed in
                // the successful (bound reference, result) tuple.
                // None means "no result yet, proceed to handlers"; only terminal
                // error results short-circuit here.
                if (result is PilotCallResult.Failure or PilotCallResult.NativeFailure or PilotCallResult.UnsupportedCall)
                {
                    return result;
                }
                var reference = context.Reference(
                    boundService,
                    // The corporation moniker is cached against corpid across docking and travel.
                    service
                        is "charMgr"
                            or "agentMgr"
                            or "planetMgr"
                            or "planetOrbitalRegistryBroker"
                            or "corpRegistry"
                            or "allianceRegistry"
                            or "warRegistry"
                            or "warStatisticMgr"
                        ? PilotBindingLifetime.Pilot
                        : PilotBindingLifetime.Location
                );
                return result switch
                {
                    PilotCallResult.Success success => new PilotCallResult.Success(new BoundPilotReply(reference, success.Reply)),
                    PilotCallResult.ClientCall client => new PilotCallResult.ClientCall(
                        new BoundPilotClientDialog(client.Dialog, reference)
                    ),
                    _ => result,
                };
            }
        }
        foreach (var handler in selectedHandlers)
        {
            PilotCallResult result = handler.Call(context, service, method, args, keywords);
            if (result is not PilotCallResult.UnsupportedCall)
            {
                return result;
            }
        }
        return UnhandledClientRoutes.Reject(service, method, args, report);
    }

    private bool CanBindOfficeManager(PilotCallContext context, long location)
    {
        long actor = context.Pilot.PilotId;
        if (
            CorporationStorageHandler.IsLocalOfficeLocation(context, location)
            || officeStorage?.Offices(actor).Any(office => office.StationId == location) == true
        )
        {
            return true;
        }
        var identity = context.Pilot.Identity;
        var roles = identity.CorporationAccess?.Roles ?? new(identity.CorporationRoles);
        return roles.Has(CorporationRole.Director)
            && officeStorage?.ImpoundedOffices(actor).Any(office => office.StationId == location) == true;
    }

    private static Dictionary<string, object?>? ServiceKeywords(Dictionary<string, object?>? keywords)
    {
        // Build 3662168 ServiceCallGPCS supplies machoVersion even for uncached
        // methods. It belongs to MachoNet, not the service's argument contract.
        // Apply this to embedded MachoBindObject calls as well as direct calls.
        return keywords is not null && keywords.ContainsKey("machoVersion")
            ? keywords.Where(pair => pair.Key != "machoVersion").ToDictionary()
            : keywords;
    }
}
