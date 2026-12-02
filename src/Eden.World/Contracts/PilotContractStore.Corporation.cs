using Eden.Data.World.Alliances;
using Eden.Data.World.Characters;
using Eden.Data.World.Contracts;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.World.Corporations;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Contracts;

internal readonly record struct ContractCustody(long Owner, long Location, int Flag);

internal sealed partial class PilotContractStore
{
    internal static bool HasUnsettledCorporationContracts(WorldAction world, int corporation) =>
        world.Filter<SavedContract>(c => c.IssuerCorporationId == corporation && c.IssuerWalletKey != null && !c.Reclaimed).Any()
        || world.Filter<SavedContract>(c => c.AcceptorCorporationId == corporation && !c.Reclaimed).Any();

    private static long IssuerOwner(SavedContract contract) =>
        contract.IssuerWalletKey is null ? contract.IssuerId : contract.IssuerCorporationId;

    private static long AcceptorOwner(SavedContract contract) => contract.AcceptorCorporationId ?? contract.AcceptorId ?? 0;

    private static int? Alliance(WorldAction world, int corporation) => world.Set<SavedAllianceMember>().Find(corporation)?.AllianceId;

    private static bool IsManager(WorldAction world, long pilot, int corporation) =>
        world.Pilots.Find(pilot)?.CorporationId == corporation
        && world.Set<SavedCorporation>().Find(corporation) is { ClosedAt: null } member
        && CorporationRoleStore.Effective(world, pilot, member).Roles.Has(CorporationRole.ContractManager);

    internal static SavedCorporation RequireManager(WorldAction world, long pilot)
    {
        var corporation = CorporationRoleStore.Current(world, pilot);
        return IsManager(world, pilot, corporation.Id)
            ? corporation
            : throw new InvalidDataException("A corporation contract manager must perform this action.");
    }

    private static bool CanManageIssuer(WorldAction world, SavedContract contract, long pilot) =>
        contract.IssuerWalletKey is null ? contract.IssuerId == pilot : IsManager(world, pilot, contract.IssuerCorporationId);

    private static bool CanManageAcceptor(WorldAction world, SavedContract contract, long pilot) =>
        contract.AcceptorCorporationId is { } corporation ? IsManager(world, pilot, corporation) : contract.AcceptorId == pilot;

    private static bool IsAcceptor(WorldAction world, SavedContract contract, long pilot) =>
        contract.AcceptorCorporationId is { } corporation
            ? world.Pilots.Find(pilot)?.CorporationId == corporation
            : contract.AcceptorId == pilot;

    private static bool IsAssigned(WorldAction world, SavedContract contract, Pilot pilot) =>
        contract.AssigneeId == pilot.Id
        || (
            contract.OrganizationAssigneeId is { } owner && (owner == pilot.CorporationId || owner == Alliance(world, pilot.CorporationId))
        );

    private static (long? Pilot, long? Organization, bool Internal) Assignment(WorldAction world, Pilot pilot, long? assignee)
    {
        if (assignee is null)
        {
            return (null, null, false);
        }
        if (assignee != pilot.Id && world.Pilots.Find(assignee.Value) is { } character)
        {
            return (
                assignee,
                null,
                character.CorporationId == pilot.CorporationId
                    && world.Set<SavedCorporation>().Find(pilot.CorporationId) is { ClosedAt: null }
            );
        }
        if (assignee <= int.MaxValue && world.Set<SavedCorporation>().Find((int)assignee) is { ClosedAt: null })
        {
            return (null, assignee, assignee == pilot.CorporationId);
        }
        if (assignee == Alliance(world, pilot.CorporationId))
        {
            return (null, assignee, false);
        }
        throw new InvalidDataException("Assign this contract to another local pilot, a corporation, or your alliance.");
    }

    private static int ContractWallet(WorldAction world, long pilot, SavedCorporation corporation)
    {
        int key = CorporationWalletStore.SelectedKey(world, pilot, corporation);
        return CorporationWalletRules.CanTake(CorporationRoleStore.Effective(world, pilot, corporation).Roles, key)
            ? key
            : throw new InvalidDataException("Select a corporation wallet division you can use.");
    }

