using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Mail;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Market;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Mail;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Eden.World.Structures;

namespace Eden.World.Corporations;

[Injectable]
internal sealed class UpwellOfficeBillingStore(WorldDatabase database) : ICorporationOfficeBillingMaintenance
{
    public void Advance(long now)
    {
        var live = LiveWorld.Find(database.Path);
        if (live is null || !live.Economy.Inspect(world => Outstanding(world).Any(bill => bill.DueAt <= now)))
        {
            return;
        }

        using WorldActionScope transaction = new(
            database,
            select: world =>
                new(
                    systems: Outstanding(world)
                        .Where(bill => bill.DueAt <= now)
                        .AsEnumerable()
                        .Select(bill => world.Set<SavedCorporationOffice>().Find(bill.OfficeId)?.SystemId)
                        .OfType<int>()
                )
        );
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var due = new PriorityQueue<SavedUpwellOfficeInvoice, (long DueAt, int DebtorId, long StructureId, long Id)>();
        foreach (var bill in Outstanding(world).Where(bill => bill.DueAt <= now))
        {
            Enqueue(bill);
        }
        while (due.TryDequeue(out var bill, out _))
        {
            if (SettleDue(world, catalog, bill) is { } next && next.DueAt <= now)
            {
                Enqueue(next);
            }
        }
        transaction.Commit();

        void Enqueue(SavedUpwellOfficeInvoice bill) => due.Enqueue(bill, (bill.DueAt, bill.DebtorId, bill.StructureId, bill.Id));
    }

    private static IQueryable<SavedUpwellOfficeInvoice> Outstanding(WorldAction world) =>
        world.Filter<SavedUpwellOfficeInvoice>(bill => bill.ProcessedAt == null);

    internal void AdvanceForPilot(long pilotId, long now)
    {
        var live = LiveWorld.Find(database.Path);
        if (live is not null && live.Economy.Inspect(HasDueBill))
        {
            Advance(now);
        }

        bool HasDueBill(WorldAction world)
        {
            var pilot = world.Pilots.Find(pilotId);
            if (pilot is null)
            {
                return false;
            }
            int corporationId = pilot.CorporationId;
            return world
                    .Filter<SavedUpwellOfficeInvoice>(bill =>
                        bill.DebtorId == corporationId && bill.ProcessedAt == null && bill.DueAt <= now
                    )
                    .Any()
                || world
                    .Filter<SavedUpwellOfficeInvoice>(bill =>
                        bill.CreditorId == corporationId && bill.ProcessedAt == null && bill.DueAt <= now
                    )
                    .Any()
                || pilot.ActiveShip is { Position: null, StoredInId: null } ship
                    && world
                        .Filter<SavedUpwellOfficeInvoice>(bill =>
                            bill.StructureId == ship.DockedLocationId && bill.ProcessedAt == null && bill.DueAt <= now
                        )
                        .Any();
        }
    }

    private static SavedUpwellOfficeInvoice? OpenForOffice(WorldAction world, long officeId) =>
        world.Filter<SavedUpwellOfficeInvoice>(bill => bill.OfficeId == officeId && bill.ProcessedAt == null).SingleOrDefault();

    internal static bool IsActive(WorldAction world, SavedCorporationOffice office, long now) =>
        office.ImpoundedAt is null
        && (
            world is not EconomyTransaction
            || OpenForOffice(world, office.Id) is not { } bill
            || now < bill.DueAt
            || bill.PaidAt.HasValue && now - bill.DueAt < CorporationOfficeBillingRules.PeriodTicks
        );

