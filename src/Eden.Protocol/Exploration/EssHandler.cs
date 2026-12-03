using System.Globalization;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable]
internal sealed class EssHandler(IEncounterSurveillance ess, EssMonitor monitor, TimeProvider clock) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            (service, method)
            is not (

                (
                    "essMgr",
                    "GetDataForClientSolarSystem"
                        or "GetMainBankTheftsForClientSolarSystem"
                        or "GetReserveBankTheftsForClientSolarSystem"
                        or "AttemptLinkToMainBank"
                        or "RequestMainBankUnlink"
                        or "RequestUnlockReserveBank"
                        or "AttemptLinkToReserveBank"
                        or "IsClientLinkedToReserveBank"
                        or "RequestReserveBankUnlink"
                )
                or
                ("dynamicResourceCacheMgr", "GetESSSystemDetails" or "GetESSReserveBankKeys")
            )
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("ESS operations take positional arguments.");
        }
        int current = context.Pilot.SystemId;
        try
        {
            return (method, args) switch
            {
                ("GetDataForClientSolarSystem", []) => ess.Bank(current) is { } bank ? monitor.Observe(bank) : PilotCallResult.None,
                ("GetMainBankTheftsForClientSolarSystem", []) => new BlueList<EssTheftReply>(
                    ess.Thefts(current).Select(theft => new EssTheftReply(theft)).ToArray()
                ),
                ("AttemptLinkToMainBank", []) => Link(context),
                ("RequestMainBankUnlink", []) => Unlink(context),
                ("GetReserveBankTheftsForClientSolarSystem", []) => new BlueList<EssTheftReply>(
                    ess.ReserveThefts(current).Select(theft => new EssTheftReply(theft)).ToArray()
                ),
                ("RequestUnlockReserveBank", [long type]) when type is > 0 and <= int.MaxValue => UnlockReserve(context, (int)type),
                ("AttemptLinkToReserveBank", []) => LinkReserve(context),
                ("IsClientLinkedToReserveBank", []) => ess.IsReserveLinked(EssMonitor.Current(context)),
                ("RequestReserveBankUnlink", []) => UnlinkReserve(context),
                ("GetESSSystemDetails", [long system]) when system is > 0 and <= int.MaxValue => Details((int)system),
                ("GetESSReserveBankKeys", [long system]) when system is > 0 and <= int.MaxValue => new BlueList<int>(
                    ess.ReserveKeys((int)system).Select(key => key.TypeId).ToArray()
                ),
                _ => new PilotCallResult.Failure("Invalid ESS arguments."),
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult Link(PilotCallContext context)
    {
        context.Flight.Checkpoint();
        var link = ess.Link(EssMonitor.Current(context));
        context.Notifications.Add(new EssMainBankLinked(link.Bank.SystemId));
        monitor.Publish(context, link);
        return PilotCallResult.None;
    }

    private PilotCallResult Unlink(PilotCallContext context)
    {
        if (ess.Unlink(EssMonitor.Current(context)) is { } link)
        {
            monitor.Publish(context, link);
        }
        return PilotCallResult.None;
    }

    private PilotCallResult Details(int systemId) =>
        ess.Bank(systemId) is { } bank
            ? new EssSystemDetails(bank, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
            : new PilotCallResult.Failure("This system has no active Encounter Surveillance System.");

    private PilotCallResult UnlockReserve(PilotCallContext context, int keyType)
    {
        context.Flight.Checkpoint();
        var unlocked = ess.UnlockReserve(EssMonitor.Current(context), keyType);
        InventoryChangesWire.NotifyItemChange(context, unlocked.Key);
        monitor.PublishBank(context, unlocked.Bank);
        monitor.AdvanceRegion(context);
        return PilotCallResult.None;
    }

    private PilotCallResult LinkReserve(PilotCallContext context)
    {
        context.Flight.Checkpoint();
        var bank = ess.LinkReserve(EssMonitor.Current(context));
        monitor.DeliverReserve(context);
        monitor.LinkReserve(context, bank);
        return PilotCallResult.None;
    }

    private PilotCallResult UnlinkReserve(PilotCallContext context)
    {
        var bank = ess.UnlinkReserve(EssMonitor.Current(context));
        monitor.DeliverReserve(context);
        if (bank is not null)
        {
            monitor.PublishBank(context, bank);
        }
        return PilotCallResult.None;
    }
}

[Injectable(InjectionType.Scoped)]
internal sealed class EssMonitor(IEncounterSurveillance ess, IDynamicBounties dynamicBounties, TimeProvider clock)
{
    private EssBank? _observed;
    private long _nextAt;
    private long _regionUnlockCursor = ess.ReserveUnlockHead;
    private bool _mainLinked;
    private bool _reserveLinked;
    internal bool HasLink => _mainLinked || _reserveLinked;

    internal EssBankReply Observe(EssBank bank)
    {
        _observed = bank;
        return Reply(bank);
    }

    internal void Advance(PilotCallContext context)
    {
        if (!ess.Enabled || !context.Selected)
        {
            return;
        }
        if (_mainLinked && ess.Advance(Current(context)) is { } result)
        {
            Publish(context, result);
        }
        if (_reserveLinked)
        {
            DeliverReserve(context);
        }
        AdvanceRegion(context);
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        if (_observed?.SystemId == context.Pilot.SystemId && now >= _nextAt)
        {
            _nextAt = now + TimeSpan.TicksPerSecond;
            if (ess.Bank(context.Pilot.SystemId) is { } next && next != _observed)
            {
                context.Notifications.Add(new EssSystemChanged(Observe(next)));
            }
        }
    }

    internal void Leave(PilotCallContext context)
    {
        if (context.Selected && _mainLinked)
        {
            ess.Unlink(Current(context));
        }
        if (context.Selected && _reserveLinked)
        {
            ess.UnlinkReserve(Current(context), disconnect: true);
        }
        _mainLinked = false;
        _reserveLinked = false;
        _regionUnlockCursor = ess.ReserveUnlockHead;
        _observed = null;
    }

    internal void Publish(PilotCallContext context, EssLinkResult result)
    {
        _mainLinked = result.Bank.Link?.SessionId == context.SessionId;
        if (result.Unlinked is EssUnlinkReason reason)
        {
            context.Notifications.Add(new EssMainBankDisconnected(result.Bank.SystemId, result.Link, reason));
        }
        else if (result.Theft is not null)
        {
            foreach (var item in result.Items ?? [])
            {
                InventoryChangesWire.NotifyItemChange(context, item);
            }
            context.Notifications.Add(new EssMainBankHackSuccess(result.Bank.SystemId, result.Link));
        }
        PublishBank(context, result.Bank);
    }

    internal void PublishBank(PilotCallContext context, EssBank state)
    {
        var bank = state.SystemId == context.Pilot.SystemId ? Observe(state) : Reply(state);
        context.Notifications.Add(new EssSystemChanged(bank));
    }

    internal void LinkReserve(PilotCallContext context, EssBank bank)
    {
        _reserveLinked = true;
        context.Notifications.Add(new EssReserveBankLinked(bank.SystemId));
        PublishBank(context, bank);
    }

    internal void DeliverReserve(PilotCallContext context)
    {
        foreach (var notice in ess.AdvanceReserveLink(Current(context)))
        {
            foreach (var item in notice.Items)
            {
                InventoryChangesWire.NotifyItemChange(context, item);
            }
            if (notice.CargoFull)
            {
                context.Notifications.Add(new EssReserveCargoFull());
            }
            if (notice.Unlinked is EssUnlinkReason reason)
            {
                _reserveLinked = false;
                context.Notifications.Add(new EssReserveBankDisconnected(notice.SystemId, context.Pilot.PilotId, reason));
            }
        }
    }

    internal void AdvanceRegion(PilotCallContext context)
    {
        long available = ess.ReserveUnlockHead;
        if (_regionUnlockCursor == available)
        {
            return;
        }
        foreach (
            var update in ess.ReserveUnlocks(context.Pilot.RegionId, _regionUnlockCursor).Where(update => update.Sequence <= available)
        )
        {
            context.Notifications.Add(new EssReserveBankUnlocked(update.RegionId));
        }
        _regionUnlockCursor = available;
    }

    internal static EssPilot Current(PilotCallContext context) =>
        new(
            context.Pilot.PilotId,
            context.Pilot.ShipId,
            context.SessionId,
            context.Pilot.SystemId,
            context.Pilot.ShipTypeId,
            context.Pilot.Position,
            context.Flight.CanTarget,
            context.Pilot.Flight.ShipRadius
        );

    private EssBankReply Reply(EssBank bank) => new(bank, dynamicBounties.Read(bank.SystemId));
}

internal sealed record EssBankReply(EssBank Bank, DynamicBountyOutput Output) : BlueModel
{
    private const long IdleDeadline = 116444736000000000;

    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["essID"] = Bank.BankId,
            ["beaconID"] = Bank.BeaconId,
            ["typeID"] = EssRules.BankType,
            ["solarSystemID"] = Bank.SystemId,
            ["currentOutput"] = (double)Output.Multiplier,
            ["mainValue"] = EssWire.Isk(Bank.MainCents),
            ["reserveValue"] = EssWire.Isk(Bank.Reserve?.Cents ?? 0),
            ["nextScheduledAutopayment"] = Bank.AutopayAt ?? IdleDeadline,
            ["lastAutopayment"] = (Bank.AutopayAt ?? IdleDeadline) - EssRules.AutopaymentInterval,
            ["mainBankLink"] = Bank.Link is { } link
                ? new Dictionary<string, object?>
                {
                    ["linkID"] = EssWire.Link(link.Id),
                    ["characterID"] = link.PilotId,
                    ["startedAt"] = link.StartedAt,
                    ["completesAt"] = link.EndsAt,
                }
                : null,
            ["reserveBankLastPulseInitiated"] = Bank.Reserve?.Window?.LastPulseAt,
            ["reserveBankPulsesRemaining"] = Bank.Reserve?.Window?.Remaining ?? 0,
            ["reserveBankPulsesTotal"] = Bank.Reserve?.Window?.Total ?? 0,
            ["reserveBankActiveLinks"] = Bank.Reserve?.LinkCount ?? 0,
        };
}

internal sealed record EssSystemDetails(EssBank Bank, long Now) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["autopaymentWindowState"] =
                Bank.AutopayAt is not long deadline || deadline - Now > EssRules.AutopaymentInterval * 2 / 3 ? 0
                : deadline - Now > EssRules.AutopaymentInterval / 3 ? 1
                : 2,
            ["activeLinks"] = (Bank.Link is null ? 0 : 1) + (Bank.Reserve?.LinkCount ?? 0),
            ["totalPulses"] = Bank.Reserve?.Window?.Total ?? 0,
            ["reserveTimeWindowState"] = EssReserveRules.Stage(Bank.Reserve?.Window),
            ["reserveTimeChosen"] = Bank.Reserve?.Window is { Remaining: > 0 } window ? window.Total * EssReserveRules.PulseSeconds : 0,
        };
}

