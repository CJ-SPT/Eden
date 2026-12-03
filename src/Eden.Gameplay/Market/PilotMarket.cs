using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Market;

public sealed record MarketOrder(
    long Id,
    long StationId,
    int SystemId,
    int RegionId,
    long OwnerId,
    int TypeId,
    bool Bid,
    long PriceCents,
    int Remaining,
    int Entered,
    long Issued,
    int DurationDays = MarketDefinitions.NpcOrderDays,
    long EscrowCents = 0,
    int Range = MarketDefinitions.StationRange,
    int MinimumVolume = 1,
    bool IsCorporation = false
)
{
    public bool IsNpc { get; init; }
    public long? IssuerId { get; init; }
    public int? WalletDivisionKey { get; init; }
}

public sealed record MarketSale(long ItemId, long StationId, int TypeId, long LimitPriceCents, int Quantity);

public sealed record MarketPurchase(int TypeId, long LimitPriceCents, int Quantity);

public sealed record MarketTrade(
    long Id,
    long PilotId,
    long OrderId,
    long StationId,
    long CounterpartyId,
    int TypeId,
    bool IsBuy,
    int Quantity,
    long PriceCents,
    long TaxCents,
    long BalanceCents,
    long Time,
    long? WalletAmountCents = null,
    int? CorporationId = null,
    int? WalletDivisionKey = null
);

public sealed record MarketTradeLocation(int SystemId, int RegionId);

public sealed record MarketResult(
    long BalanceCents,
    IReadOnlyList<MarketTrade> Trades,
    IReadOnlyList<InventoryChange> Changes,
    int SystemId,
    int RegionId,
    IReadOnlyDictionary<long, MarketTradeLocation> TradeLocations
);

public sealed record CorporationMarketPurchase(int CorporationId, int WalletDivisionKey, MarketResult Result);

public sealed record CorporationMarketSale(int CorporationId, int WalletDivisionKey, MarketResult Result);

public interface ICorporationMarket
{
    CorporationMarketPurchase BuyForCorporation(
        long pilotId,
        long stationId,
        IReadOnlyList<MarketPurchase> items,
        int range = MarketDefinitions.StationRange
    );
    CorporationMarketSale SellForCorporation(long pilotId, IReadOnlyList<MarketSale> items);
    void PlaceCorporationBuy(long pilotId, PersonalMarketBuy request);
    void PlaceCorporationSell(long pilotId, IReadOnlyList<MarketSale> items, int durationDays, decimal? expectedBrokerRate = null);
    IReadOnlyList<MarketTrade> CorporationTransactions(long pilotId, long? fromDate, int? divisionKey);
}

public sealed record WalletEntryDefinition(int Id, long NameId, string Name, string Description);

public sealed record MarketHistoryDay(
    int TypeId,
    long Date,
    long LowPriceCents,
    long HighPriceCents,
    decimal AveragePriceCents,
    long Volume,
    int Orders
)
{
    public MarketHistorySource Source { get; init; } = MarketHistorySource.LocalExecution;
}

public enum MarketHistorySource
{
    LocalExecution,
    SimulatedReference,
}

public interface IPilotMarket
{
    void CheckStation(long pilotId, int stationId);
    long Balance(long pilotId);
    IReadOnlyList<MarketOrder> Orders(long pilotId, int? typeId = null);

    // An immutable snapshot, shared across reads while the best asks are unchanged.
    IReadOnlyList<MarketOrder> BestAsks(long pilotId, MarketScope scope);
    IReadOnlyList<MarketTrade> Transactions(long pilotId, MarketTransactionQuery? query = null);
    IReadOnlyList<WalletEntryDefinition> EntryTypes();
    IReadOnlyList<MarketHistoryDay> History(long pilotId, IReadOnlyList<int> typeIds);
    MarketResult Sell(long pilotId, IReadOnlyList<MarketSale> items);
    MarketResult Buy(long pilotId, long stationId, IReadOnlyList<MarketPurchase> items, int range = MarketDefinitions.StationRange);
}

public enum MarketScope
{
    Station,
    System,
    Region,
}

public enum MarketSkill
{
    Accounting = 16622,
    Trade = 3443,
    Retail = 3444,
    Wholesale = 16596,
    Tycoon = 18580,
    BrokerRelations = 3446,
    Visibility = 3447,
    Procurement = 16594,
    Daytrading = 16595,
    AdvancedBrokerRelations = 16597,
    Marketing = 16598,
}

public enum WalletEntryType
{
    // Build 3662168 appConst.refPlayerTrading.
    PlayerTrading = 1,

    // Build 3662168 appConst.refSkillPurchase.
    SkillPurchase = 141,

    // Build 3662168 appConst.refAgentMissionReward.
    AgentMissionReward = 33,

    // Build 3662168 appConst.refAgentMissionTimeBonusReward.
    AgentMissionTimeBonusReward = 34,

    // Build 3662168 appConst.refCSPA.
    Cspa = 35,

    // Build 3662168 appConst.refPaymentToLPStore.
    LoyaltyStore = 26,

    // Build 3662168 appConst.refDatacoreFee.
    DatacorePurchase = 112,

    // Build 3662168 appConst.refRaffle*.
    HypernetTicket = 143,
    HypernetPayout = 144,
    HypernetTax = 145,
    HypernetRefund = 146,

