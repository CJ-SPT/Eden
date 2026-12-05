using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Ammunition;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable(InjectionType.Scoped)]
internal sealed partial class ProbeScanningHandler(IPilotProbeScanning scanning, TimeProvider clock)
    : ISelectedPilotCallHandler,
        IModuleEffectSource
{
    private readonly Dictionary<long, DogmaActiveEffect> _launches = [];
    private long _pilot;
    private long _ship;
    private int _system;
    private bool _inSpace;
    private ProbeScan? _scan;
    private bool _analysisAnnounced;
    private IReadOnlyList<ScanProbe> _probes = [];
    private long _nextMoonProbe;
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public DogmaActiveEffect? ActiveEffect(DockedPilot pilot, long module) =>
        _launches.GetValueOrDefault(module) is { } effect && effect.ShipId == pilot.ShipId ? effect : null;

    public void CancelModule(PilotCallContext context, long module)
    {
        if (_launches.Remove(module, out var effect))
        {
            context.Notifications.Add(new ShipEffectChanged(effect, Now, false, false, Now));
        }
    }

    internal PilotCallResult? CallModule(PilotCallContext context, string method, object?[] args)
    {
        if (args[0] is not long module)
        {
            return null;
        }
        if (scanning.IsSurveyLauncher(context.Pilot.PilotId, module))
        {
            if (method == "Deactivate")
            {
                return PilotCallResult.None;
            }
            if (args is not [_, _, null or long, long surveyRepeats] || surveyRepeats < 0)
            {
                return new PilotCallResult.Failure("Invalid survey probe launch arguments.");
            }
            try
            {
                context.Flight.Checkpoint();
                if (!context.Flight.CanUseSelfModules || !context.Flight.CanTarget)
                {
                    throw new InvalidDataException("Wait until your ship is ready to launch a survey probe.");
                }
                Advance(context);
                const int maximumSurveyProbes = 16;
                if (context.Flight.MoonSurveyCount >= maximumSurveyProbes)
                {
                    throw new InvalidDataException("Wait for an outstanding moon survey to complete.");
                }
                var survey = scanning.LaunchSurvey(context.Pilot.PilotId, module, context.Flight.Heading, Now);
                const long firstSurveyProbeId = 8_700_000_000_000;
                survey = survey with { Id = checked(firstSurveyProbeId + ++_nextMoonProbe) };
                MagazineWire.NotifyQuantity(context, survey.Magazine, survey.Magazine.Quantity, Now);
                // Build 3662168 resolves the pending destination in OnBallAdded, after the tracker learns the ID.
                context.NotificationsBeforeFlight.Add(new NewMoonProbe(survey, Now));
                context.Flight.AddMoonSurveyProbe(survey);
                return PilotCallResult.None;
            }
            catch (Exception error) when (error is InvalidDataException or OverflowException)
            {
                return new PilotCallResult.Failure(error.Message);
            }
        }
        if (!scanning.IsLauncher(context.Pilot.PilotId, module))
        {
            return null;
        }
        if (method == "Deactivate")
        {
            return PilotCallResult.None;
        }
        return args is [_, _, null or long, long repeats] && repeats >= 0
            ? Call(context, "dogmaIM", "LaunchProbes", [module, (long)ProbeScanRules.MaximumProbes])
            : new PilotCallResult.Failure("Invalid probe launch arguments.");
    }

    internal void Enter(PilotCallContext context)
    {
        var pilot = context.Pilot;
        bool inSpace = pilot.Position is not null;
        if (_pilot == pilot.PilotId && _ship == pilot.ShipId && _system == pilot.SystemId && _inSpace == inSpace)
        {
            return;
        }
        bool sameLocation = _pilot == pilot.PilotId && _system == pilot.SystemId && _inSpace == inSpace;
        _pilot = pilot.PilotId;
        _ship = pilot.ShipId;
        _system = pilot.SystemId;
        _inSpace = inSpace;
        _analysisAnnounced = false;
        _scan = null;
        if (!inSpace)
        {
            // Docking clears the client's probe tracker and cancels the pending scan.
            _probes = [];
            return;
        }
        if (sameLocation)
        {
            // A same-system hull change cancels the scan. The client can request a probe reconnect explicitly.
            return;
        }
        scanning.SettleDue(_pilot, _system, Now);
        _probes = scanning.List(_pilot, _system, Now);
        _scan = scanning.Pending(_pilot);
        PublishProbes(context);
        if (_scan is not { } pending || pending.SystemId != _system || pending.ShipId != pilot.ShipId)
        {
            _scan = null;
        }
    }

    internal void Advance(PilotCallContext context)
    {
        if (!context.Selected)
        {
            return;
        }
        Enter(context);
        foreach (var survey in context.Flight.TakeCompletedMoonSurveys(Now))
        {
            if (survey.TargetId is long target)
            {
                context.NotificationsBeforeFlight.Add(
                    survey.Composition.Count == 0 ? new MoonSurveyNoMaterials(target) : new MoonSurveyCompleted(target, survey.Composition)
                );
            }
            context.NotificationsBeforeFlight.Add(new MoonProbeRemoved(survey.Id));
        }
        foreach (var (module, effect) in _launches.ToArray())
        {
            if (
                effect.ShipId != context.Pilot.ShipId
                || !context.Flight.CanUseSelfModules
                || effect.StartTime + (effect.DurationMilliseconds ?? 0) * TimeSpan.TicksPerMillisecond <= Now
            )
            {
                CancelModule(context, module);
            }
        }
        if (_scan is { } scan && scan.StartedAt <= Now && !_analysisAnnounced)
        {
            context.Notifications.Add(new SystemScanStarted(scan));
            _analysisAnnounced = true;
        }
        if (_scan is { } due && due.ReadyAt <= Now)
        {
            var results = due.Probes.Count == 0 ? ProbeScanCompletion.Empty : scanning.Complete(_pilot, due, Now);
            if (due.SystemId == _system && due.ShipId == context.Pilot.ShipId)
            {
                context.RecordCombatProbeContacts(due.SystemId, results.Contacts);
                context.Notifications.Add(new SystemScanStopped(due, results));
            }
            _scan = null;
        }
        long now = Now;
        var expired = _probes.Where(probe => probe.ExpiresAt <= now).Select(probe => probe.Id).ToArray();
        var returned = _probes
            .Where(probe => probe.ExpiresAt > now && probe.Transit is { ReturnShipId: not null } transit && transit.ArrivesAt <= now)
            .Select(probe => probe.Id)
            .ToArray();
        if (expired.Length > 0 || returned.Length > 0)
        {
            scanning.SettleDue(_pilot, _system, now);
            Remove(context, expired);
            if (returned.Length > 0)
            {
                var deployed = scanning.List(_pilot, _system, now);
                var stranded = deployed.Where(probe => returned.Contains(probe.Id)).ToArray();
                Remove(context, returned.Except(stranded.Select(probe => probe.Id)).ToArray());
                _probes = deployed;
                if (stranded.Length > 0)
                {
                    context.Notifications.Add(new ScanProbesIdle(stranded));
                    foreach (var probe in stranded.Where(probe => probe.Inactive))
                    {
                        context.Notifications.Add(new ScanProbeStateChanged(probe.Id, Active: false));
                    }
                }
            }
        }
    }

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) is ("@systemScan", "QAOverrideProbeExpiry" or "QAScanSites"))
        {
            return CallQualityAssurance(context, method, args, keywords);
        }
        bool launch = service == "dogmaIM" && method == "LaunchProbes";
        if (
            !launch
            && (
                service != "@systemScan"
                || method is not ("RequestScans" or "SetActivityState" or "RecoverProbes" or "DestroyProbe" or "ReconnectToLostProbes")
            )
        )
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Unexpected probe command arguments.");
            }
            context.Flight.Checkpoint();
            if (!context.Flight.CanUseSelfModules || launch && !context.Flight.CanTarget)
            {
                throw new InvalidDataException("Wait until your ship is ready to operate probes in space.");
            }
            bool alreadyEntered = _inSpace && _pilot == context.Pilot.PilotId && _system == context.Pilot.SystemId;
            Advance(context);
            if (launch && args is [long module, long count] && count is > 0 and <= ProbeScanRules.MaximumProbes)
            {
                var result = scanning.Launch(_pilot, module, (int)count, Now);
                MagazineWire.NotifyQuantity(context, result.Magazine, result.Magazine.Quantity, Now);
                DogmaActiveEffect effect = new(
                    module,
                    _pilot,
                    context.Pilot.ShipId,
                    context.Pilot.ShipId,
                    DogmaEffect.UseMissiles,
                    Now,
                    (result.Magazine.ReadyAt - Now) / (double)TimeSpan.TicksPerMillisecond,
                    0
                );
                _launches[module] = effect;
                context.Notifications.Add(new ShipEffectChanged(effect, Now, true, true));
                foreach (var probe in result.Probes)
                {
                    context.Notifications.Add(new NewScanProbe(probe));
                }
                _probes = _probes.Concat(result.Probes).ToArray();
                return PilotCallResult.None;
            }
            if (
                method == "RequestScans"
                && args is [Dictionary<long, object?> probes]
                && probes.Count is > 0 and <= ProbeScanRules.MaximumProbes
            )
            {
                if (_scan is { Probes.Count: 0 })
                {
                    throw new InvalidDataException("Wait for the current probe scan to finish.");
                }
                _scan = scanning.Begin(_pilot, probes.Select(p => ProbeScanningWire.Placement(p.Key, p.Value)).ToArray(), Now);
                _probes = _probes.ExceptBy(_scan.Probes.Select(p => p.Id), p => p.Id).Concat(_scan.Probes).ToArray();
                _analysisAnnounced = _scan.StartedAt <= Now;
                if (_analysisAnnounced)
                {
                    context.Notifications.Add(new SystemScanStarted(_scan));
                }
                else
                {
                    foreach (var probe in _scan.Probes.Where(probe => probe.Transit is not null))
                    {
                        PublishWarp(context, probe);
                    }
                }
                return PilotCallResult.None;
            }
            if (method == "RequestScans" && args is [null])
            {
                if (_scan is not null)
                {
                    throw new InvalidDataException("Wait for the current probe scan to finish.");
                }
                // When there are no idle probes, build 3662168 asks the ship's own scanner to analyze.
                // EVE.js 261130.2 uses eight seconds without a launcher-derived duration.
                const long onboardScanMilliseconds = 8_000;
                long now = Now;
                _scan = new(context.Pilot.ShipId, _system, now, now + onboardScanMilliseconds * TimeSpan.TicksPerMillisecond, [], []);
                _analysisAnnounced = true;
                context.Notifications.Add(new SystemScanStarted(_scan));
                return PilotCallResult.None;
            }
            if (
                method == "SetActivityState"
                && args is [List<object?> selected, bool active]
                && selected.Count is > 0 and <= ProbeScanRules.MaximumProbes
            )
            {
                var changed = scanning.SetActivity(_pilot, BlueRead.PositiveIds(selected, "probe IDs"), active, Now);
                if (changed.Count > 0)
                {
                    _probes = _probes.ExceptBy(changed.Select(probe => probe.Id), probe => probe.Id).Concat(changed).ToArray();
                    foreach (var probe in changed)
                    {
                        context.Notifications.Add(new ScanProbeStateChanged(probe.Id, !probe.Inactive));
                    }
                }
                return PilotCallResult.None;
            }
            if (method == "RecoverProbes" && args is [List<object?> ids] && ids.All(i => i is long))
            {
                var result = scanning.Recover(_pilot, ids.Cast<long>().ToArray(), Now);
                foreach (var change in result.Items)
                {
                    InventoryChangesWire.NotifyItemChange(context, change);
                }
                Remove(context, result.Removed);
                if (result.Returning.Count > 0)
                {
                    _probes = _probes
                        .ExceptBy(result.Returning.Select(probe => probe.Id), probe => probe.Id)
                        .Concat(result.Returning)
                        .ToArray();
                    foreach (var probe in result.Returning)
                    {
                        PublishWarp(context, probe);
                    }
                }
                return new RecoveredProbeIds(ids.Cast<long>().ToArray());
            }
            if (method == "DestroyProbe" && args is [long id])
            {
                scanning.Destroy(_pilot, id, Now);
                Remove(context, [id]);
                return PilotCallResult.None;
            }
            if (method == "ReconnectToLostProbes" && args.Length == 0)
            {
                if (alreadyEntered)
                {
                    _probes = scanning.List(_pilot, _system, Now);
                    PublishProbes(context);
                    if (_scan is { } current && _analysisAnnounced)
                    {
                        context.Notifications.Add(new SystemScanStarted(current));
                    }
                }
                return PilotCallResult.None;
            }
            return new PilotCallResult.Failure("Invalid probe command arguments.");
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

    private void PublishProbes(PilotCallContext context)
    {
        foreach (var probe in _probes)
        {
            context.Notifications.Add(new NewScanProbe(probe));
            // Build 3662168's probeTracker.AddProbe always sets a newly announced probe to idle.
            if (probe.Transit is not null)
            {
                PublishWarp(context, probe);
            }
            else if (probe.Inactive)
            {
                context.Notifications.Add(new ScanProbeStateChanged(probe.Id, Active: false));
            }
        }
    }

    private static void PublishWarp(PilotCallContext context, ScanProbe probe)
    {
        context.Notifications.Add(new ScanProbeWarping(probe.Id, probe.Transit!.ReturnShipId is not null));
        context.Notifications.Add(new ScanProbeWarpStarted(probe.Id, probe.Transit!));
    }

    private void Remove(PilotCallContext context, IReadOnlyList<long> ids)
    {
        foreach (long id in ids)
        {
            context.Notifications.Add(new RemoveScanProbe(id));
        }
        _probes = _probes.Where(p => !ids.Contains(p.Id)).ToArray();
    }
}