internal sealed record EssAgencyBanks(IReadOnlyList<EssBank> Banks, IReadOnlyDictionary<int, double> Outputs) : BlueModel
{
    public override object ToBlue() =>
        Banks.ToDictionary(
            bank => (long)bank.SystemId,
            bank =>
                (object?)
                    new Dictionary<string, object?>
                    {
                        ["currentOutput"] = Outputs.GetValueOrDefault(bank.SystemId, 1),
                        ["mainValue"] = EssWire.Isk(bank.MainCents),
                        ["reserveValue"] = EssWire.Isk(bank.Reserve?.Cents ?? 0),
                        ["vaultOpen"] = bank.Reserve?.Window is { Remaining: > 0 },
                    }
        );
}

internal sealed record EssTheftReply(EssTheft Theft) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["characterID"] = Theft.PilotId,
            ["amount"] = EssWire.Isk(Theft.Cents),
            ["lastTheft"] = Theft.Time,
            ["linkID"] = EssWire.Link(Theft.LinkId),
        };
}

internal sealed record EssSystemChanged(EssBankReply Data) : PilotNotification("OnSystemESSDataChanged")
{
    public override object?[] Arguments => [Data.Bank.SystemId, Data];
}

internal sealed record EssMainBankLinked(int SystemId) : PilotNotification("OnESSMainBankLinkNotification")
{
    public override object?[] Arguments => [SystemId];
}

