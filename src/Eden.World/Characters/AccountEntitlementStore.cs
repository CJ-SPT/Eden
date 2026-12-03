using Eden.Data.World.Characters;
using Eden.Data.World.Contracts;
using Eden.Data.World.Redemption;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Redemption;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Redemption;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Characters;

[Injectable]
internal sealed class AccountEntitlementStore(WorldDatabase database, TimeProvider clock, PilotTrainingStore training)
    : IAccountEntitlements
{
    // Local offer identities and prices. Omega/MCT use EVE.js 261108.1's in-game offer snapshot.
    private static readonly IReadOnlyList<EntitlementOffer> s_offers = Array.AsReadOnly<EntitlementOffer>([
        new(9200001, EntitlementProduct.Omega30Days, 500),
        new(9200002, EntitlementProduct.MultipleCharacterTrainingCertificate, 485),
        new(9200003, EntitlementProduct.CharacterResculptCertificate, 100),
        // Build 3662168 derives the value of one HyperCore from one tenth of one PLEX.
        new(9200004, EntitlementProduct.HyperCorePack, 1, 10),
    ]);

    private const int DaysPerOmegaTerm = 30;
    private const int MaximumPurchaseQuantity = 100;
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public AccountEntitlementState Read(long accountId) =>
        WorldActionScope.Inspect(database, world => Snapshot(Account(world, accountId), Now));

    public IReadOnlyList<EntitlementOffer> Offers() => s_offers;

    public EntitlementPurchase Purchase(long accountId, long pilotId, int offerId, int quantity)
    {
        if (quantity is < 1 or > MaximumPurchaseQuantity || s_offers.SingleOrDefault(o => o.Id == offerId) is not { } offer)
        {
            throw new AccountEntitlementRejected("Choose an available account entitlement offer and quantity.");
        }

        using var action = Begin(accountId);
        var world = action.World;
        var pilot = OwnedPilot(world, accountId, pilotId);
        var account = Account(world, accountId);
        long spent = offer.UnitPrice * quantity;
        if (account.PlexBalance < spent)
        {
            throw new AccountEntitlementRejected("The PLEX Vault has insufficient funds.");
        }

        long now = Now;
        if (offer.Product == EntitlementProduct.Omega30Days && account.CloneGrade == AccountCloneGrade.Omega)
        {
            throw new AccountEntitlementRejected("This account already has permanent Omega status.");
        }

        account.PlexBalance -= spent;
        long purchase = PlexVaultStore.Record(
            (EconomyTransaction)world,
            pilot,
            account.PlexBalance,
            PlexVaultTransferKind.EntitlementPurchase,
            -spent,
            now
        );
        switch (offer.Product)
        {
            case EntitlementProduct.Omega30Days:
                ExtendOmega(world, account, now, DaysPerOmegaTerm * quantity);
                break;
            case EntitlementProduct.MultipleCharacterTrainingCertificate:
                IssueCertificate(
                    world,
                    accountId,
                    purchase,
                    AccountEntitlementRules.AccountBoundTrainingCertificateType,
                    quantity,
                    now,
                    "Multiple Pilot Training Certificate"
                );
                break;
            case EntitlementProduct.CharacterResculptCertificate:
                IssueCertificate(
                    world,
                    accountId,
                    purchase,
                    AccountEntitlementRules.CharacterResculptCertificateType,
                    quantity,
                    now,
                    "Pilot's Body Resculpt Certificate"
                );
                break;
            case EntitlementProduct.HyperCorePack:
                IssueCertificate(
                    world,
                    accountId,
                    purchase,
                    HypernetRules.CoreTypeId,
                    offer.ProductQuantity * quantity,
                    now,
                    "HyperCore Pack"
                );
                break;
        }
        long balance = account.PlexBalance;
        action.Commit();
        return new(spent, balance);
    }

    public InventoryChange ActivateTraining(long accountId, long pilotId, long certificateId, int? slot)
    {
        using var action = Begin(accountId);
        var world = action.World;
        var pilot = OwnedPilot(world, accountId, pilotId);
        var account = Account(world, accountId);
        var ship = pilot.ActiveShip;
        var item = InventoryPersistence.OwnedStack(world, pilotId, certificateId);
        if (item is not { Singleton: false, Quantity: > 0 } || !AccountEntitlementRules.IsTrainingCertificate(item.TypeId))
        {
            throw new AccountEntitlementRejected("Choose an owned Multiple Character Training certificate.");
        }
        if (world.Set<SavedContractEscrow>().Find(certificateId) is not null)
        {
            throw new AccountEntitlementRejected("Release that certificate from its contract before activating it.");
        }
        if (item.FlagId == (int)InventoryFlag.Cargo && item.LocationId == ship.Id)
        {
            world.RequireUncloaked(ship.Id);
        }
        else if (item.FlagId != (int)InventoryFlag.Hangar || ship.Position is not null || item.LocationId != ship.DockedLocationId)
        {
            throw new AccountEntitlementRejected("The certificate must be in the current hangar or the active ship's cargo.");
        }

        ExtendTraining(world, account, slot, 1, Now);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var before = PilotInventoryStore.Read(catalog, item);
        item.Quantity--;
        if (item.Quantity == 0)
        {
            world.Remove(item);
        }
        action.Commit();
        return new(before with { Quantity = before.Quantity - 1 }, before);
    }

    public void ActivateTraining(long accountId, long pilotId, IReadOnlyList<RedeemSelection> certificates, int? slot)
    {
        RedemptionRules.CheckBatch(certificates.Select(t => t.TokenId).ToArray());
        using var action = Begin(accountId);
        var world = action.World;
        OwnedPilot(world, accountId, pilotId);
        var account = Account(world, accountId);
        long now = Now;
        List<SavedRedeemToken> tokens = [];
        foreach (var selection in certificates)
        {
            var token = world.Set<SavedRedeemToken>().Find(selection.TokenId);
            if (
                token is null
                || token.AccountId != accountId
                || token.State != RedeemTokenState.Pending
                || token.ExpiresAt <= now
                || token.QaOptions?.AvailableAt > now
                || token.TypeId != AccountEntitlementRules.AccountBoundTrainingCertificateType
                || token.TypeId != selection.TypeId
            )
            {
                throw new AccountEntitlementRejected("A Multiple Character Training certificate is unavailable or expired.");
            }
            tokens.Add(token);
        }
        ExtendTraining(world, account, slot, tokens.Sum(t => (long)t.Quantity), now);
        foreach (var token in tokens)
        {
            token.State = RedeemTokenState.Claimed;
            token.PilotId = pilotId;
            token.FinishedAt = now;
        }
        action.Commit();
    }

    internal static long SlotExpiry(Account account, int slot) =>
        slot switch
        {
            AccountEntitlementRules.FirstPaidTrainingSlot => account.FirstTrainingExpiresAt,
            AccountEntitlementRules.SecondPaidTrainingSlot => account.SecondTrainingExpiresAt,
            _ => 0,
        };

    private void ExtendOmega(WorldAction world, Account account, long now, long days)
    {
        PilotTrainingStore.ReconcileMultipleTraining(world, account, now);
        bool upgraded = account.GradeAt(now) == AccountCloneGrade.Alpha;
        var pilots = ActivePilots(world, account.Id);
        if (upgraded)
        {
            foreach (long pilot in pilots)
            {
                training.Advance(world, pilot, now);
            }
        }
        account.OmegaExpiresAt = AccountEntitlementRules.Extend(now, account.OmegaExpiresAt, days);
        account.OmegaChangedAt = now;
        if (upgraded)
        {
            foreach (long pilot in pilots)
            {
                training.RefreshEntitlement(world, pilot, now);
            }
        }
    }

    private void ExtendTraining(WorldAction world, Account account, int? requested, long certificates, long now)
    {
        PilotTrainingStore.ReconcileMultipleTraining(world, account, now);
        int slot =
            requested
            ?? (
                account.FirstTrainingExpiresAt <= now || account.FirstTrainingExpiresAt <= account.SecondTrainingExpiresAt
                    ? AccountEntitlementRules.FirstPaidTrainingSlot
                    : AccountEntitlementRules.SecondPaidTrainingSlot
            );
        if (slot is not (AccountEntitlementRules.FirstPaidTrainingSlot or AccountEntitlementRules.SecondPaidTrainingSlot))
        {
            throw new AccountEntitlementRejected("Choose an additional training slot.");
        }
        long prior = SlotExpiry(account, slot);
        long expiry = AccountEntitlementRules.Extend(now, prior, certificates * AccountEntitlementRules.TrainingDaysPerCertificate);
        if (slot == AccountEntitlementRules.FirstPaidTrainingSlot)
        {
            account.FirstTrainingExpiresAt = expiry;
        }
        else
        {
            account.SecondTrainingExpiresAt = expiry;
        }
    }

    private void IssueCertificate(WorldAction world, long account, long purchase, int typeId, int quantity, long now, string label)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        AccountRedemptionStore.Grant(world, catalog, new(account, $"entitlement-purchase:{purchase}", typeId, quantity, label), now);
    }

    private WorldActionScope Begin(long accountId)
    {
        _ = Resident;
        return new(database, select: world => new(pilots: ActivePilots(world, accountId)));
    }

    private LiveWorld Resident => LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("A resident world is required.");

    private static Account Account(WorldAction world, long id) =>
        world.Set<Account>().Find(id) ?? throw new AccountEntitlementRejected("Choose an existing account.");

    private static Pilot OwnedPilot(WorldAction world, long account, long pilotId) =>
        world.Pilots.Find(pilotId) is { } pilot
        && pilot.AccountId == account
        && world.Set<SavedCharacterDeletion>().Find(pilotId)?.DeletedAt is null
            ? pilot
            : throw new AccountEntitlementRejected("Choose a character on the authenticated account.");

    private static long[] ActivePilots(WorldAction world, long accountId) =>
        world
            .Filter<Pilot>(p => p.AccountId == accountId)
            .AsEnumerable()
            .Where(p => world.Set<SavedCharacterDeletion>().Find(p.Id)?.DeletedAt is null)
            .Select(p => p.Id)
            .ToArray();

    private static AccountEntitlementState Snapshot(Account account, long now)
    {
        Dictionary<int, long> slots = [];
        if (account.FirstTrainingExpiresAt > now)
        {
            slots.Add(AccountEntitlementRules.FirstPaidTrainingSlot, account.FirstTrainingExpiresAt);
        }
        if (account.SecondTrainingExpiresAt > now)
        {
            slots.Add(AccountEntitlementRules.SecondPaidTrainingSlot, account.SecondTrainingExpiresAt);
        }
        return new(
            account.GradeAt(now),
            account.CloneGrade == AccountCloneGrade.Omega,
            account.OmegaExpiresAt,
            account.OmegaChangedAt,
            slots
        );
    }
}