internal sealed record NewMoonProbe(MoonSurveyLaunch Survey, long Now) : PilotNotification("OnNewMoonProbe")
{
    public override object?[] Arguments =>
        [
            new BlueInstance(
                "utillib.KeyVal",
                new Dictionary<string, object?>
                {
                    ["probeID"] = Survey.Id,
                    ["typeID"] = (long)Survey.TypeId,
                    ["pos"] = new List<object?> { Survey.Position.X, Survey.Position.Y, Survey.Position.Z },
                    ["expiry"] = Survey.ReadyAt,
                    ["delay"] = (Survey.ReadyAt - Now) / TimeSpan.TicksPerMillisecond,
                    ["maxScanRange"] = Survey.MaximumRange,
                }
            ),
        ];
}

internal sealed record MoonSurveyCompleted(long Moon, IReadOnlyList<Eden.Gameplay.Structures.MoonOreShare> Composition)
    : PilotNotification("OnMoonScanComplete")
{
    public override object?[] Arguments =>
        [Moon, new BlueMap<long, double>(Composition.ToDictionary(share => (long)share.TypeId, share => share.Percentage / 100d))];
}

internal sealed record MoonSurveyNoMaterials(long Target) : PilotNotification("OnScanNoMaterials")
{
    public override object?[] Arguments => [Target];
}

internal sealed record MoonProbeRemoved(long Id) : PilotNotification("OnRemoveMoonProbe")
{
    public override object?[] Arguments => [Id];
}
