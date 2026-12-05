using System.Text.Json.Serialization;

namespace Eden.Gameplay.Capsuleers;

public enum CapsuleerPvpPurchaseBlock
{
    NoStationMarket,
    NoListedFit,
    UnsupportedFit,
    OwnedShipElsewhere,
    RestrictedRoute,
    Training,
    MissingStock,
    InsufficientBudget,
}

public enum CapsuleerPvpPurchaseFunding
{
    PilotEarnings,
    World,
}

public sealed record CapsuleerPvpPacing
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? FirstReviewAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CapsuleerPvpPurchaseBlock? PurchaseBlock { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? FirstPurchaseAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CapsuleerPvpPurchaseFunding? FirstPurchaseFunding { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? FirstSortieAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? LatestLossAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? LatestIncomeAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? LatestReturnAt { get; init; }
}
