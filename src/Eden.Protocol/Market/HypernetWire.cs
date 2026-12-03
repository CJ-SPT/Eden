using Eden.Gameplay.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Market;

internal sealed record HypernetTicketReply(HypernetTicket Ticket) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["running_id"] = Ticket.RunningId,
                ["raffle_id"] = Ticket.OfferId,
                ["owner_id"] = Ticket.OwnerId,
                ["number"] = Ticket.Number,
            }
        );
}

internal sealed record HypernetOfferReply(HypernetOffer? Offer, bool IncludeTickets = true) : BlueModel
{
    public override object? ToBlue() =>
        Offer is { } offer
            ? new BlueInstance(
                "utillib.KeyVal",
                new Dictionary<string, object?>
                {
                    ["running_id"] = offer.RunningId,
                    ["raffle_id"] = offer.Id,
                    ["owner_id"] = offer.Draft.OwnerId,
                    ["location_id"] = offer.Draft.StationId,
                    ["solar_system_id"] = offer.SystemId,
                    ["item_id"] = offer.Draft.ItemId,
                    ["type_id"] = offer.Draft.TypeId,
                    ["ticket_count"] = offer.Draft.TicketCount,
                    ["ticket_price"] = offer.Draft.TicketPriceIsk,
                    ["restriction_id"] = offer.Draft.Private ? 1 : null,
                    ["creation_time"] = offer.CreatedAt,
                    ["expiration_time"] = offer.ExpiresAt,
                    ["sold_ticket_count"] = offer.Tickets.Count,
                    ["sold_tickets"] = IncludeTickets
                        ? new BlueList<HypernetTicketReply>(offer.Tickets.Select(ticket => new HypernetTicketReply(ticket)).ToArray())
                        : null,
                    ["winning_ticket"] = offer.Winner is { } winner ? new HypernetTicketReply(winner) : null,
                    ["raffle_status"] = (int)offer.Status,
                    ["end_date"] = offer.EndedAt,
                    ["meta_data"] = new Dictionary<string, object?> { ["is_copy"] = offer.BlueprintCopy },
                }
            )
            : null;
}

internal sealed record HypernetHistoryReply(HypernetPage Page) : BlueModel
{
    public override object ToBlue() =>
        new object?[]
        {
            new BlueList<HypernetOfferReply>(Page.Offers.Select(offer => new HypernetOfferReply(offer)).ToArray()),
            Page.PageSize,
        };
}

internal sealed record HypernetPilotStatisticsReply(HypernetPilotStatistics Statistics) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["raffles_participated"] = Statistics.Participated,
            ["raffles_won"] = Statistics.Won,
            ["created_running"] = Statistics.Active,
            ["finished_delivered"] = Statistics.Delivered,
            ["finished_undelivered"] = Statistics.Unclaimed,
            ["finished_expired"] = Statistics.Expired,
        };
}

internal sealed record HypernetTypeStatisticsReply(HypernetTypeStatistics Statistics) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["active_count"] = Statistics.Active.Count,
            ["active_min"] = Statistics.Active.Minimum,
            ["active_max"] = Statistics.Active.Maximum,
            ["active_average"] = Statistics.Active.Average,
            ["historic_count"] = Statistics.Historic.Count,
            ["historic_min"] = Statistics.Historic.Minimum,
            ["historic_max"] = Statistics.Historic.Maximum,
            ["historic_average"] = Statistics.Historic.Average,
        };
}

internal sealed record HypernetFailure(string ClassName, string Reason) : BlueModel
{
    public override object ToBlue() =>
        new BlueConstructor($"raffles.{ClassName}", [Reason], new Dictionary<string, object?> { ["msg"] = Reason });
}

internal sealed record HypernetCreated(HypernetOffer Offer) : PilotNotification("OnRaffleCreatedServer")
{
    public override object?[] Arguments => [Offer.Id, new HypernetOfferReply(Offer)];
}

internal sealed record HypernetTicketsChanged(HypernetOffer Offer) : PilotNotification("OnTicketsUpdatedServer")
{
    public override object?[] Arguments => [new Dictionary<string, object?> { [Offer.Id] = Offer.Tickets.Count }];
}

internal sealed record HypernetOfferChanged(HypernetOffer Offer) : PilotNotification("OnRaffleUpdatedServer")
{
    public override object?[] Arguments => [Offer.Id, new HypernetOfferReply(Offer)];
}

internal sealed record HypernetFinished(HypernetOffer Offer) : PilotNotification("OnRaffleFinishedServer")
{
    public override object?[] Arguments => [Offer.Id, Offer.Winner is { } winner ? new HypernetTicketReply(winner) : null];
}