    internal static SavedUpwellOfficeInvoice Issue(
        WorldAction world,
        SavedCorporationOffice office,
        int creditorId,
        long issuedAt,
        long amountCents
    )
    {
        var bill = world
            .Add(
                new SavedUpwellOfficeInvoice
                {
                    Id = world.Next("WorldAllianceBill"),
                    OfficeId = office.Id,
                    DebtorId = office.CorporationId,
                    CreditorId = creditorId,
                    StructureId = office.StationId,
                    IssuedAt = issuedAt,
                    DueAt = checked(issuedAt + CorporationOfficeBillingRules.PeriodTicks),
                    AmountCents = amountCents,
                }
            )
            .Entity;
        string data = JsonSerializer.Serialize(
            new OfficeRentalBillNotice(bill.DebtorId, bill.CreditorId, bill.StructureId, bill.IssuedAt, bill.DueAt, bill.AmountCents)
        );
        var members = world.Filter<Pilot>(pilot => pilot.CorporationId == office.CorporationId && pilot.AccountId > 0);
        foreach (long memberId in members.Select(pilot => pilot.Id))
        {
            world.Add(
                new SavedInboxNotification
                {
                    Type = InboxNotificationType.OfficeRentalBill,
                    SenderId = creditorId,
                    ReceiverId = memberId,
                    Created = issuedAt,
                    Message = data,
                }
            );
        }
        PilotInboxStore.PublishResident(world);
        return bill;
    }

    internal static void Cancel(WorldAction world, long officeId, long now)
    {
        if (OpenForOffice(world, officeId) is { } bill)
        {
            bill.ProcessedAt = now;
        }
    }

    internal static IReadOnlyList<CorporationOfficeInvoice> Invoices(WorldAction world, int corporationId, bool receivable, long now)
    {
        var bills = receivable
            ? world.Filter<SavedUpwellOfficeInvoice>(bill => bill.CreditorId == corporationId && bill.ProcessedAt == null)
            : world.Filter<SavedUpwellOfficeInvoice>(bill =>
                bill.DebtorId == corporationId && bill.ProcessedAt == null && bill.PaidAt == null && bill.DueAt > now
            );
        return bills
            .OrderByDescending(bill => bill.DueAt)
            .ThenByDescending(bill => bill.Id)
            .AsEnumerable()
            .Select(bill => new CorporationOfficeInvoice(
                bill.Id,
                bill.OfficeId,
                bill.DebtorId,
                bill.CreditorId,
                bill.StructureId,
                bill.IssuedAt,
                bill.DueAt,
                bill.AmountCents,
                bill.PaidAt,
                bill.PaidByOwnerId
            ))
            .ToArray();
    }

    internal static bool PayInvoice(WorldAction world, long actorId, SavedCorporation debtor, long billId, int divisionKey, long now)
    {
        if (
            world.Set<SavedUpwellOfficeInvoice>().Find(billId) is not { ProcessedAt: null } bill
            || bill.DebtorId != debtor.Id
            || bill.DueAt <= now
            || world.Set<SavedCorporationOffice>().Find(bill.OfficeId) is not { ImpoundedAt: null } office
            || office.CorporationId != debtor.Id
            || office.StationId != bill.StructureId
            || bill.StructureId >= StructureRules.FirstStructureId && ActiveStructure(world, bill.StructureId, now) is null
        )
        {
            return false;
        }
        if (!CorporationWalletRules.CanTake(CorporationRoleStore.Effective(world, actorId, debtor).Roles, divisionKey))
        {
            throw new InvalidDataException("Payment requires withdrawal access to the selected corporation wallet division.");
        }
        if (!Charge(world, bill, debtor, divisionKey, now))
        {
            throw new InvalidDataException("The selected corporation wallet cannot cover the office rental bill.");
        }
        return true;
    }