internal sealed record EssMainBankDisconnected(int SystemId, EssLink Link, EssUnlinkReason Reason)
    : PilotNotification("OnMainBankPlayerLinkDisconnected")
{
    public override object?[] Arguments => [EssWire.LinkData(SystemId, Link, Reason)];
}

internal sealed record EssMainBankHackSuccess(int SystemId, EssLink Link) : PilotNotification("OnMainBankPlayerHackSuccess")
{
    public override object?[] Arguments => [EssWire.LinkData(SystemId, Link)];
}

internal sealed record EssReserveBankLinked(int SystemId) : PilotNotification("OnESSReserveBankLinkNotification")
{
    public override object?[] Arguments => [SystemId];
}

internal sealed record EssReserveBankDisconnected(int SystemId, long PilotId, EssUnlinkReason Reason)
    : PilotNotification("OnReserveBankPlayerLinkDisconnected")
{
    public override object?[] Arguments =>
        [
            new Dictionary<string, object?>
            {
                ["solarSystemID"] = SystemId,
                ["characterID"] = PilotId,
                ["reason"] = (int)Reason,
            },
        ];
}

internal sealed record EssReserveBankUnlocked(int RegionId) : PilotNotification("OnReserveBankUnlock")
{
    public override object?[] Arguments => [new Dictionary<string, object?> { ["regionID"] = RegionId }];
}

internal sealed record EssReserveCargoFull() : PilotNotification("OnEssReserveBankInventoryFull")
{
    public override object?[] Arguments => [];
}

internal static class EssWire
{
    internal static string Link(long id) => id.ToString(CultureInfo.InvariantCulture);

    internal static double Isk(long cents) => (double)cents / MarketDefinitions.CentsPerIsk;

    internal static Dictionary<string, object?> LinkData(int system, EssLink link, EssUnlinkReason? reason = null)
    {
        Dictionary<string, object?> fields = new()
        {
            ["solarSystemID"] = system,
            ["characterID"] = link.PilotId,
            ["linkID"] = Link(link.Id),
        };
        if (reason is EssUnlinkReason error)
        {
            fields["reason"] = (int)error;
        }
        return fields;
    }
}
