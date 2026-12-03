using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Market;

[Injectable]
internal sealed class HypernetAvailabilityHandler : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    ) =>
        (service, method) != ("raffleProxy", "AmIBanned") ? PilotCallResult.Unsupported
        : arguments is object?[] { Length: 0 } && keywords is null or { Count: 0 } ? (PilotCallResult)false
        : new PilotCallResult.Failure("Invalid HyperNet account request.");
}

[Injectable]
internal sealed class HypernetHandler(IHypernet store, HypernetMonitor monitor, WalletBalanceMonitor wallet) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "raffleProxy")
        {
            return PilotCallResult.Unsupported;
        }
        bool noKeywords = keywords is null or { Count: 0 };
        long pilot = context.Pilot.PilotId;
        monitor.Enter(context);
        try
        {
            return (method, args) switch
            {
                ("SubscribeToTickets", []) when noKeywords => monitor.Subscribe(true),
                ("UnSubscribeFromTickets", []) when noKeywords => monitor.Subscribe(false),
                ("SubscribeToRaffle", [var id]) when noKeywords => monitor.Subscribe(OfferId(id), true),
                ("UnsubscribeFromRaffle", [var id]) when noKeywords => monitor.Subscribe(OfferId(id), false),
                ("Grab", []) when noKeywords => Browse(pilot, new()),
                ("FilteredGrab", []) => Browse(pilot, Search(keywords)),
                ("GetRaffle", [var id]) when noKeywords => new HypernetOfferReply(
                    store.Find(pilot, OfferId(id)) ?? throw new HypernetRejected("RaffleNotFoundError")
                ),
                ("GetMyActiveTickets", []) when noKeywords => new BlueList<HypernetTicketReply>(
                    store.ActiveTickets(pilot).Select(ticket => new HypernetTicketReply(ticket)).ToArray()
                ),
                ("GetMyRaffleHistory", []) => new HypernetHistoryReply(store.History(pilot, Cursor(keywords))),
                ("GetCreatedParticipated", []) when noKeywords => new HypernetPilotStatisticsReply(store.PilotStatistics(pilot)),
                ("GetActiveHistoricPrices", [var type]) when noKeywords => new HypernetTypeStatisticsReply(
                    store.TypeStatistics(pilot, checked((int)BlueRead.PositiveInteger(type)))
                ),
                ("CreateRaffle", [var data]) when noKeywords => store.Create(pilot, Draft(data)).Offer.Id,
                ("BuyTicket", [var id, long number]) when noKeywords => Buy(context, OfferId(id), 1, checked((int)number)),
                ("BuyRandomTickets", [var id, long count]) when noKeywords => Buy(context, OfferId(id), checked((int)count), null),
                ("AwardItem", [var id]) when noKeywords => Claim(pilot, OfferId(id)),
                _ => PilotCallResult.Unsupported,
            };
        }
        catch (HypernetRejected error)
        {
            string nativeClass = method == "CreateRaffle" ? "CreateError" : error.Message;
            return new PilotCallResult.NativeFailure(new HypernetFailure(nativeClass, error.Message));
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure("Invalid HyperNet request.");
        }
    }

    private PilotCallResult Browse(long pilot, HypernetSearch search) =>
        new BlueList<HypernetOfferReply>(store.Browse(pilot, search).Select(offer => new HypernetOfferReply(offer, false)).ToArray());

    private PilotCallResult Buy(PilotCallContext context, string id, int count, int? ticket)
    {
        var result = store.Buy(context.Pilot.PilotId, id, count, ticket);
        wallet.Notify(context);
        return new HypernetOfferReply(result.Offer);
    }

    private PilotCallResult Claim(long pilot, string id)
    {
        store.Claim(pilot, id);
        return PilotCallResult.None;
    }

    private static string OfferId(object? value)
    {
        string id = BlueRead.Text(value);
        return Guid.TryParseExact(id, "N", out var parsed) ? parsed.ToString("N") : throw new HypernetRejected("RaffleNotFoundError");
    }

    private static HypernetDraft Draft(object? value)
    {
        if (value is not BlueNewObject { Name: BlueNewObject.HypernetCreationClass, State: Dictionary<string, object?> fields })
        {
            throw new InvalidDataException("Expected native RaffleCreationData.");
        }
        bool isPrivate = fields.GetValueOrDefault("restriction_id") switch
        {
            null => false,
            1L => true,
            _ => throw new InvalidDataException("Unknown offer restriction."),
        };
        return new(
            BlueRead.PositiveInteger(fields.GetValueOrDefault("owner_id")),
            BlueRead.PositiveInteger(fields.GetValueOrDefault("item_id")),
            checked((int)BlueRead.PositiveInteger(fields.GetValueOrDefault("type_id"))),
            checked((int)BlueRead.PositiveInteger(fields.GetValueOrDefault("location_id"))),
            BlueRead.PositiveInteger(fields.GetValueOrDefault("token_id")),
            checked((int)BlueRead.PositiveInteger(fields.GetValueOrDefault("token_location_id"))),
            checked((int)BlueRead.PositiveInteger(fields.GetValueOrDefault("ticket_count"))),
            BlueRead.PositiveInteger(fields.GetValueOrDefault("ticket_price")),
            isPrivate
        );
    }

    private static HypernetSearch Search(Dictionary<string, object?>? keywords)
    {
        var filters = keywords?.GetValueOrDefault("filters") is { } filter ? BlueRead.Fields(filter) : [];
        var constraints = keywords?.GetValueOrDefault("constraints") is { } limits ? BlueRead.Fields(limits) : [];
        int? Option(string name) => filters.TryGetValue(name, out var value) ? checked((int)BlueRead.PositiveInteger(value)) : null;
        long? Limit(string name) =>
            constraints.TryGetValue(name, out var value)
                ? value is long and >= 0 and var number
                    ? number
                    : throw new InvalidDataException("Invalid HyperNet constraint.")
                : null;
        var blueprint = (HypernetBlueprintFilter)(Option("blueprint_type") ?? 0);
        if (!Enum.IsDefined(blueprint) || keywords?.Keys.Any(key => key is not ("filters" or "constraints" or "size")) == true)
        {
            throw new InvalidDataException("Invalid HyperNet search.");
        }
        return new(
            Option("type_id"),
            Option("group_id"),
            Option("category_id"),
            Option("solar_system_id"),
            Option("meta_group_id"),
            blueprint,
            Limit("min_ticket_price"),
            Limit("max_ticket_price"),
            checked((int?)Limit("min_ticket_count")),
            checked((int?)Limit("max_ticket_count")),
            keywords?.GetValueOrDefault("size") is { } size ? checked((int)BlueRead.PositiveInteger(size)) : HypernetRules.BrowseLimit
        );
    }

    private static long? Cursor(Dictionary<string, object?>? keywords) =>
        keywords is null or { Count: 0 } ? null
        : keywords.Count == 1 ? BlueRead.PositiveInteger(keywords.GetValueOrDefault("running_id"))
        : throw new InvalidDataException("Invalid HyperNet history cursor.");
}
