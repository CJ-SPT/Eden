using Eden.Gameplay.Combat;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Combat;

[Injectable]
internal sealed class PlayerBountyHandler(IPlayerBounties bounties, TimeProvider clock) : ISelectedPilotCallHandler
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
            service != "bountyProxy"
            || method
                is not (
                    "AddToBounty"
                    or "GetMyBounties"
                    or "GetTopPilotBounties"
                    or "GetTopCorpBounties"
                    or "GetTopAllianceBounties"
                    or "GetTopPilotBountyHunters"
                    or "GetTopCorporationBountyHunters"
                    or "GetTopAllianceBountyHunters"
                    or "SearchCharBounties"
                    or "SearchCorpBounties"
                    or "SearchAllianceBounties"
                    or "GMClearBountyCache"
                    or "GMReimburseBounties"
                )
        )
        {
            return PilotCallResult.Unsupported;
        }
        if ((method is "GMClearBountyCache" or "GMReimburseBounties") && (context.Roles & (long)PilotRole.GameMasterLow) == 0)
        {
            return PilotCallResult.Unsupported;
        }
        if (!bounties.Enabled)
        {
            return new PilotCallResult.Failure("Historical player bounties are disabled.");
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Player bounty calls take positional arguments.");
        }

        long pilot = context.Pilot.PilotId;
        try
        {
            return (method, args) switch
            {
                ("AddToBounty", [var id, var amount]) => new PlayerBountyPoolReply(
                    bounties.Place(pilot, BlueRead.PositiveInteger(id), Price(amount))
                ),
                ("GetMyBounties", []) => new BlueList<PlayerBountyPlacementReply>(
                    bounties.Placed(pilot).Select(row => new PlayerBountyPlacementReply(row)).ToArray()
                ),
                ("GetTopPilotBounties", [var page]) => Top(PlayerBountyOwnerKind.Character, Page(page)),
                ("GetTopCorpBounties", [var page]) => Top(PlayerBountyOwnerKind.Corporation, Page(page)),
                ("GetTopAllianceBounties", [var page]) => Top(PlayerBountyOwnerKind.Alliance, Page(page)),
                ("GetTopPilotBountyHunters", [var page]) => Hunters(PlayerBountyOwnerKind.Character, Page(page)),
                ("GetTopCorporationBountyHunters", [var page]) => Hunters(PlayerBountyOwnerKind.Corporation, Page(page)),
                ("GetTopAllianceBountyHunters", [var page]) => Hunters(PlayerBountyOwnerKind.Alliance, Page(page)),
                ("SearchCharBounties", [var id]) => Search(PlayerBountyOwnerKind.Character, BlueRead.PositiveInteger(id)),
                ("SearchCorpBounties", [var id]) => Search(PlayerBountyOwnerKind.Corporation, BlueRead.PositiveInteger(id)),
                ("SearchAllianceBounties", [var id]) => Search(PlayerBountyOwnerKind.Alliance, BlueRead.PositiveInteger(id)),
                ("GMClearBountyCache", []) => ClearPoolCache(),
                ("GMReimburseBounties", []) => ReimburseRetiredTargets(),
                _ => new PilotCallResult.Failure("Invalid player bounty arguments."),
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private long Timestamp => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    private PilotCallResult ClearPoolCache()
    {
        bounties.ClearPoolCache();
        return PilotCallResult.None;
    }

    private PilotCallResult ReimburseRetiredTargets()
    {
        bounties.ReimburseRetiredTargets();
        return PilotCallResult.None;
    }

    private PlayerBountyLeaderboard<PlayerBountyPoolReply> Top(PlayerBountyOwnerKind kind, int page) =>
        new(bounties.Top(kind, page).Select(row => new PlayerBountyPoolReply(row)).ToArray(), Timestamp);

    private PlayerBountyLeaderboard<PlayerBountyHunterReply> Hunters(PlayerBountyOwnerKind kind, int page) =>
        new(bounties.Hunters(kind, page).Select(row => new PlayerBountyHunterReply(row)).ToArray(), Timestamp);

    private BlueList<PlayerBountyRankReply> Search(PlayerBountyOwnerKind kind, long id) =>
        bounties.Search(kind, id) is { } rank ? new([new(rank)]) : new([]);

    private static int Page(object? value) =>
        value is long and >= 0 and <= PlayerBountyRules.MaximumPage and var page
            ? (int)page
            : throw new InvalidDataException("Enter a supported nonnegative bounty page.");

    private static long Price(object? value)
    {
        const long maximumWholeIsk = long.MaxValue / MarketDefinitions.CentsPerIsk;
        if (value is long whole)
        {
            if (whole <= 0 || whole > maximumWholeIsk)
            {
                throw new InvalidDataException("Enter a valid bounty amount.");
            }
            return whole * MarketDefinitions.CentsPerIsk;
        }
        double isk = BlueRead.Number(value);
        if (isk <= 0 || isk >= maximumWholeIsk)
        {
            throw new InvalidDataException("Enter a valid bounty amount.");
        }
        return decimal.ToInt64(decimal.Round((decimal)isk * MarketDefinitions.CentsPerIsk, 0, MidpointRounding.AwayFromZero));
    }
}

internal sealed record PlayerBountyPoolReply(PlayerBountyPool Pool) : BlueModel
{
    public override object ToBlue() =>
        PlayerBountyWire.Owner(Pool.Owner, new() { ["targetID"] = Pool.Owner.Id, ["bounty"] = PlayerBountyWire.Isk(Pool.Cents) });
}

internal sealed record PlayerBountyPlacementReply(PlayerBountyPlacement Row) : BlueModel
{
    public override object ToBlue() =>
        PlayerBountyWire.Owner(
            Row.Target,
            new()
            {
                ["targetID"] = Row.Target.Id,
                ["contributionID"] = Row.Id,
                ["amount"] = PlayerBountyWire.Isk(Row.Cents),
            }
        );
}

internal sealed record PlayerBountyHunterReply(PlayerBountyHunter Hunter) : BlueModel
{
    public override object ToBlue() =>
        PlayerBountyWire.Owner(
            Hunter.Owner,
            new()
            {
                ["bountyHunterID"] = Hunter.Owner.Id,
                ["bountiesClaimed"] = PlayerBountyWire.Isk(Hunter.ClaimedCents),
                ["numberOfKills"] = Hunter.Kills,
                ["rowNumber"] = Hunter.Rank,
            }
        );
}

internal sealed record PlayerBountyRankReply(PlayerBountyRank Rank) : BlueModel
{
    public override object ToBlue() => new object?[] { Rank.Rank, new PlayerBountyPoolReply(Rank.Pool) };
}

internal sealed record PlayerBountyLeaderboard<T>(IReadOnlyList<T> Rows, long FetchedAt) : BlueModel
    where T : BlueModel
{
    public override object ToBlue() => new object?[] { new BlueList<T>(Rows), FetchedAt };
}

internal static class PlayerBountyWire
{
    internal static double Isk(long cents) => (double)cents / MarketDefinitions.CentsPerIsk;

    internal static BlueInstance Owner(PlayerBountyOwner owner, Dictionary<string, object?> fields)
    {
        if (owner.CorporationId is int corporation)
        {
            fields["corporationID"] = corporation;
        }
        if (owner.AllianceId is int alliance)
        {
            fields["allianceID"] = alliance;
        }
        return new("utillib.KeyVal", fields);
    }
}
