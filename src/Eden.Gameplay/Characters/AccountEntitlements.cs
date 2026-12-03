using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Redemption;

namespace Eden.Gameplay.Characters;

public interface IAccountEntitlements
{
    AccountEntitlementState Read(long accountId);
    IReadOnlyList<EntitlementOffer> Offers();
    EntitlementPurchase Purchase(long accountId, long pilotId, int offerId, int quantity);
    InventoryChange ActivateTraining(long accountId, long pilotId, long certificateId, int? slot);
    void ActivateTraining(long accountId, long pilotId, IReadOnlyList<RedeemSelection> certificates, int? slot);
}

public enum EntitlementProduct
{
    Omega30Days,
    MultipleCharacterTrainingCertificate,
    CharacterResculptCertificate,
    HyperCorePack,
}

public sealed record EntitlementOffer(int Id, EntitlementProduct Product, long UnitPrice, int ProductQuantity = 1);

public sealed record EntitlementPurchase(long Spent, long Balance);

public sealed record AccountEntitlementState(
    AccountCloneGrade CloneGrade,
    bool PermanentOmega,
    long OmegaExpiresAt,
    long OmegaChangedAt,
    IReadOnlyDictionary<int, long> ActiveTrainingSlots
)
{
    public bool OmegaLapsed => CloneGrade == AccountCloneGrade.Alpha && OmegaExpiresAt > 0;
}

public sealed class AccountEntitlementRejected(string message) : Exception(message);

public static class AccountEntitlementRules
{
    // Build 3662168 ActivateMultiTrainingWindow and the certificate catalog.
    public const int PrimaryTrainingSlot = 1;
    public const int FirstPaidTrainingSlot = 2;
    public const int SecondPaidTrainingSlot = 3;
    public const int TrainingCertificateType = 34133;
    public const int AccountBoundTrainingCertificateType = 63188;
    public const int CharacterResculptCertificateType = (int)CharacterResculptCertificate.Tradeable;
    public const int TrainingDaysPerCertificate = 30;
    private static readonly long s_maximumDeadline = new DateTime(2999, 12, 31, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();

    public static bool IsTrainingCertificate(int typeId) => typeId is TrainingCertificateType or AccountBoundTrainingCertificateType;

    public static long Extend(long now, long previous, long days)
    {
        long from = Math.Max(now, previous);
        if (days <= 0 || days > (s_maximumDeadline - from) / TimeSpan.TicksPerDay)
        {
            throw new AccountEntitlementRejected("The requested term exceeds the supported expiry date.");
        }
        return from + days * TimeSpan.TicksPerDay;
    }
}