    private static void PayParty(
        WorldAction world,
        SavedContract contract,
        long owner,
        int? key,
        long other,
        WalletEntryType kind,
        long amount,
        long now
    )
    {
        if (amount != 0 && key is { } division)
        {
            CorporationWalletStore.Pay(world, checked((int)owner), other, contract.Id, kind, amount, now, division);
        }
        else if (amount != 0)
        {
            Pay(world, contract, owner, other, kind, amount, now);
        }
    }

    private static void PayIssuer(WorldAction world, SavedContract contract, long other, WalletEntryType kind, long amount, long now) =>
        PayParty(world, contract, IssuerOwner(contract), contract.IssuerWalletKey, other, kind, amount, now);

    private static void PayAcceptor(WorldAction world, SavedContract contract, long other, WalletEntryType kind, long amount, long now) =>
        PayParty(world, contract, AcceptorOwner(contract), contract.AcceptorWalletKey, other, kind, amount, now);

    private static void SetAcceptor(SavedContract contract, long pilot, SavedCorporation? corporation, int? key)
    {
        contract.AcceptorId = pilot;
        contract.AcceptorCorporationId = corporation?.Id;
        contract.AcceptorWalletKey = key;
    }

    private static bool Public(SavedContract contract) => contract.AssigneeId is null && contract.OrganizationAssigneeId is null;

    private static bool IsInternalAssignment(WorldAction world, SavedContract contract, int corporation) =>
        world.Set<SavedCorporation>().Find(corporation) is { ClosedAt: null }
        && (
            contract.OrganizationAssigneeId == corporation
            || (contract.AssigneeId is { } id && world.Pilots.Find(id)?.CorporationId == corporation)
        );

    private static IQueryable<SavedContract> Attention(IQueryable<SavedContract> rows, long owner, long now) =>
        rows.Where(c =>
            c.Type == ContractType.Auction && c.AcceptorId != null
                ? !c.Reclaimed
                    && c.Expires <= now
                    && (
                        ((c.IssuerWalletKey == null ? c.IssuerId : c.IssuerCorporationId) == owner && !c.IssuerCollected)
                        || ((c.AcceptorCorporationId ?? c.AcceptorId) == owner && !c.WinnerCollected)
                    )
                : (c.IssuerWalletKey == null ? c.IssuerId : c.IssuerCorporationId) == owner
                    && !c.Dismissed
                    && (
                        (c.Status == ContractStatus.Outstanding && c.Expires <= now)
                        || c.Status == ContractStatus.Rejected
                        || c.Status == ContractStatus.Finished
                        || c.Status == ContractStatus.Failed
                    )
        );

    private static void ChangeParty(
        WorldAction world,
        SavedContract contract,
        bool issuer,
        ContractChangeKind kind,
        IReadOnlyList<InventoryChange> items,
        bool balance = false
    )
    {
        long? pilot = issuer ? contract.IssuerId : contract.AcceptorId;
        int? corporation = issuer
            ? (contract.IssuerWalletKey is null ? null : contract.IssuerCorporationId)
            : contract.AcceptorCorporationId;
        if (corporation is { } corp)
        {
            foreach (var member in world.Filter<Pilot>(p => p.CorporationId == corp).AsEnumerable())
            {
                if (IsManager(world, member.Id, corp))
                {
                    Change(world, contract.Id, member.Id, kind, member.Id == pilot ? items : [], null);
                }
            }
        }
        else if (pilot is { } id)
        {
            Change(world, contract.Id, id, kind, items, balance ? Balance(world, id) : null);
        }
    }

    private static ContractCustody IssuerSource(WorldAction world, SavedContract contract, long now)
    {
        long owner = IssuerOwner(contract);
        if (contract.DivisionFlag is not { } division)
        {
            return new(owner, contract.StationId, (int)InventoryFlag.Hangar);
        }
        if (
            contract.SourceStorageId is { } storage
            && world.Set<SavedCorporationOffice>().Find(storage) is { } office
            && UpwellOfficeBillingStore.IsActive(world, office, now)
        )
        {
            return new(owner, storage, division);
        }
        return CorporateDelivery(owner, contract.StationId);
    }

    private static ContractCustody CorporateDelivery(long owner, long location) =>
        new(owner, location, CorporationStorageRules.MarketDeliveriesFlag);
}
