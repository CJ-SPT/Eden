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
                        or "AttemptLinkToMainBank"
                        or "RequestMainBankUnlink"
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
}

[Injectable(InjectionType.Scoped)]
internal sealed class EssMonitor(IEncounterSurveillance ess, IDynamicBounties dynamicBounties, TimeProvider clock)
{
    private EssBank? _observed;
    private long _nextAt;
    internal bool HasLink { get; private set; }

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
        if (HasLink && ess.Advance(Current(context)) is { } result)
        {
            Publish(context, result);
        }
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
        if (context.Selected && HasLink)
        {
            ess.Unlink(Current(context));
        }
        HasLink = false;
        _observed = null;
    }

    internal void Publish(PilotCallContext context, EssLinkResult result)
    {
        HasLink = result.Bank.Link?.SessionId == context.SessionId;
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
        var bank = result.Bank.SystemId == context.Pilot.SystemId ? Observe(result.Bank) : Reply(result.Bank);
        context.Notifications.Add(new EssSystemChanged(bank));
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
            ["reserveValue"] = 0d,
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
            ["reserveBankLastPulseInitiated"] = null,
            ["reserveBankPulsesRemaining"] = 0,
            ["reserveBankPulsesTotal"] = 0,
            ["reserveBankActiveLinks"] = 0,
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
            ["activeLinks"] = Bank.Link is null ? 0 : 1,
            ["totalPulses"] = 0,
            ["reserveTimeWindowState"] = 0,
            ["reserveTimeChosen"] = 0,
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
                        ["reserveValue"] = 0d,
                        ["vaultOpen"] = false,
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