    private static SavedUpwellOfficeInvoice? SettleDue(WorldAction world, CatalogDbContext catalog, SavedUpwellOfficeInvoice bill)
    {
        long due = bill.DueAt;
        var office = world.Set<SavedCorporationOffice>().Find(bill.OfficeId);
        if (office is null || office.ImpoundedAt.HasValue || office.StationId != bill.StructureId || office.CorporationId != bill.DebtorId)
        {
            bill.ProcessedAt = due;
            return null;
        }
        if (office.StationId < StructureRules.FirstStructureId)
        {
            return SettleNpcOffice(world, catalog, bill, office);
        }
        if (ActiveStructure(world, office.StationId, due) is not { } structure)
        {
            // Structure departure owns the inventory handoff if it is due on or before the bill's deadline.
            bill.ProcessedAt = due;
            return null;
        }

        if (Paid(world, bill))
        {
            bill.ProcessedAt = due;
            // EVE.js resolves future office terms without a session, so group 0 supplies the new price.
            // An absent default retains the last billed amount, including a quote originally set for a group.
            long amount = world.Set<SavedStructureOfficeFee>().Find(structure.CorporationId, 0L) is { } fee
                ? checked(fee.Isk * MarketDefinitions.CentsPerIsk)
                : bill.AmountCents;
            return Issue(world, office, structure.CorporationId, due, amount);
        }

        // Retain custody and retry if an industry reservation still prevents the existing close transaction.
        if (!AssetSafetyStore.HasReservedOfficeBlueprint(world, structure, office))
        {
            AssetSafetyStore.CloseOffice(
                world,
                catalog,
                structure,
                office,
                due,
                eject: !AssetSafetyStore.SafetyEnabled(catalog, structure.SystemId)
            );
        }
        return null;
    }

    private static SavedStructure? ActiveStructure(WorldAction world, long locationId, long now) =>
        world.Set<SavedStructure>().Find(locationId) is { State: not (StructureState.Destroyed or StructureState.Unanchored) } structure
        && !(structure.UnanchorAt <= now)
            ? structure
            : null;

    private static SavedUpwellOfficeInvoice? SettleNpcOffice(
        WorldAction world,
        CatalogDbContext catalog,
        SavedUpwellOfficeInvoice bill,
        SavedCorporationOffice office
    )
    {
        if (catalog.FindStation(office.StationId) is not { OwnerId: > 0 } station)
        {
            bill.ProcessedAt = bill.DueAt;
            return null;
        }
        if (Paid(world, bill))
        {
            bill.ProcessedAt = bill.DueAt;
            long amount = world.Set<SavedCorporationOfficeSettings>().Find(1)?.RentalFeeCents ?? office.FeeCents;
            return Issue(world, office, station.OwnerId, bill.DueAt, amount);
        }

        CorporationStorageStore.ImpoundNpcOffice(world, catalog, office, bill.DueAt);
        return null;
    }

    private static bool Paid(WorldAction world, SavedUpwellOfficeInvoice bill)
    {
        if (world.Set<SavedCorporation>().Find(bill.DebtorId) is not { ClosedAt: null } debtor)
        {
            return false;
        }
        if (bill.PaidAt.HasValue)
        {
            return true;
        }
        if (bill.AmountCents == 0)
        {
            return Charge(world, bill, debtor, CorporationWalletRules.MasterKey, bill.DueAt);
        }
        return CorporationBillingStore.Saved(world, debtor.Id) is { } settings
            && settings.Rules.Any(rule => rule.BillTypeId == CorporationOfficeBillingRules.BillType && rule.Enabled)
            && Charge(world, bill, debtor, settings.DivisionKey, bill.DueAt);
    }

    private static bool Charge(WorldAction world, SavedUpwellOfficeInvoice bill, SavedCorporation debtor, int divisionKey, long paidAt)
    {
        if (bill.PaidAt.HasValue)
        {
            return true;
        }
        if (bill.AmountCents > 0)
        {
            long balance = CorporationWalletStore.ReadBalance(world, debtor, divisionKey);
            if (balance < bill.AmountCents)
            {
                return false;
            }
            long after = balance - bill.AmountCents;
            CorporationWalletStore.WriteBalance(world, debtor, divisionKey, after);
            CorporationWalletStore.AddEntry(
                world,
                debtor.Id,
                divisionKey,
                paidAt,
                bill.CreditorId,
                -bill.AmountCents,
                after,
                WalletEntryType.OfficeRentalFee,
                bill.Id,
                "Office rental bill"
            );
            if (bill.StructureId >= StructureRules.FirstStructureId)
            {
                CorporationWalletStore.Pay(
                    world,
                    bill.CreditorId,
                    debtor.Id,
                    bill.Id,
                    WalletEntryType.OfficeRentalFee,
                    bill.AmountCents,
                    paidAt
                );
            }
        }
        bill.PaidAt = paidAt;
        bill.PaidByOwnerId = debtor.Id;
        return true;
    }
}
