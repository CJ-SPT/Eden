using Eden.Gameplay.Characters;
using Eden.Gameplay.Market;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

internal static class NativeStore
{
    // Build 3662168 vgs/common/const.pyj currency and store IDs.
    internal const string PlexCurrency = "PLX";

    internal enum Id : long
    {
        InGame = 4,
        Code = 5,
        RealMoney = 9,
    }

    internal const int FeaturedCategory = 9000000;
    internal const int OmegaCategory = 9000001;
    internal const int AccountServicesCategory = 9000003;

    internal static readonly StoreCategoryReply[] Categories =
    [
        new(FeaturedCategory, "Featured", "featured", null, ["featured"]),
        new(OmegaCategory, "Omega", "omega", FeaturedCategory, ["gametime"]),
        new(AccountServicesCategory, "Account Services", "account-services", FeaturedCategory, ["service"]),
    ];
}

internal sealed record StoreOfferDisplay(
    int ProductId,
    int TypeId,
    int CategoryId,
    string StoreKey,
    string Slug,
    string Name,
    string Description,
    string ImageUrl
)
{
    // IDs use the EVE.js store reference. Product types and resources are verified against the pinned client.
    private static readonly StoreOfferDisplay Omega = new(
        9100001,
        0,
        NativeStore.OmegaCategory,
        "omega_30_days",
        "omega-30-days",
        "Omega Clone State",
        "Activate Omega Clone State for 30 days.",
        "res:/UI/Texture/classes/PlexVault/UpgradeOmega.png"
    );

    private static readonly StoreOfferDisplay Training = new(
        9100002,
        AccountEntitlementRules.AccountBoundTrainingCertificateType,
        NativeStore.AccountServicesCategory,
        "mct_slot_30_days",
        "mct-slot-30-days",
        "Multiple Character Training",
        "Redeem a certificate to activate or extend an additional training queue by 30 days.",
        "res:/UI/Texture/Icons/multiple_training.png"
    );

    private static readonly StoreOfferDisplay Resculpt = new(
        9100003,
        AccountEntitlementRules.CharacterResculptCertificateType,
        NativeStore.AccountServicesCategory,
        "pilot_resculpt_certificate",
        "pilot-resculpt-certificate",
        "Pilot's Body Resculpt Certificate",
        "Redeem a certificate for a full character resculpt.",
        "res:/UI/Texture/Icons/character_resculpt.png"
    );

    private static readonly StoreOfferDisplay HyperCore = new(
        9100004,
        HypernetRules.CoreTypeId,
        NativeStore.AccountServicesCategory,
        "hypercore_pack",
        "hypercore-pack",
        "HyperCore Pack",
        "Redeem ten HyperCores to create HyperNet Relay offers.",
        "res:/UI/Texture/WindowIcons/hypernet.png"
    );

    internal static StoreOfferDisplay For(EntitlementProduct product) =>
        product switch
        {
            EntitlementProduct.Omega30Days => Omega,
            EntitlementProduct.MultipleCharacterTrainingCertificate => Training,
            EntitlementProduct.CharacterResculptCertificate => Resculpt,
            EntitlementProduct.HyperCorePack => HyperCore,
            _ => throw new ArgumentOutOfRangeException(nameof(product)),
        };
}

// Build 3662168 vgs.common.utils.create_offer_from_json/create_product_from_json/create_category_from_json read these fields directly.
internal sealed record StoreOfferReply(EntitlementOffer Offer, StoreOfferDisplay Display, bool CanPurchase) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["id"] = Offer.Id,
            ["name"] = Display.Name,
            ["description"] = Display.Description,
            ["href"] = $"/store/4/offers/{Display.Slug}",
            ["offerPricings"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["currency"] = NativeStore.PlexCurrency,
                    ["price"] = Offer.UnitPrice,
                    ["basePrice"] = Offer.UnitPrice,
                },
            },
            ["imageUrl"] = Display.ImageUrl,
            ["products"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["id"] = Display.ProductId,
                    ["typeId"] = Display.TypeId,
                    ["quantity"] = Offer.ProductQuantity,
                    ["productName"] = Display.Name,
                    ["imageUrl"] = Display.ImageUrl,
                },
            },
            ["categories"] = new List<object?> { new Dictionary<string, object?> { ["id"] = Display.CategoryId } },
            ["label"] = null,
            ["canPurchase"] = CanPurchase,
            ["singlePurchase"] = false,
        };
}

internal sealed record StoreProductReply(StoreOfferDisplay Display) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["id"] = Display.ProductId,
            ["name"] = Display.Name,
            ["href"] = $"/store/4/products/{Display.Slug}",
        };
}

internal sealed record StoreCategoryReply(int Id, string Name, string Slug, int? ParentId, IReadOnlyList<string> Tags) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["id"] = Id,
            ["name"] = Name,
            ["href"] = $"/store/4/categories/{Slug}",
            ["parent"] = ParentId is int parent ? new Dictionary<string, object?> { ["id"] = parent } : null,
            ["tags"] = new BlueList<string>(Tags),
        };
}

internal sealed record StoreOfferAvailability(EntitlementOffer? Offer, bool CanPurchase) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["canPurchase"] = CanPurchase,
            ["offerID"] = Offer?.Id,
            ["storeOfferID"] = Offer is { } offer ? StoreOfferDisplay.For(offer.Product).StoreKey : null,
            ["purchaseLimitedReason"] = CanPurchase ? null : "offer_unavailable",
        };
}

internal sealed record StorePurchaseReply(StorePurchaseRequest Request, long PilotId, EntitlementPurchase Receipt) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["success"] = true,
            ["offer_id"] = Request.OfferId,
            ["quantity"] = Request.Quantity,
            ["currency"] = NativeStore.PlexCurrency,
            ["spent"] = Receipt.Spent,
            ["balance"] = Receipt.Balance,
            ["payer_character_id"] = PilotId,
            ["character_id"] = PilotId,
        };
}
