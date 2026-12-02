using Eden.Gameplay.Contracts;
using Eden.Gameplay.Market;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Contracts;

internal static class ContractWire
{
    internal static BlueInstance Fields(Dictionary<string, object?> fields) => new("utillib.KeyVal", fields);

    internal static double Isk(long cents) => (double)cents / MarketDefinitions.CentsPerIsk;
}

internal sealed record ContractDeletionReply(ContractDeletionResult Result) : BlueModel
{
    public override object ToBlue() => new object?[] { new BlueList<long>(Result.Deleted), new BlueList<long>(Result.Failed) };
}

internal sealed record ContractRow(PersonalContract Contract) : BlueModel
{
    public override object ToBlue() =>
        ContractWire.Fields(
            new()
            {
                ["contractID"] = Contract.Id,
                ["type"] = (int)Contract.Type,
                ["issuerID"] = Contract.IssuerId,
                ["issuerCorpID"] = Contract.IssuerCorporationId,
                ["forCorp"] = Contract.IssuerWalletKey is not null,
                ["availability"] = (int)Contract.Availability,
                ["assigneeID"] = Contract.AssigneeId ?? 0,
                ["acceptorID"] = Contract.AcceptorId ?? 0,
                ["status"] = (int)Contract.Status,
                ["startStationID"] = Contract.StationId,
                // RenderPage checks both stations for accessibility. None means no delivery endpoint;
                // zero instead falls through to structureSettings.CharacterHasService(0, SERVICE_DOCKING).
                ["endStationID"] = Contract.Courier?.Destination.StationId,
                ["startSolarSystemID"] = Contract.SystemId,
                // ContractSearchPanel resolves both endpoint system names even for
                // exchanges/auctions. Their settlement location is the pickup system;
                // endStationID remains None so this does not invent courier delivery.
                ["endSolarSystemID"] = Contract.Courier?.Destination.SystemId ?? Contract.SystemId,
                ["startRegionID"] = Contract.RegionId,
                ["endRegionID"] = Contract.Courier?.Destination.RegionId ?? Contract.RegionId,
                ["startConstellationID"] = Contract.ConstellationId,
                ["endConstellationID"] = Contract.Courier?.Destination.ConstellationId ?? Contract.ConstellationId,
                ["dateIssued"] = Contract.Issued,
                ["dateExpired"] = Contract.Expires,
                ["dateAccepted"] = Contract.Accepted ?? 0,
                ["dateCompleted"] = Contract.Completed ?? 0,
                ["price"] = ContractWire.Isk(Contract.PriceCents),
                ["reward"] = ContractWire.Isk(Contract.RewardCents),
                ["collateral"] = ContractWire.Isk(Contract.Auction?.BuyoutCents ?? Contract.Courier?.CollateralCents ?? 0),
                ["volume"] = Contract.Volume,
                ["numDays"] = Contract.Courier?.DurationDays ?? 0,
                ["crateID"] = Contract.Courier?.PackageId,
                ["title"] = new BlueUnicode(Contract.Title),
                ["description"] = new BlueUnicode(Contract.Description),
                ["issuerWalletKey"] = Contract.IssuerWalletKey ?? (int)WalletAccountKey.Cash,
                ["acceptorWalletKey"] = Contract.AcceptorWalletKey ?? (int)WalletAccountKey.Cash,
            }
        );
}

internal sealed record ContractItemRow(ContractItem Item) : BlueModel
{
    public override object ToBlue() =>
        ContractWire.Fields(
            new()
            {
                ["itemID"] = Item.ItemId,
                ["itemTypeID"] = Item.TypeId,
                ["quantity"] = Item.Quantity,
                ["inCrate"] = Item.Offered,
                ["parentID"] = Item.ParentId,
                ["flagID"] = Item.FlagId,
                ["singleton"] = Item.Singleton,
                ["copy"] = Item.BlueprintRuns >= 0,
                ["licensedProductionRunsRemaining"] = Item.BlueprintRuns,
                ["materialLevel"] = Item.MaterialEfficiency,
                ["productivityLevel"] = Item.TimeEfficiency,
                ["damage"] = Item.Damage,
            }
        );
}