    // Build 3662168 appConst.refFreelance*.
    FreelanceCreationBaseFee = 186,
    FreelanceCreationBroadcastingFee = 187,
    FreelanceCreationRewardsDeposit = 188,
    FreelanceContributionRewards = 189,
    FreelanceClosingRefunds = 190,

    MarketTransaction = 2,
    MarketEscrow = 42,
    BrokersFee = 46,

    // Build 3662168 appConst.refMarketProviderTax used for the Upwell SCC surcharge.
    MarketProviderTax = 149,
    GmCashTransfer = 3,
    PlayerDonation = 10,
    PlayerBountyPlacement = 16,
    PlayerBountyPrize = 17,

    // Build 3662168 appConst.refBountyReimbursement.
    PlayerBountyReimbursement = 115,

    // Build 3662168 appConst.refResourceWarsReward.
    ResourceWarsReward = 131,
    EssMainBankAutopayment = 155,

    // Build 3662168 appConst.refMilestoneRewardPayment.
    LoginMilestoneReward = 156,

    // Build 3662168 appConst.refKillRightBuy.
    KillRightPurchase = 116,
    SecurityTagProcessingFee = 117,
    CorporationAccountWithdrawal = 37,

    // Build 3662168 appConst.refProjectPayouts.
    CorporationProjectPayout = 170,
    BountyPrizeCorporationTax = 92,
    CorporationRegistration = 39,

    // Build 3662168 appConst.refAllianceRegistrationFee and refAllianceMaintainanceFee.
    AllianceRegistration = 48,
    WarFee = 49,
    AllianceMaintenance = 50,

    // Build 3662168 appConst.refSkyhookClaimedBySovHubFee.
    SkyhookClaimFee = 184,

    // Build 3662168 appConst.refCorporationAdvertisementFee.
    CorporationAdvertisementFee = 86,

    // Build 3662168 appConst.refMedalCreation and refMedalIssuing.
    MedalCreation = 87,
    MedalIssuing = 88,

    // Build 3662168 appConst.refCorporationDividendPayment.
    CorporationDividendPayment = 38,
    RepairBill = 15,

    // Build 3662168 accountingentrytypes: asset_safety_recovery_tax.
    AssetSafetyRecoveryTax = 123,
    OfficeRentalFee = 13,

    // Build 3662168 appConst.refReleaseOfImpoundedProperty.
    ReleaseOfImpoundedProperty = 41,
    Insurance = 19,
    Manufacturing = 56,
    IndustryFacilityTax = 120,
    Reaction = 135,
    PlanetaryImportTax = 96,
    PlanetaryExportTax = 97,
    PlanetaryConstruction = 98,
    Invention = 57,
    ResearchTime = 58,
    ResearchMaterial = 59,
    Copying = 60,
    ReprocessingTax = 127,
    CloneTransfer = 52,
    TransactionTax = 54,
    JumpCloneInstallation = 55,
    ContractRewardRefund = 66,
    ContractAuctionBid = 63,
    ContractAuctionBidRefund = 64,
    ContractCollateral = 65,
    ContractAuctionSold = 67,
    ContractReward = 68,
    ContractCollateralRefund = 69,
    ContractCollateralPayout = 70,
    ContractPrice = 71,
    ContractBrokersFee = 72,
    ContractSalesTax = 73,
    ContractDeposit = 74,
    ContractDepositSalesTax = 75,
    ContractDepositRefund = 82,
    ContractRewardAdded = 83,
    JumpCloneActivation = 128,
    BountyPrizes = 85,

    // Build 3662168 accountingentrytypes: Corporate Reward Payout and Tax.
    CorporateRewardPayout = 99,
    CorporateRewardTax = 103,

    // Build 3662168 accountingentrytypes / appConst.refRedeemedISKToken.
    RedeemedIskToken = 147,
}

public enum WalletAccountKey
{
    Cash = 1000,
}

public static class MarketDefinitions
{
    // Pinned marketutil.const: station range and Accounting's reduction. Live
    // build 3662168 evaluates market-transaction-tax to 7.5%, overriding its 8%
    // packaged fallback. Pin that observed rate until local flag hosting exists.
    // NPC orders carry a one-year issue period; testing asks renew on access.
    public const int StationRange = -1;
    public const int NpcOrderDays = 365;
    public const decimal SalesTaxRate = 0.075m;
    public const decimal AccountingReductionPerLevel = 0.11m;
    public const int CentsPerIsk = 100;
    public const decimal MaximumOrderPrice = 9_223_372_036_854m;
    public const long FirstExecutionOrderId = 5_000_000_000_000;
    public const int SccCorporationId = 1000132;
    public const int PlexTypeId = 44992;
    public const int HistoryDays = 365;

    public static long PriceCents(double price)
    {
        if (!double.IsFinite(price) || price <= 0 || price > (double)MaximumOrderPrice)
        {
            throw new InvalidDataException("Enter a positive market price within the client limit.");
        }
        decimal rounded = Math.Round((decimal)price * CentsPerIsk, 0, MidpointRounding.ToEven);
        if (rounded < 1)
        {
            throw new InvalidDataException("Market prices must be at least 0.01 ISK.");
        }
        return checked((long)rounded);
    }
}