internal sealed record ContractDetailsReply(ContractDetails Details, bool ShowCourierManifest = false) : BlueModel
{
    public override object ToBlue() =>
        ContractWire.Fields(
            new()
            {
                ["contract"] = new ContractRow(Details.Contract),
                ["items"] = new BlueList<ContractItemRow>(
                    Details.Contract.Type == ContractType.Courier && !ShowCourierManifest
                        ? []
                        : Details.Items.Select(i => new ContractItemRow(i)).ToArray()
                ),
                ["bids"] = new BlueList<ContractBidRow>((Details.Bids ?? []).Select(b => new ContractBidRow(b)).ToArray()),
            }
        );
}

internal sealed record ContractListReply(IReadOnlyList<ContractDetails> Contracts) : BlueModel
{
    public override object ToBlue() =>
        ContractWire.Fields(
            new()
            {
                ["contracts"] = new BlueList<ContractRow>(Contracts.Select(c => new ContractRow(c.Contract)).ToArray()),
                ["items"] = Contracts.ToDictionary(
                    c => c.Contract.Id,
                    c =>
                        (object?)
                            new BlueList<ContractItemRow>(
                                c.Contract.Type == ContractType.Courier ? [] : c.Items.Select(i => new ContractItemRow(i)).ToArray()
                            )
                ),
            }
        );
}

internal sealed record ContractAttentionRow(long ContractId, bool ForCorporation) : BlueModel
{
    public override object ToBlue() =>
        new BlueConstructor(
            "blue.DBRow",
            [
                BlueRows.Descriptor([("contractID", BlueColumnType.Int64), ("forCorp", BlueColumnType.Boolean)]),
                new object?[] { ContractId, ForCorporation },
            ]
        );
}

internal sealed record ContractLoginReply(ContractPageInfo Page) : BlueModel
{
    public override object ToBlue() =>
        ContractWire.Fields(
            new()
            {
                ["assignedToMe"] = new BlueList<ContractRow>(Page.Assigned.Select(c => new ContractRow(c)).ToArray()),
                ["needsAttention"] = new BlueList<ContractAttentionRow>(
                    Page.Attention.Select(id => new ContractAttentionRow(id, false))
                        .Concat((Page.CorporationAttention ?? []).Select(id => new ContractAttentionRow(id, true)))
                        .ToArray()
                ),
                ["inProgress"] = new BlueList<CourierProgressRow>((Page.InProgress ?? []).Select(c => new CourierProgressRow(c)).ToArray()),
            }
        );
}

internal sealed record ContractPageReply(ContractPageInfo Page) : BlueModel
{
    public override object ToBlue() =>
        ContractWire.Fields(
            new()
            {
                ["numOutstandingContractsNonCorp"] = Page.Outstanding,
                ["numOutstandingContractsForCorp"] = Page.CorporationOutstanding,
                ["numOutstandingContracts"] = Page.Outstanding + Page.CorporationOutstanding,
                ["numRequiresAttention"] = Page.Attention.Count,
                ["numRequiresAttentionCorp"] = Page.CorporationAttention?.Count ?? 0,
                ["numBiddingOn"] = Page.BiddingOn,
                ["numBiddingOnCorp"] = Page.CorporationBiddingOn,
                ["numInProgress"] = (Page.InProgress?.Count ?? 0) - Page.CorporationInProgress,
                ["numInProgressCorp"] = Page.CorporationInProgress,
                ["outstandingContracts"] = Page
                    .Assigned.Select(c => (object?)new object?[] { c.IssuerId, c.IssuerCorporationId, c.AssigneeId, (int)c.Type })
                    .ToList(),
            }
        );
}

internal sealed record ContractLimitsReply(ContractPageInfo Page) : BlueModel
{
    public override object ToBlue() =>
        ContractWire.Fields(
            new()
            {
                ["myCharTotal"] = Page.Outstanding,
                ["nonCorpForMyChar"] = Page.PersonalExternal,
                ["myCorpTotal"] = Page.CorporationOutstanding,
                ["nonCorpForMyCorp"] = Page.CorporationExternal,
            }
        );
}
